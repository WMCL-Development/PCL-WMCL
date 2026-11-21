using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using OperationCanceledException = System.OperationCanceledException;

namespace PCL.Android;

/// <summary>
/// Production game window: owns the SurfaceView, forwards touches/resizes to the launcher
/// :jvm process, and keeps the Surface alive until HotSpot exits. The window path is the
/// same one the former graphics probe used; only the probe status UI has been replaced.
/// </summary>
[Activity(Exported = false, Theme = "@android:style/Theme.DeviceDefault.NoActionBar",
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class AndroidGameActivity : Activity
{
    private AndroidGameRequest? _request;
    private GameSurfaceView? _view;
    private TextView? _status;
    private LinearLayout? _controls;
    private SurfaceCallback? _callback;
    private CancellationTokenSource? _run;
    private AndroidLwjglWindow? _window;
    private bool _resumed;
    private bool _surfaceReady;
    private bool _completed;
    private int _surfaceWidth;
    private int _surfaceHeight;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _request = AndroidGameHost.TakePending();
        if (_request is null || AndroidJavaPaths.IsJvmProcess)
        {
            Finish();
            return;
        }

        Window?.AddFlags(WindowManagerFlags.Fullscreen | WindowManagerFlags.KeepScreenOn);
        var root = new FrameLayout(this);
        root.SetBackgroundColor(Color.Black);
        _view = new GameSurfaceView(this, OnTouch, OnMove, OnScroll, OnDown);
        _callback = new SurfaceCallback(this);
        _view.Holder?.AddCallback(_callback);
        root.AddView(_view, new FrameLayout.LayoutParams(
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
        AddVirtualControls(root);
        SetContentView(root);
        EnterImmersiveMode();
    }

    protected override void OnResume()
    {
        base.OnResume();
        _resumed = true;
        EnterImmersiveMode();
        TryStart();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus) EnterImmersiveMode();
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
        _resumed = false;
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        _run?.Cancel();
        if (_callback is { } callback)
        {
            _view?.Holder?.RemoveCallback(callback);
            callback.Dispose();
        }

        _window = null;
        _status = null;
        AndroidGameHost.Complete(null);
        base.OnDestroy();
    }

    private async void TryStart()
    {
        if (!_resumed || !_surfaceReady || IsFinishing || IsDestroyed || _run is not null)
            return;
        if (_view?.Holder?.Surface is not { IsValid: true } surface)
            return;

        var request = _request;
        if (request is null) return;
        var operation = new CancellationTokenSource();
        _run = operation;
        _window = new AndroidLwjglWindow(surface, OnFrame);

        try
        {
            ShowStatus("正在启动 Java…");
            await AndroidJvmSession.RunAsync(
                this,
                request.Package,
                AndroidLaunchPlan.ForDevice(request.Plan, this),
                new Progress<JavaInstallProgress>(progress => ShowStatus(progress.Stage switch
                {
                    JavaInstallStage.Downloading => "正在下载 JDK…",
                    JavaInstallStage.Verifying => "正在校验 JDK…",
                    JavaInstallStage.Extracting => "正在解压 JDK…",
                    _ => "正在准备 JDK…"
                })),
                () => ShowStatus("正在启动 Minecraft…"),
                TimeSpan.FromMinutes(30),
                operation.Token,
                _window);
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
            if (!IsFinishing && !IsDestroyed) Finish();
        }
    }

    private void OnFrame(int frames, int touches)
    {
        if (frames == 1)
            RunOnUiThread(() => ShowStatus(null));
    }

    private void AddVirtualControls(FrameLayout root)
    {
        var density = Resources?.DisplayMetrics?.Density ?? 1;
        int Dp(int value) => (int)(value * density);

        _controls = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        _controls.SetBackgroundColor(Color.Argb(120, 0, 0, 0));
        _controls.SetPadding(Dp(6), Dp(4), Dp(6), Dp(4));
        var keys = new (string Label, int Key)[]
        {
            ("W", 87), ("A", 65), ("S", 83), ("D", 68),
            ("空格", 32), ("Shift", 340), ("Esc", 256), ("E", 69), ("Enter", 257)
        };
        foreach (var (label, key) in keys)
        {
            var button = new Button(this) { Text = label, TextSize = 12 };
            button.SetTextColor(Color.White);
            button.SetBackgroundColor(Color.Argb(180, 60, 60, 60));
            button.SetOnTouchListener(new KeyTouchListener(k => _window?.PushKey(k, 0, true, 0),
                k => _window?.PushKey(k, 0, false, 0), key));
            var parameters = new LinearLayout.LayoutParams(0, Dp(48), 1f);
            parameters.SetMargins(Dp(2), 0, Dp(2), 0);
            _controls.AddView(button, parameters);
        }

        var barParams = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Bottom | GravityFlags.CenterHorizontal
        };
        root.AddView(_controls, barParams);
    }

    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        if (TryMapKey(keyCode, out var key))
        {
            _window?.PushKey(key, 0, true, 0);
            return true;
        }
        return base.OnKeyDown(keyCode, e);
    }

    public override bool OnKeyUp(Keycode keyCode, KeyEvent? e)
    {
        if (TryMapKey(keyCode, out var key))
        {
            _window?.PushKey(key, 0, false, 0);
            return true;
        }
        return base.OnKeyUp(keyCode, e);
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
        AndroidGameHost.Complete(error);
    }

    private void ShowStatus(string? value)
    {
        RunOnUiThread(() =>
        {
            if (_status is null || IsDestroyed) return;
            _status.Text = value ?? string.Empty;
            _status.Visibility = value is null ? ViewStates.Gone : ViewStates.Visible;
        });
    }

    private sealed class SurfaceCallback(AndroidGameActivity activity) : Java.Lang.Object, ISurfaceHolderCallback
    {
        public void SurfaceCreated(ISurfaceHolder holder)
        {
            activity._surfaceReady = holder.Surface?.IsValid == true;
            if (activity._window is not null)
                activity._window.ReplaceSurface(holder.Surface);
            else
                activity.TryStart();
        }

        public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height)
        {
            activity._surfaceWidth = width;
            activity._surfaceHeight = height;
            activity._surfaceReady = width > 0 && height > 0;
            global::Android.Util.Log.Info("WMCL.TOUCH",
                $"surface changed {width}x{height}, view {activity._view?.Width}x{activity._view?.Height}");
            activity._window?.Resize(width, height);
            activity.TryStart();
        }

        public void SurfaceDestroyed(ISurfaceHolder holder)
        {
            activity._surfaceReady = false;
            activity._window?.ReplaceSurface(null);
        }
    }

    private const double DragSensitivity = 0.8;
    private int _dragX, _dragY;
    private int _downX, _downY;
    private bool _dragging;

    private (int X, int Y) MapTouch(int x, int y)
    {
        if (_view is not { Width: > 0, Height: > 0 } view) return (x, y);
        var sx = _surfaceWidth > 0 ? (int)((long)x * _surfaceWidth / view.Width) : x;
        var sy = _surfaceHeight > 0 ? (int)((long)y * _surfaceHeight / view.Height) : y;
        return (sx, sy);
    }

    private void OnDown(int x, int y)
    {
        var (sx, sy) = MapTouch(x, y);
        _downX = _dragX = sx;
        _downY = _dragY = sy;
        _dragging = false;
    }

    private void OnTouch(int x, int y, bool pressed)
    {
        var (sx, sy) = MapTouch(x, y);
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
        _window?.PushTouch(sx, sy, pressed);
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
        _window?.PushPointer(sx, sy, (int)dx, (int)dy);
    }

    private void OnScroll(int dx, int dy)
    {
        // Two-finger vertical drag: pixel delta -> GLFW wheel units.
        _window?.PushScroll(dx, dy);
    }

    private sealed class KeyTouchListener(Action<int> down, Action<int> up, int key)
        : Java.Lang.Object, View.IOnTouchListener
    {
        public bool OnTouch(View? v, MotionEvent? e)
        {
            switch (e?.ActionMasked)
            {
                case MotionEventActions.Down:
                    down(key);
                    return true;
                case MotionEventActions.Up:
                case MotionEventActions.Cancel:
                    up(key);
                    return true;
            }
            return true;
        }
    }

    private sealed class GameSurfaceView(
        Context context,
        Action<int, int, bool> touch,
        Action<int, int> move,
        Action<int, int> scroll,
        Action<int, int> down) : SurfaceView(context)
    {
        private float _lastX, _lastY;
        private float _downX, _downY;
        private long _downTime;
        private bool _multi;
        private bool _dragged;

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (Width <= 0 || Height <= 0 || e is null) return true;
            var action = e.ActionMasked;
            switch (action)
            {
                case MotionEventActions.Down:
                    _multi = false;
                    _dragged = false;
                    _downX = _lastX = e.GetX();
                    _downY = _lastY = e.GetY();
                    _downTime = e.EventTime;
                    // Do not click on DOWN: a second finger may arrive and turn this
                    // gesture into a scroll. The click decision is made on UP.
                    down((int)_downX, (int)_downY);
                    break;
                case MotionEventActions.PointerDown:
                    _multi = true;
                    _lastX = Average(e, true);
                    _lastY = Average(e, false);
                    break;
                case MotionEventActions.Move:
                    if (_multi || e.PointerCount >= 2)
                    {
                        _multi = true;
                        var y = Average(e, false);
                        var dy = (int)(y - _lastY);
                        _lastY = y;
                        if (dy != 0) scroll(0, dy);
                    }
                    else
                    {
                        if (Math.Abs(e.GetX() - _downX) + Math.Abs(e.GetY() - _downY) > 12)
                            _dragged = true;
                        move((int)e.GetX(), (int)e.GetY());
                    }
                    break;
                case MotionEventActions.PointerUp:
                    _multi = e.PointerCount > 2;
                    _lastX = Average(e, true);
                    _lastY = Average(e, false);
                    _dragged = true;
                    break;
                case MotionEventActions.Up:
                    var upX = e.GetX();
                    var upY = e.GetY();
                    var isTap = !_multi && !_dragged &&
                                Math.Abs(upX - _downX) + Math.Abs(upY - _downY) <= 12 &&
                                e.EventTime - _downTime <= 250;
                    if (isTap)
                    {
                        // A click is a short press/release pair at the release point.
                        touch((int)upX, (int)upY, true);
                        touch((int)upX, (int)upY, false);
                        PerformClick();
                    }
                    _multi = false;
                    _dragged = false;
                    break;
                case MotionEventActions.Cancel:
                    _multi = false;
                    _dragged = false;
                    break;
            }
            return true;
        }

        private static float Average(MotionEvent e, bool x)
        {
            var sum = 0f;
            for (var i = 0; i < e.PointerCount; i++)
                sum += x ? e.GetX(i) : e.GetY(i);
            return e.PointerCount == 0 ? 0 : sum / e.PointerCount;
        }

        public override bool PerformClick()
        {
            base.PerformClick();
            return true;
        }
    }
}
