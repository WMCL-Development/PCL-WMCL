namespace PCL.Android;

/// <summary>
/// Single input decision point for both rendering backends. 26.2 keeps using
/// AndroidGameInput (whose events AndroidLwjglSurface consumes); 26.3 forwards
/// the same logical events to the SDL Java bridge.
/// </summary>
internal sealed class GameInputRouter(AndroidGameInput input, bool sdl)
{
    public void Key(int glfwKey, int androidKey, bool pressed)
    {
        if (sdl)
        {
            if (androidKey != 0) AndroidSdlBridge.SendKey(androidKey, pressed);
            return;
        }
        input.PushKey(glfwKey, 0, pressed, 0);
    }

    public void MouseButton(int button, int x, int y, bool pressed)
    {
        if (sdl)
        {
            var state = button switch { 0 => 1, 1 => 4, _ => 2 };
            AndroidSdlBridge.SendMouse(state, pressed ? 0 : 1, x, y);
            return;
        }
        input.PushMouseButton(button, x, y, pressed);
    }

    public void Pointer(int x, int y, int dx, int dy)
    {
        if (sdl)
        {
            AndroidSdlBridge.SendMouseRelative(0, 2, dx, dy);
            return;
        }
        input.PushPointer(x, y, dx, dy);
    }

    public void Scroll(int delta)
    {
        var pixels = delta * 35;
        if (sdl)
        {
            AndroidSdlBridge.SendScroll(0, pixels);
            return;
        }
        input.PushScroll(0, pixels);
    }

    public void TouchDown(int x, int y)
    {
        if (sdl)
        {
            AndroidSdlBridge.SendMouse(0, 2, x, y);
            AndroidSdlBridge.SendMouse(1, 0, x, y);
            return;
        }
        input.PushMouseButton(0, x, y, true);
        input.PushMove(x, y);
    }

    public void TouchMove(int x, int y)
    {
        if (sdl) AndroidSdlBridge.SendMouse(1, 2, x, y);
        else input.PushMove(x, y);
    }

    public void TouchUp(int x, int y)
    {
        if (sdl)
        {
            AndroidSdlBridge.SendMouse(0, 2, x, y);
            AndroidSdlBridge.SendMouse(0, 1, x, y);
            return;
        }
        input.PushMouseButton(0, x, y, false);
    }

    public void Touch(int x, int y, bool pressed)
    {
        if (sdl)
        {
            AndroidSdlBridge.SendMouse(0, 2, x, y);
            AndroidSdlBridge.SendMouse(pressed ? 1 : 0, pressed ? 0 : 1, x, y);
            return;
        }
        input.PushTouch(x, y, pressed);
    }
}
