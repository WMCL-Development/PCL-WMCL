using Android.App;
using Android.Views;
using Java.Lang;
using Java.Lang.Reflect;

namespace PCL.Android;

/// <summary>
/// Initializes the real SDL3 Android Java bridge in the ART Activity process.
/// The game JVM later uses the same SDL state through its native bridge.
/// </summary>
internal static class AndroidSdlBridge
{
    private static bool _prepared;

    public static void Prepare(Activity activity, Surface surface, ViewGroup? layout, string? sdlPath, View? inputView = null)
    {
        if (_prepared) return;
        _prepared = true;
        try
        {
            var appContext = global::Android.App.Application.Context;
            using var loader = appContext.ClassLoader;
            using var type = Class.ForName("pcl.sdl.PclSdlBridge", true, loader);
            using var objectClass = Class.ForName("java.lang.Object");
            using var stringClass = Class.ForName("java.lang.String");
            using var method = type.GetMethod("prepare",
                objectClass, objectClass, objectClass, stringClass);
            method.Invoke(null, new Java.Lang.Object[]
            {
                activity, surface, layout, new Java.Lang.String(sdlPath ?? string.Empty)
            });
            if (inputView is not null)
            {
                using var attach = type.GetMethod("attachInput", objectClass);
                attach.Invoke(null, new Java.Lang.Object[] { inputView });
            }
        }
        catch (Throwable exception)
        {
        }
    }

    public static bool IsRelativeMouseMode()
    {
        if (!_prepared) return false;
        try
        {
            var context = global::Android.App.Application.Context;
            using var loader = context.ClassLoader;
            using var type = Class.ForName("pcl.sdl.PclSdlBridge", true, loader);
            using var method = type.GetMethod("isRelativeMouseMode");
            using var result = method.Invoke(null, null) as Java.Lang.Boolean;
            return result?.BooleanValue() == true;
        }
        catch (Throwable exception)
        {
            return false;
        }
    }

    public static void DetachSurface()
    {
        if (!_prepared) return;
        try
        {
            var context = global::Android.App.Application.Context;
            using var loader = context.ClassLoader;
            using var type = Class.ForName("pcl.sdl.PclSdlBridge", true, loader);
            using var method = type.GetMethod("detachSurface");
            method.Invoke(null, null);
        }
        catch (Throwable exception)
        {
        }
    }

    public static void SendKey(int key, bool down)
    {
        if (!_prepared) return;
        try
        {
            var context = global::Android.App.Application.Context;
            using var loader = context.ClassLoader;
            using var type = Class.ForName("pcl.sdl.PclSdlBridge", true, loader);
            using var integerClass = Class.ForName("java.lang.Integer");
            using var booleanClass = Class.ForName("java.lang.Boolean");
            using var method = type.GetMethod("sendKey", integerClass, booleanClass);
            method.Invoke(null, new Java.Lang.Object[]
            {
                Java.Lang.Integer.ValueOf(key),
                Java.Lang.Boolean.ValueOf(down)
            });
        }
        catch (Throwable exception)
        {
        }
    }

    public static void SendMouseRelative(int button, int action, int dx, int dy)
    {
        if (!_prepared) return;
        try
        {
            var context = global::Android.App.Application.Context;
            using var loader = context.ClassLoader;
            using var type = Class.ForName("pcl.sdl.PclSdlBridge", true, loader);
            using var integerClass = Class.ForName("java.lang.Integer");
            using var floatClass = Class.ForName("java.lang.Float");
            using var method = type.GetMethod("sendMouseRelative", integerClass, integerClass, floatClass, floatClass);
            method.Invoke(null, new Java.Lang.Object[]
            {
                Java.Lang.Integer.ValueOf(button),
                Java.Lang.Integer.ValueOf(action),
                Java.Lang.Float.ValueOf(dx),
                Java.Lang.Float.ValueOf(dy)
            });
        }
        catch (Throwable exception)
        {
        }
    }

    public static void SendScroll(int x, int y)
    {
        if (!_prepared) return;
        try
        {
            var context = global::Android.App.Application.Context;
            using var loader = context.ClassLoader;
            using var type = Class.ForName("pcl.sdl.PclSdlBridge", true, loader);
            using var floatClass = Class.ForName("java.lang.Float");
            using var method = type.GetMethod("sendScroll", floatClass, floatClass);
            method.Invoke(null, new Java.Lang.Object[]
            {
                Java.Lang.Float.ValueOf(x),
                Java.Lang.Float.ValueOf(y)
            });
        }
        catch (Throwable exception)
        {
        }
    }

    public static void SendMouse(int button, int action, int x, int y)
    {
        if (!_prepared) return;
        try
        {
            var appContext = global::Android.App.Application.Context;
            using var loader = appContext.ClassLoader;
            using var type = Class.ForName("pcl.sdl.PclSdlBridge", true, loader);
            using var intClass = Class.ForName("java.lang.Integer");
            using var floatClass = Class.ForName("java.lang.Float");
            using var method = type.GetMethod("sendMouse", intClass, intClass, floatClass, floatClass);
            method.Invoke(null, new Java.Lang.Object[]
            {
                Java.Lang.Integer.ValueOf(button),
                Java.Lang.Integer.ValueOf(action),
                Java.Lang.Float.ValueOf(x),
                Java.Lang.Float.ValueOf(y)
            });
        }
        catch (Throwable exception)
        {
        }
    }

    public static void UpdateSurface(Surface surface, int width, int height)
    {
        if (!_prepared) return;
        try
        {
            var appContext = global::Android.App.Application.Context;
            using var loader = appContext.ClassLoader;
            using var type = Class.ForName("pcl.sdl.PclSdlBridge", true, loader);
            using var objectClass = Class.ForName("java.lang.Object");
            using var integerClass = Class.ForName("java.lang.Integer");
            using var method = type.GetMethod("surfaceReady", objectClass, integerClass, integerClass);
            method.Invoke(null, new Java.Lang.Object[]
            {
                surface,
                Java.Lang.Integer.ValueOf(width),
                Java.Lang.Integer.ValueOf(height)
            });
        }
        catch (Throwable exception)
        {
        }
    }

}
