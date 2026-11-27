using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using OperationCanceledException = System.OperationCanceledException;

namespace PCL.Android;

/// <summary>
/// Production game window: owns the SurfaceView, forwards touches/resizes to the launcher
/// :jvm process, and keeps the Surface alive until HotSpot exits. The window path is the
/// same one the former graphics probe used; only the probe status UI has been replaced.
/// </summary>
[Activity(Exported = false, Theme = "@android:style/Theme.DeviceDefault.NoActionBar",
    Process = AndroidJavaPaths.GameProcess,
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class AndroidGameActivity : Activity
{
    private AndroidGameRequest? _request;
    private GameTextureView? _view;
    private GameSurfaceView? _sdlView;

    private View? GameView => (View?)_sdlView ?? _view;
    private Surface? GameSurface => _sdlView?.GameSurface ?? _view?.GameSurface;
    private bool IsSdl => _request?.Plan.MainClass == "pcl.sdl.PclMain";
    private ControlOverlay? _controls;
    private TextView? _status;
    private CancellationTokenSource? _run;
    private AndroidGameInput? _window;
    private GameInputRouter? _inputRouter;
    private GameSurfaceHost? _surfaceHost;
    private bool _resumed;
    private bool _surfaceReady;
    private bool _completed;
    private int _surfaceWidth;
    private int _surfaceHeight;
    private int _inputWidth;
    private int _inputHeight;
    private EditText? _imeInput;
    private bool _imeVisible;
    private bool _imeSuppress;
    private string _imePrevious = "";

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _request = AndroidGameHost.RequestFromIntent(Intent);
        if (_request is null)
        {
            Finish();
            return;
        }
        var displayMetrics = Resources?.DisplayMetrics;
        Patch164Resolution(_request.Plan.WorkingDirectory,
            displayMetrics?.WidthPixels ?? 3200, displayMetrics?.HeightPixels ?? 1440);


        Window?.AddFlags(WindowManagerFlags.Fullscreen | WindowManagerFlags.KeepScreenOn);
        _surfaceHost = new GameSurfaceHost(
            (surface, width, height) =>
            {
                if (_window is null)
                {
                    TryStart();
                    return;
                }
                _window.ReplaceSurface(surface);
                _window.Resize(width, height);
                _window.Resume();
            },
            () => _window?.ReplaceSurface(null),
            (surface, width, height) => AndroidSdlBridge.UpdateSurface(surface, width, height),
            AndroidSdlBridge.DetachSurface);
        var root = new FrameLayout(this);
        root.SetBackgroundColor(Color.Black);
        _sdlView = new GameSurfaceView(this);
        _sdlView.SurfaceReady += OnGameSurfaceReady;
        _sdlView.SurfaceSizeChanged += OnGameSurfaceSizeChanged;
        _sdlView.SurfaceGone += OnGameSurfaceGone;
        root.AddView(_sdlView, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        _controls = new ControlOverlay(this);
        _controls.KeyEvent += (key, pressed) =>
        {
            var glfw = MapFclToGlfw(key);
            if (glfw == 0) return;
            _inputRouter?.Key(glfw, MapGlfwToAndroidKey(glfw), pressed);
        };
        _controls.MouseEvent += (button, x, y, pressed) =>
        {
            _inputRouter?.MouseButton(button, x, y, pressed);
        };
        _controls.PointerEvent += (x, y, dx, dy) =>
        {
            _inputRouter?.Pointer(x, y, dx, dy);
        };
        _controls.ScrollEvent += delta =>
        {
            _inputRouter?.Scroll(delta);
        };
        _controls.GameDown += OnDown;
        _controls.GameMove += OnMove;
        _controls.GameTouch += OnTouch;
        _controls.GameUp += OnUp;
        _controls.ImportRequested += RequestLayoutImport;
        _controls.InputRequested += ToggleIme;
        _controls.TextEvent += text =>
        {
            foreach (var character in text)
                _window?.PushChar(character);
        };
        root.AddView(_controls, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        _status = new TextView(this)
        {
            Text = "正在准备游戏…",
            TextSize = 14,
            TextAlignment = TextAlignment.Center
        };
        _status.SetTextColor(Color.White);
        _status.SetBackgroundColor(Color.Argb(140, 0, 0, 0));
        _status.SetPadding(16, 8, 16, 8);
        var statusParams = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Center
        };
        root.AddView(_status, statusParams);

        _imeInput = new EditText(this)
        {
            Alpha = 0.01f,
            Background = null,
            Focusable = true,
            FocusableInTouchMode = true,
            ShowSoftInputOnFocus = true
        };
        _imeInput.SetTextColor(Color.Transparent);
        _imeInput.SetSingleLine(true);
        _imeInput.InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions;
        _imeInput.ImeOptions = ImeAction.None;
        _imeInput.TextChanged += (_, _) => { };
        _imeInput.AddTextChangedListener(new ImeWatcher(
            text => HandleImeText(text), () => _imeSuppress));
        root.AddView(_imeInput, new FrameLayout.LayoutParams(1, 1));

        Window?.SetSoftInputMode(SoftInput.AdjustResize);
        SetContentView(root);
        EnterImmersiveMode();
    }

    protected override void OnResume()
    {
        base.OnResume();
        _resumed = true;
        EnterImmersiveMode();
        if (GameView is not null) GameView.Visibility = ViewStates.Visible;
        _window?.Resume();
        if (_surfaceHost?.IsSdl == true && GameSurface is { IsValid: true } surface)
        {
            // SurfaceView surfaces are destroyed while the activity is in the
            // background. Re-attach the new surface before the render thread
            // resumes, otherwise SDL keeps drawing into a dead ANativeWindow.
            // Wait for the new SurfaceView surface to settle before rebinding.
            _sdlView?.PostDelayed(() =>
            {
                if (_resumed && _surfaceHost?.IsSdl == true &&
                    GameSurface is { IsValid: true } current)
                    _surfaceHost.Attach(current, _surfaceWidth, _surfaceHeight);
            }, 250);
        }
        TryStart();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus)
        {
            EnterImmersiveMode();
            if (_resumed) _window?.Resume();
        }
    }

    private void EnterImmersiveMode()
    {
        var window = Window;
        if (window is null || window.DecorView is null) return;
        try
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
            {
                window.SetDecorFitsSystemWindows(false);
                var controller = window.InsetsController;
                if (controller is not null)
                {
                    controller.Hide(WindowInsets.Type.SystemBars());
                    controller.SystemBarsBehavior =
                        (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
                }
            }
            else
            {
                window.DecorView.SystemUiVisibility = (StatusBarVisibility)(
                    SystemUiFlags.LayoutStable |
                    SystemUiFlags.LayoutHideNavigation |
                    SystemUiFlags.LayoutFullscreen |
                    SystemUiFlags.HideNavigation |
                    SystemUiFlags.Fullscreen |
                    SystemUiFlags.ImmersiveSticky);
            }
            if (Build.VERSION.SdkInt >= BuildVersionCodes.P && window.Attributes is { } attributes)
                attributes.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
        }
        catch (Java.Lang.NullPointerException)
        {
            // The DecorView can still be null immediately after SetContentView on some
            // vendor ROMs; OnWindowFocusChanged will retry once the window is attached.
        }
    }

    protected override void OnPause()
    {
        // Transient focus loss (notification shade, floating overlay, split screen)
        // must not kill the JVM. The game stays alive and resumes with the activity.
        _controls?.ReleaseAll();
        HideIme();
        // Keep the EGL window surface; the resume path reattaches the existing
        // SurfaceView Surface explicitly. Destroying it here races the render thread.
        _resumed = false;
        // SDL's Android backend keeps the ANativeWindow from the first surface;
        // hiding the SurfaceView on pause destroys it and leaves SDL with a
        // dangling window. Only the TextureView/GLFW path hides on pause.
        if (IsSdl && _sdlView is not null)
        {
            // Force SurfaceView to hand us a fresh Surface after resume. The
            // old ANativeWindow is invalid even when the Java Surface object
            // still reports IsValid on some ROMs.
            _surfaceHost?.Detach();
            _sdlView.Visibility = ViewStates.Invisible;
        }
        else if (GameView is not null)
        {
            GameView.Visibility = ViewStates.Invisible;
        }
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        _run?.Cancel();
        _view?.ReleaseSurface(); _sdlView?.ReleaseSurface();

        _window = null;
        _status = null;
        if (!_completed)
        {
            // The Activity can be destroyed before HotSpot returns (user back,
            // system kill, renderer stop). Persist a result so the launcher does
            // not stay at 99% forever.
            _completed = true;
            GameExitChannel.TryComplete(this,
                new Exception("游戏进程已结束"), Result.Canceled);
        }
        if (AndroidJavaPaths.IsGameProcess)
        {
            try { global::Android.OS.Process.KillProcess(global::Android.OS.Process.MyPid()); } catch { }
        }
        base.OnDestroy();
    }

    private void ReturnToLauncher()
    {
        try
        {
            using var intent = new Intent(this, typeof(MainActivity));
            intent.AddFlags(ActivityFlags.SingleTop | ActivityFlags.ReorderToFront);
            StartActivity(intent);
        }
        catch (Exception exception)
        {
        }
    }

    private void ToggleIme()
    {
        if (_imeInput is null) return;
        var imm = GetSystemService(InputMethodService) as InputMethodManager;
        if (_imeVisible)
        {
            HideIme();
            return;
        }
        _imeSuppress = true;
        _imeInput.Text = "";
        _imePrevious = "";
        _imeSuppress = false;
        _imeInput.RequestFocus();
        imm?.ShowSoftInput(_imeInput, ShowFlags.Implicit);
        _imeVisible = true;
    }

    private void HideIme()
    {
        if (_imeInput is null || !_imeVisible) return;
        var imm = GetSystemService(InputMethodService) as InputMethodManager;
        imm?.HideSoftInputFromWindow(_imeInput.WindowToken, 0);
        _imeInput.ClearFocus();
        _imeVisible = false;
    }

    private void HandleImeText(string text)
    {
        if (_imeSuppress) return;
        if (text.Length > _imePrevious.Length)
        {
            for (var i = _imePrevious.Length; i < text.Length; i++)
                _window?.PushChar(text[i]);
        }
        else if (text.Length < _imePrevious.Length)
        {
            for (var i = text.Length; i < _imePrevious.Length; i++)
            {
                _window?.PushKey(259, 0, true, 0);
                _window?.PushKey(259, 0, false, 0);
            }
        }
        _imePrevious = text;
    }

    private const int LayoutImportRequest = 1001;

    private void RequestLayoutImport()
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("application/json");
        StartActivityForResult(intent, LayoutImportRequest);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode == LayoutImportRequest && resultCode == Result.Ok && data?.Data is { } uri)
        {
            try
            {
                using var stream = ContentResolver?.OpenInputStream(uri);
                if (stream is not null)
                {
                    using var reader = new System.IO.StreamReader(stream);
                    var json = reader.ReadToEnd();
                    var folder = System.IO.Path.Combine(FilesDir!.AbsolutePath, "controls");
                    System.IO.Directory.CreateDirectory(folder);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "current.json"), json);
                    try
                    {
                        var external = GetExternalFilesDir(null)?.AbsolutePath;
                        if (external is not null)
                        {
                            var activeFolder = System.IO.Path.Combine(external, "pcl", "data", "Controls");
                            System.IO.Directory.CreateDirectory(activeFolder);
                            System.IO.File.WriteAllText(System.IO.Path.Combine(activeFolder, "active.json"), json);
                        }
                    }
                    catch (Exception activeException)
                    {
                        global::Android.Util.Log.Warn("WMCL.CONTROLS", "active layout write failed: " + activeException.Message);
                    }
                    _controls?.ReloadLayout();
                    global::Android.Util.Log.Info("WMCL.CONTROLS", "layout imported");
                }
            }
            catch (Exception exception)
            {
                global::Android.Util.Log.Error("WMCL.CONTROLS", "layout import failed: " + exception);
            }
        }
        base.OnActivityResult(requestCode, resultCode, data);
    }

    private void OnGameSurfaceReady(Surface surface, int width, int height)
    {
        _surfaceWidth = width;
        _surfaceHeight = height;
        _surfaceReady = true;
        _surfaceHost!.Attach(surface, width, height);
    }

    private void OnGameSurfaceSizeChanged(int width, int height)
    {
        _surfaceWidth = width;
        _surfaceHeight = height;
        _window?.Resize(width, height);
    }

    private void OnGameSurfaceGone()
    {
        _surfaceReady = false;
        _surfaceHost?.Detach();
    }

    private async void TryStart()
    {
        if (!_resumed || !_surfaceReady || IsFinishing || IsDestroyed || _run is not null)
            return;
        if (GameSurface is not { IsValid: true } surface)
            return;

        var request = _request;
        if (request is null) return;
        var operation = new CancellationTokenSource();
        _run = operation;
        _window = new AndroidGameInput(surface);

        try
        {
            ShowStatus("正在启动 Java…");
            var devicePlan = AndroidLaunchPlan.ForDevice(request.Plan, this);
            if (devicePlan.MainClass == "pcl.sdl.PclMain")
            {
                var sdlRuntime = AndroidLwjglAssets.EnsureInstalled(this, "3.4.3");
                var sdlPath = System.IO.Path.Combine(
                    sdlRuntime.NativeDirectory ?? FilesDir!.AbsolutePath, "libSDL3.so");
                AndroidSdlBridge.Prepare(this, surface, GameView?.Parent as ViewGroup, sdlPath, GameView);
                // SDL renders into its own surface and never triggers OnFrame.
                // Remove the launcher loading overlay so it cannot swallow input.
                _sdlReady = true;
                _surfaceHost!.UseSdl();
                RunOnUiThread(() => ShowStatus(null));
            }
            _inputRouter = new GameInputRouter(_window, _surfaceHost!.IsSdl);
            await InProcessJvmHost.RunAsync(
                this,
                request.Package,
                devicePlan,
                new Progress<JavaInstallProgress>(progress => ShowStatus(progress.Stage switch
                {
                    JavaInstallStage.Downloading => "正在下载 JDK…",
                    JavaInstallStage.Verifying => "正在校验 JDK…",
                    JavaInstallStage.Extracting => "正在解压 JDK…",
                    _ => "正在准备 JDK…"
                })),
                () => ShowStatus("正在启动 Minecraft…"),
                operation.Token,
                _window,
                () => RunOnUiThread(() => ShowStatus(null)));
            Complete(null);
        }
        catch (OperationCanceledException)
        {
            Complete(null);
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Error("WMCL.GAME", exception.ToString());
            Complete(exception);
        }
        finally
        {
            _window = null;
            _run = null;
            if (!IsFinishing && !IsDestroyed)
            {
                Finish();
            }
        }
    }

    private static int MapFclToGlfw(int code) => FclKeyMap.ToGlfw(code);

    private static int MapGlfwToAndroidKey(int key) => key switch
    {
        87 => 51,   // W
        65 => 29,   // A
        83 => 47,   // S
        68 => 32,   // D
        32 => 62,   // Space
        340 => 59,  // Left Shift
        341 => 113, // Left Ctrl
        256 => 111, // Escape
        69 => 33,   // E
        257 => 66,  // Enter
        258 => 61,  // Tab
        290 => 131, // F1
        291 => 132, // F2
        292 => 132, // F3 (Android only exposes F1-F12; use F3 code 132 fallback)
        262 => 22,  // Right
        263 => 21,  // Left
        264 => 20,  // Down
        265 => 19,  // Up
        _ => 0
    };

    private void OnFrame(int frames, int touches)
    {
        if (frames == 1)
            RunOnUiThread(() => ShowStatus(null));
    }


    public override void OnBackPressed()
    {
        // Back is the in-game Escape key, not "finish the activity". Finishing
        // would stop the JVM and leave a black game window when the user returns.
        if (_window is not null && _inputRouter is not null)
        {
            _inputRouter.Key(256, 111, true);
            Window?.DecorView?.PostDelayed(() => _inputRouter?.Key(256, 111, false), 33);
            return;
        }
        base.OnBackPressed();
    }

    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        if (keyCode == Keycode.Back && _inputRouter is not null)
        {
            _inputRouter.Key(256, 111, true);
            Window?.DecorView?.PostDelayed(() => _inputRouter?.Key(256, 111, false), 33);
            return true;
        }
        if (TryMapKey(keyCode, out var key))
        {
            var mods = Mods(e);
            _window?.PushKey(key, 0, true, mods);
            // FCL sends the character event together with the key press so
            // LWJGL3 games receive text input and key bindings consistently.
            var ch = e?.UnicodeChar ?? 0;
            if (ch > 0 && !e!.IsCtrlPressed) _window?.PushChar(ch);
            return true;
        }
        return base.OnKeyDown(keyCode, e);
    }

    public override bool OnKeyUp(Keycode keyCode, KeyEvent? e)
    {
        if (TryMapKey(keyCode, out var key))
        {
            _window?.PushKey(key, 0, false, Mods(e));
            return true;
        }
        return base.OnKeyUp(keyCode, e);
    }

    private static int Mods(KeyEvent? e)
    {
        if (e is null) return 0;
        var mods = 0;
        if (e.IsShiftPressed) mods |= 1;
        if (e.IsCtrlPressed) mods |= 2;
        if (e.IsAltPressed) mods |= 4;
        return mods;
    }

    private static bool TryMapKey(Keycode keyCode, out int key)
    {
        key = keyCode switch
        {
            Keycode.W => 87,
            Keycode.A => 65,
            Keycode.S => 83,
            Keycode.D => 68,
            Keycode.Space => 32,
            Keycode.ShiftLeft or Keycode.ShiftRight => 340,
            Keycode.Escape => 256,
            Keycode.E => 69,
            Keycode.Enter => 257,
            Keycode.Tab => 258,
            _ => 0
        };
        return key != 0;
    }

    private void Complete(Exception? error)
    {
        if (_completed) return;
        _completed = true;
        GameExitChannel.TryComplete(this, error, error is null ? Result.Ok : Result.Canceled);
    }

    private bool _sdlReady;

    private void ShowStatus(string? value)
    {
        if (value is not null && _sdlReady) return;
        RunOnUiThread(() =>
        {
            if (_status is null || IsDestroyed) return;
            _status.Text = value ?? string.Empty;
            _status.Visibility = value is null ? ViewStates.Gone : ViewStates.Visible;
        });
    }

    private const double DragSensitivity = 0.8;
    private int _dragX, _dragY;
    private int _downX, _downY;
    private bool _dragging;
    private bool _sdlDragging;

    private static void Patch164Resolution(string workingDirectory, int width, int height)
    {
        var options = System.IO.Path.Combine(workingDirectory, "options.txt");
        if (!System.IO.File.Exists(options)) return;
        var lines = System.IO.File.ReadAllLines(options).ToList();
        var widthFound = false;
        var heightFound = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith("overrideWidth:", StringComparison.Ordinal))
            {
                lines[i] = "overrideWidth:" + width;
                widthFound = true;
            }
            else if (lines[i].StartsWith("overrideHeight:", StringComparison.Ordinal))
            {
                lines[i] = "overrideHeight:" + height;
                heightFound = true;
            }
            else if (lines[i].StartsWith("fullscreen:", StringComparison.Ordinal))
            {
                lines[i] = "fullscreen:false";
            }
        }
        if (!widthFound) lines.Add("overrideWidth:" + width);
        if (!heightFound) lines.Add("overrideHeight:" + height);
        System.IO.File.WriteAllLines(options, lines);
    }

    private (int X, int Y) MapSdlMouse(int x, int y)
    {
        // SDL and the launcher SurfaceView share the same physical coordinates.
        return (x, y);
    }

    private (int X, int Y) MapTouch(int x, int y)
    {
        if (GameView is not { Width: > 0, Height: > 0 } view) return (x, y);
        var targetWidth = _inputWidth > 0 ? _inputWidth : _surfaceWidth;
        var targetHeight = _inputHeight > 0 ? _inputHeight : _surfaceHeight;
        var sx = targetWidth > 0 ? (int)((long)x * targetWidth / view.Width) : x;
        var sy = targetHeight > 0 ? (int)((long)y * targetHeight / view.Height) : y;
        return (sx, sy);
    }

    private void OnDown(int x, int y)
    {
        var (sx, sy) = MapTouch(x, y);
        _downX = _dragX = sx;
        _downY = _dragY = sy;
        _dragging = false;
        _sdlDragging = false;
    }

    private void OnTouch(int x, int y, bool pressed)
    {
        var (sx, sy) = MapTouch(x, y);
        if (pressed && TryHotbarTap(sx, sy)) return;

        if (pressed)
        {
            _downX = _dragX = sx;
            _downY = _dragY = sy;
            _dragging = false;
        }
        else
        {
            _dragging = false;
        }
        _inputRouter?.Touch(sx, sy, pressed);
    }

    private bool TryHotbarTap(int x, int y)
    {
        var width = GameView?.Width ?? _surfaceWidth;
        var height = GameView?.Height ?? _surfaceHeight;
        if (width <= 0 || height <= 0 || y < height * 0.90) return false;
        // Read the scale Minecraft actually renders with. Do not derive it
        // from Android density: GUI scale is a Minecraft option.
        var guiScale = 0;
        try
        {
            var probe = File.ReadAllText("/sdcard/Download/DSH-Go/pcl-gui.txt");
            var first = probe.Split(' ')[0];
            guiScale = int.Parse(first);
        }
        catch
        {
            return false;
        }
        if (guiScale <= 0) return false;
        var slotPixels = 20.0 * guiScale;
        var span = 9.0 * slotPixels;
        var left = (width - span) / 2.0;
        if (x < left || x >= left + span) return false;
        var slot = Math.Clamp((int)((x - left) / slotPixels), 0, 8);
        _inputRouter?.Key(49 + slot, 8 + slot, true);
        Window?.DecorView?.PostDelayed(() => _inputRouter?.Key(49 + slot, 8 + slot, false), 33);
        return true;
    }

    private void OnUp(int x, int y)
    {
        if (!_sdlDragging) return;
        var (sx, sy) = MapTouch(x, y);
        _inputRouter?.TouchUp(sx, sy);
        _sdlDragging = false;
        _dragging = false;
    }

    private void OnMove(int x, int y)
    {
        var (sx, sy) = MapTouch(x, y);
        if (!_dragging)
        {
            // A tap must not generate any cursor event.
            if (Math.Abs(sx - _downX) + Math.Abs(sy - _downY) < 12) return;
            _dragging = true;
            _dragX = _downX;
            _dragY = _downY;
        }

        var dx = (sx - _dragX) * DragSensitivity;
        var dy = (sy - _dragY) * DragSensitivity;
        _dragX = sx;
        _dragY = sy;
        // In-game look is relative mouse motion, not an absolute cursor position.
        _inputRouter?.Pointer(sx, sy, (int)dx, (int)dy);
        // Only drag with an absolute cursor when the game has released the
        // mouse grab (GUI screens). While looking around, the mouse is grabbed
        // and an absolute left-button drag would trigger an attack every time.
        var guiDrag = _surfaceHost?.IsSdl == true
            ? !AndroidSdlBridge.IsRelativeMouseMode()
            : !AndroidLwjglSurface.IsCursorDisabled();
        if (guiDrag)
        {
            if (!_sdlDragging)
            {
                _sdlDragging = true;
                _inputRouter?.TouchDown(_downX, _downY);
            }
            _inputRouter?.TouchMove(sx, sy);
        }
        else
        {
            _sdlDragging = false;
        }
    }

    private void OnScroll(int dx, int dy)
    {
        // Two-finger vertical drag: pixel delta -> GLFW wheel units.
        _window?.PushScroll(dx, dy);
    }

    private sealed class ImeWatcher(Action<string> changed, Func<bool> suppressed)
        : Java.Lang.Object, ITextWatcher
    {
        public void AfterTextChanged(IEditable? s)
        {
            if (!suppressed()) changed(s?.ToString() ?? "");
        }

        public void BeforeTextChanged(Java.Lang.ICharSequence? s, int start, int count, int after) { }
        public void OnTextChanged(Java.Lang.ICharSequence? s, int start, int before, int count) { }
    }
}
