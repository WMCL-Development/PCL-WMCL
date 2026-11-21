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
        _view = new GameSurfaceView(this, OnTouch);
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
        SetContentView(root);
    }

    protected override void OnResume()
    {
        base.OnResume();
        _resumed = true;
        TryStart();
    }

    protected override void OnPause()
    {
        _resumed = false;
        _run?.Cancel();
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
        public void SurfaceCreated(ISurfaceHolder holder) { }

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
            activity._run?.Cancel();
        }
    }

    private void OnTouch(int x, int y, bool pressed)
    {
        if (_view is not { Width: > 0, Height: > 0 } view) return;

        // The SurfaceView may be composited at a different buffer size than the view,
        // especially on devices that use display resolution scaling.  GLFW and
        // Minecraft use the surface size, while MotionEvent is in view pixels.
        var sx = _surfaceWidth > 0 ? (int)((long)x * _surfaceWidth / view.Width) : x;
        var sy = _surfaceHeight > 0 ? (int)((long)y * _surfaceHeight / view.Height) : y;
        global::Android.Util.Log.Info("WMCL.TOUCH",
            $"raw={x},{y} view={view.Width}x{view.Height} surface={_surfaceWidth}x{_surfaceHeight} mapped={sx},{sy} pressed={pressed}");
        _window?.PushTouch(sx, sy, pressed);
    }

    private sealed class GameSurfaceView(Context context, Action<int, int, bool> touch) : SurfaceView(context)
    {
        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (Width <= 0 || Height <= 0 || e is null) return true;
            var action = e.ActionMasked;
            if (action is MotionEventActions.Down or MotionEventActions.Move or MotionEventActions.Up)
                touch((int)e.GetX(), (int)e.GetY(), action is MotionEventActions.Down or MotionEventActions.Move);
            if (action == MotionEventActions.Up) PerformClick();
            return true;
        }

        public override bool PerformClick()
        {
            base.PerformClick();
            return true;
        }
    }
}
