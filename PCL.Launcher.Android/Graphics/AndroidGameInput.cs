using Android.Views;

namespace PCL.Android;

// In-process input bus for the game Activity. This used to be the Binder bridge to
// the :jvm service; A keeps the same event names but forwards directly to the host.
internal sealed class AndroidGameInput(Surface surface)
{
    public Surface? Surface { get; private set; } = surface;
    public event Action<Surface?>? SurfaceReplaced;
    public event Action<int, int, bool>? Touched;
    public event Action<int, int>? Moved;
    public event Action<int, int>? Scrolled;
    public event Action<int, int, int, int>? PointerMoved;
    public event Action<int, int, int, int>? KeyPressed;
    public event Action<int>? CharTyped;
    public event Action<int, int, int, bool>? MouseButtonPushed;
    public event Action<int, int>? Resized;
    public event Action? Resumed;

    public void Resume() => Resumed?.Invoke();

    public void ReplaceSurface(Surface? next)
    {
        Surface = next;
        SurfaceReplaced?.Invoke(next);
    }

    public void PushTouch(int x, int y, bool pressed) => Touched?.Invoke(x, y, pressed);
    public void PushMove(int x, int y) => Moved?.Invoke(x, y);
    public void PushPointer(int x, int y, int dx, int dy) => PointerMoved?.Invoke(x, y, dx, dy);
    public void PushKey(int key, int scancode, bool pressed, int mods) =>
        KeyPressed?.Invoke(key, scancode, pressed ? 1 : 0, mods);
    public void PushChar(int codepoint) => CharTyped?.Invoke(codepoint);
    public void PushScroll(int dx, int dy) => Scrolled?.Invoke(dx, dy);
    public void PushMouseButton(int button, int x, int y, bool pressed) =>
        MouseButtonPushed?.Invoke(button, x, y, pressed);
    public void Resize(int width, int height) => Resized?.Invoke(width, height);
}
