using Android.Content;
using Android.Graphics;
using Android.Views;

namespace PCL.Android;

/// <summary>
/// SDL3 on Android expects a SurfaceView-backed native window. TextureView only
/// provides an EGL consumer surface, which makes SDL fall back to software.
/// </summary>
internal sealed class GameSurfaceView : SurfaceView, ISurfaceHolderCallback
{
    public event Action<Surface, int, int>? SurfaceReady;
    public event Action<int, int>? SurfaceSizeChanged;
    public event Action? SurfaceGone;

    public Surface? GameSurface => Holder?.Surface;

    public GameSurfaceView(Context context) : base(context)
    {
        Holder?.AddCallback(this);
        Holder?.SetFormat(Format.Rgba8888);
        Focusable = false;
        FocusableInTouchMode = false;
    }

    public void SurfaceCreated(ISurfaceHolder holder)
    {
        var surface = holder.Surface;
        if (surface is { IsValid: true })
            SurfaceReady?.Invoke(surface, Width, Height);
    }

    public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height)
    {
        SurfaceSizeChanged?.Invoke(width, height);
    }

    public void SurfaceDestroyed(ISurfaceHolder holder)
    {
        SurfaceGone?.Invoke();
    }

    public void ReleaseSurface()
    {
    }
}
