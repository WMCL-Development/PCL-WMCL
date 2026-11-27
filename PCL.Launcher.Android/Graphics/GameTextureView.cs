using Android.Content;
using Android.Graphics;
using Android.Views;

namespace PCL.Android;

internal sealed class GameTextureView : TextureView, TextureView.ISurfaceTextureListener
{
    public event Action<Surface, int, int>? SurfaceReady;
    public event Action<int, int>? SurfaceSizeChanged;
    public event Action? SurfaceGone;

    public Surface? GameSurface { get; private set; }

    public GameTextureView(Context context) : base(context)
    {
        SurfaceTextureListener = this;
        Focusable = false;
        FocusableInTouchMode = false;
    }

    public void ReleaseSurface()
    {
        GameSurface?.Release();
        GameSurface = null;
    }

    public void OnSurfaceTextureAvailable(SurfaceTexture surface, int width, int height)
    {
        surface.SetDefaultBufferSize(width, height);
        GameSurface?.Release();
        GameSurface = new Surface(surface);
        SurfaceReady?.Invoke(GameSurface, width, height);
    }

    public void OnSurfaceTextureSizeChanged(SurfaceTexture surface, int width, int height)
    {
        surface.SetDefaultBufferSize(width, height);
        SurfaceSizeChanged?.Invoke(width, height);
    }

    public bool OnSurfaceTextureDestroyed(SurfaceTexture surface)
    {
        GameSurface?.Release();
        GameSurface = null;
        SurfaceGone?.Invoke();
        return true;
    }

    public void OnSurfaceTextureUpdated(SurfaceTexture surface)
    {
    }
}
