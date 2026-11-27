using Android.Views;

namespace PCL.Android;

/// <summary>
/// Owns the attach/detach generation for the game surface. Calls that arrive
/// for an older Surface are ignored, which prevents a late SurfaceGone callback
/// from detaching the newer SDL window after resume.
/// </summary>
internal sealed class GameSurfaceHost(
    Action<Surface, int, int> legacyAttach,
    Action legacyDetach,
    Action<Surface, int, int> sdlAttach,
    Action sdlDetach)
{
    private int _generation;
    private bool _sdl;

    public bool IsSdl => _sdl;

    public void UseSdl()
    {
        _sdl = true;
    }

    public void Attach(Surface surface, int width, int height)
    {
        var generation = ++_generation;
        if (_sdl) sdlAttach(surface, width, height);
        else legacyAttach(surface, width, height);
        GC.KeepAlive(generation);
    }

    public void Detach()
    {
        _generation++;
        if (_sdl) sdlDetach();
        else legacyDetach();
    }
}
