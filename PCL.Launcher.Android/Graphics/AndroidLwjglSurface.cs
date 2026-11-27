using System.Runtime.InteropServices;
using Android.App;
using Android.Opengl;
using Android.Runtime;
using Android.Util;
using Android.Views;

namespace PCL.Android;

/// <summary>
/// Owns the Android EGL window and exposes it to the official GLFW bindings through
/// WMCL's single-window ABI. Only one instance exists per game Activity process.
/// </summary>
internal sealed unsafe class AndroidLwjglSurface : IDisposable
{
    private const string LogTag = "WMCL.GLFW";
    private const string ShimName = "libwmcl_glfw.so";
    private const string TranslatorName = "libSimpleFPEWrapper.so";
    private const string MobileGluesName = "libGL.so";

    [DllImport("libc", SetLastError = true)]
    private static extern int setenv(string name, string value, int overwrite);
    private static AndroidLwjglSurface? _current;
    private Surface? _window;
    private readonly bool _ownsWindow;
    private readonly Action<int, int> _frame;
    private readonly object _surfaceLock = new();
    private Surface? _pendingSurface;
    private bool _hasPendingSurface;
    private nint _config;
    private nint _shim;
    private nint _gles;
    private nint _translator;
    private TranslatorEgl? _egl;
    private nint _nativeWindow;
    private nint _display;
    private nint _surface;
    private nint _context;
    private int _touches;
    private int _frames;
    private int _lastFrame = -1;
    private bool _initialized;
    private bool _isCurrent;
    private bool _attached;
    private LegacyEgl _legacy;

    public AndroidLwjglSurface(Surface window, Action<int, int> frame, bool ownsWindow = true)
    {
        _window = window;
        _ownsWindow = ownsWindow;
        _frame = frame;
    }

    public int LastFrame => Volatile.Read(ref _lastFrame);

    public void ReplaceSurface(Surface? next)
    {
        lock (_surfaceLock)
        {
            _pendingSurface = next;
            _hasPendingSurface = true;
        }
    }

    /// <summary>Called on the HotSpot render thread; swaps the EGL window surface only.</summary>
    private bool ApplyPendingSurface()
    {
        Surface? next;
        lock (_surfaceLock)
        {
            if (!_hasPendingSurface) return true;
            _hasPendingSurface = false;
            next = _pendingSurface;
            _pendingSurface = null;
        }

        if (_egl is null)
            return next is not null;

        if (_isCurrent)
        {
            _egl.MakeCurrent(_display, 0, 0, 0);
            _isCurrent = false;
        }
        if (_surface != 0)
        {
            _egl.DestroySurface(_display, _surface);
            _surface = 0;
        }
        if (_nativeWindow != 0)
        {
            ANativeWindowRelease(_nativeWindow);
            _nativeWindow = 0;
        }

        if (next is null || !next.IsValid)
            return false;

        _window = next;
        _nativeWindow = ANativeWindowFromSurface(JNIEnv.Handle, next.Handle);
        if (_nativeWindow == 0)
        {
            Log.Warn(LogTag, "resume: ANativeWindowFromSurface failed");
            return false;
        }
        _surface = _egl.CreateWindowSurface(_display, _config, _nativeWindow, [TranslatorEgl.None]);
        if (_surface == 0) return false;
        // Do not bind here: this runs on the Android UI thread. The render thread
        // binds when it next calls glfwMakeContextCurrent/glfwGetProcAddress.
        _isCurrent = false;
        Log.Info(LogTag, "EGL surface replaced valid=" + next.IsValid);
        return true;
    }

    /// <summary>Creates the GLES context, then hands it to the GLFW shim. Runs on the Java thread.</summary>
    public void Attach()
    {
        if (!_window.IsValid)
            throw new InvalidOperationException("Android Surface is no longer valid.");
        var appNativeForGl = Application.Context.ApplicationInfo?.NativeLibraryDir;
        _gles = NativeLibrary.Load(string.IsNullOrEmpty(appNativeForGl)
            ? MobileGluesName
            : Path.Combine(appNativeForGl, MobileGluesName));
        _shim = NativeLibrary.Load(ShimName);

        // SFPEW sits between LWJGL and MobileGlues and provides the fixed-function
        // pipeline Minecraft 1.16.x needs. Point it at MobileGlues explicitly.
        var appNative = Application.Context.ApplicationInfo?.NativeLibraryDir;
        if (!string.IsNullOrEmpty(appNative))
        {
            setenv("SFPEW_EGL", Path.Combine(appNative, MobileGluesName), 1);
            setenv("SFPEW_LAYER", "1", 1);
            var metrics = Application.Context.Resources?.DisplayMetrics;
            if (metrics is not null)
            {
                setenv("PCL_VIEWPORT_W", metrics.WidthPixels.ToString(), 1);
                setenv("PCL_VIEWPORT_H", metrics.HeightPixels.ToString(), 1);
            }
        }
        // A desktop-GL translator must create the context itself; Android's EGL14 would hide it.
        nint translator = 0;
        var translatorPath = string.IsNullOrEmpty(appNative)
            ? TranslatorName
            : Path.Combine(appNative, TranslatorName);
        if (NativeLibrary.TryLoad(translatorPath, out translator) ||
            NativeLibrary.TryLoad(Path.Combine(appNative ?? string.Empty, MobileGluesName), out translator))
        {
            _translator = translator;
            _egl = TranslatorEgl.TryCreate(translator);
            Log.Info(LogTag, $"GL translator loaded: {TranslatorName}");
        }

        int width, height;
        if (_egl is { } egl)
        {
            _nativeWindow = ANativeWindowFromSurface(JNIEnv.Handle, _window.Handle);
            if (_nativeWindow == 0) throw new InvalidOperationException("ANativeWindow_fromSurface failed.");
            _display = egl.GetDisplay();
            if (_display == 0 || !egl.Initialize(_display))
                throw new InvalidOperationException("Translator eglInitialize failed.");
            _initialized = true;
            egl.BindOpenGlEs();
            var config = egl.ChooseConfig(_display,
            [
                TranslatorEgl.SurfaceType, TranslatorEgl.WindowBit,
                TranslatorEgl.RenderableType, TranslatorEgl.OpenGlEs3Bit,
                TranslatorEgl.RedSize, 8, TranslatorEgl.GreenSize, 8, TranslatorEgl.BlueSize, 8,
                TranslatorEgl.DepthSize, 24, TranslatorEgl.StencilSize, 8,
                TranslatorEgl.None
            ]);
            if (config == 0) throw new InvalidOperationException("Translator eglChooseConfig failed.");
            _config = config;
            // 1.16.x needs the deprecated fixed-function entry points. Ask for a
            // compatibility profile; fall back to the plain GLES3 context if the
            // translator does not implement EGL_KHR_create_context profiles.
            _context = egl.CreateContext(_display, config,
            [
                TranslatorEgl.ContextClientVersion, 3,
                TranslatorEgl.ContextOpenGlProfileMask, TranslatorEgl.OpenGlCompatibilityProfileBit,
                TranslatorEgl.None
            ]);
            if (_context == 0)
                _context = egl.CreateContext(_display, config,
                    [TranslatorEgl.ContextClientVersion, 3, TranslatorEgl.None]);
            if (_context == 0) throw new InvalidOperationException("Translator eglCreateContext failed.");
            _surface = egl.CreateWindowSurface(_display, config, _nativeWindow, [TranslatorEgl.None]);
            if (_surface == 0) throw new InvalidOperationException("Translator eglCreateWindowSurface failed.");
            egl.SurfaceAttrib(_display, _surface,
                TranslatorEgl.SwapBehavior, TranslatorEgl.BufferDestroyed);
            // EGL contexts are current per native thread. Binding here would pin the
            // context to the JVM main thread and make Minecraft's render thread fail.
            _isCurrent = false;
            if (!egl.TryQuerySize(_display, _surface, out width, out height))
            {
                width = 1280;
                height = 720;
            }
            Log.Info(LogTag, "translator EGL active");
        }
        else
        {
            var display = EGL14.EglGetDisplay(EGL14.EglDefaultDisplay);
            if (display is null || display.Equals(EGL14.EglNoDisplay))
                throw new InvalidOperationException("eglGetDisplay failed.");
            if (!EGL14.EglInitialize(display, null, 0, null, 0))
                throw new InvalidOperationException("eglInitialize failed.");
            _initialized = true;
            var configs = new EGLConfig[1];
            var count = new int[1];
            if (!EGL14.EglChooseConfig(display,
                    [EGL14.EglSurfaceType, EGL14.EglWindowBit, EGL14.EglRenderableType, TranslatorEgl.OpenGlEs3Bit,
                        EGL14.EglRedSize, 8, EGL14.EglGreenSize, 8, EGL14.EglBlueSize, 8,
                        EGL14.EglNone],
                    0, configs, 0, configs.Length, count, 0) || count[0] == 0)
                throw new InvalidOperationException("eglChooseConfig failed.");
            using var config = configs[0];
            var context = EGL14.EglCreateContext(display, config, EGL14.EglNoContext,
                [EGL14.EglContextClientVersion, 3, EGL14.EglNone], 0);
            if (context is null || context.Equals(EGL14.EglNoContext))
                throw new InvalidOperationException("eglCreateContext failed.");
            var surface = EGL14.EglCreateWindowSurface(display, config, _window, [EGL14.EglNone], 0);
            if (surface is null || surface.Equals(EGL14.EglNoSurface))
                throw new InvalidOperationException("eglCreateWindowSurface failed.");
            _isCurrent = false;
            _legacy = new LegacyEgl { Display = display, Surface = surface, Context = context };
            var size = new int[2];
            width = EGL14.EglQuerySurface(display, surface, EGL14.EglWidth, size, 0) ? Math.Max(1, size[0]) : 1280;
            height = EGL14.EglQuerySurface(display, surface, EGL14.EglHeight, size, 1) ? Math.Max(1, size[1]) : 720;
            Log.Info(LogTag, "Android EGL14 active");
        }

        Volatile.Write(ref _current, this);
        var host = new GlfwHost
        {
            Width = width,
            Height = height,
            MakeCurrent = (nint)(delegate* unmanaged<int, int>)&MakeCurrent,
            SwapBuffers = (nint)(delegate* unmanaged<int>)&SwapBuffers,
            SwapInterval = (nint)(delegate* unmanaged<int, void>)&SwapInterval,
            GetProcAddress = (nint)(delegate* unmanaged<byte*, nint>)&GetProcAddress
        };
        var attach = (delegate* unmanaged<GlfwHost*, int>)NativeLibrary.GetExport(_shim, "wmcl_glfw_attach");
        _attached = attach(&host) != 0;
        if (!_attached) throw new InvalidOperationException("wmcl_glfw_attach failed.");
        Log.Info(LogTag, $"EGL ready {width}x{height}; GLFW shim attached");
    }

    private void Present()
    {
        var frames = Interlocked.Increment(ref _frames);
        Volatile.Write(ref _lastFrame, frames);
        try { _frame(frames, Volatile.Read(ref _touches)); }
        catch (Exception exception) { Log.Warn(LogTag, exception.Message); }
    }

    public static bool IsCursorDisabled()
    {
        try
        {
            var library = NativeLibrary.Load("libwmcl_glfw.so");
            var export = NativeLibrary.GetExport(library, "wmcl_glfw_get_cursor_mode");
            var get = (delegate* unmanaged<int>)export;
            return get() == 0x34003;
        }
        catch
        {
            return false;
        }
    }

    public void Touch(int x, int y, bool pressed)
    {
        if (!_attached || _shim == 0)
        {
            global::Android.Util.Log.Warn("WMCL.INPUT", $"surface touch ignored attached={_attached} shim={_shim != 0}");
            return;
        }
        var post = (delegate* unmanaged<double, double, int, int>)NativeLibrary.GetExport(_shim, "wmcl_glfw_post_touch");
        var queued = post(x, y, pressed ? 1 : 0);
        // The counter tracks taps, not GLFW press/release events.
        if (queued != 0 && pressed) Interlocked.Increment(ref _touches);
    }

    public void Resume()
    {
        if (!_attached || _shim == 0) return;
        var resume = (delegate* unmanaged<void>)NativeLibrary.GetExport(_shim, "wmcl_glfw_resume");
        resume();
    }

    public void Move(int x, int y)
    {
        if (!_attached || _shim == 0) return;
        var post = (delegate* unmanaged<double, double, int>)NativeLibrary.GetExport(_shim, "wmcl_glfw_post_cursor");
        post(x, y);
    }

    public void MouseButton(int button, int x, int y, bool pressed)
    {
        if (!_attached || _shim == 0) return;
        var post = (delegate* unmanaged<double, double, int, int, int>)
            NativeLibrary.GetExport(_shim, "wmcl_glfw_post_mouse_button");
        post(x, y, button, pressed ? 1 : 0);
    }

    public void Scroll(double x, double y)
    {
        if (!_attached || _shim == 0) return;
        var post = (delegate* unmanaged<double, double, int>)NativeLibrary.GetExport(_shim, "wmcl_glfw_post_scroll");
        // Input is in view pixels; GLFW scroll units are wheel notches.
        post(x / 35.0, y / 35.0);
    }

    public void Pointer(double x, double y, double dx, double dy)
    {
        if (!_attached || _shim == 0) return;
        var post = (delegate* unmanaged<double, double, double, double, int>)
            NativeLibrary.GetExport(_shim, "wmcl_glfw_post_pointer");
        post(x, y, dx, dy);
    }

    public void Key(int key, int scancode, int action, int mods)
    {
        if (!_attached || _shim == 0) return;
        var post = (delegate* unmanaged<int, int, int, int, int>)
            NativeLibrary.GetExport(_shim, "wmcl_glfw_post_key");
        post(key, scancode, action, mods);
    }

    public void Char(int codepoint)
    {
        if (!_attached || _shim == 0) return;
        var post = (delegate* unmanaged<uint, int>)
            NativeLibrary.GetExport(_shim, "wmcl_glfw_post_char");
        post((uint)codepoint);
    }

    public void Resize(int width, int height)
    {
        if (!_attached || _shim == 0 || width < 1 || height < 1) return;
        var post = (delegate* unmanaged<int, int, int>)NativeLibrary.GetExport(_shim, "wmcl_glfw_post_resize");
        post(width, height);
    }

    public void RequestClose()
    {
        if (_attached && _shim != 0)
            ((delegate* unmanaged<void>)NativeLibrary.GetExport(_shim, "wmcl_glfw_request_close"))();
    }

    [UnmanagedCallersOnly]
    private static int MakeCurrent(int attach)
    {
        var current = Volatile.Read(ref _current);
        if (current is null) return 0;
        if (!current.ApplyPendingSurface()) return 0;
        if (attach == 0)
        {
            // MC 1.16 sometimes calls glfwMakeContextCurrent(NULL) from another
            // thread. EGL is single-thread-current; honouring that unbind would
            // leave the render thread without a context and every swap would fail.
            return 1;
        }
        var ok = current._egl is { } builder
            ? builder.MakeCurrent(current._display, current._surface, current._surface, current._context)
            : EGL14.EglMakeCurrent(current._legacy.Display!, current._legacy.Surface!, current._legacy.Surface!,
                current._legacy.Context!);
        current._isCurrent = ok;
        return ok ? 1 : 0;
    }

    [UnmanagedCallersOnly]
    private static int SwapBuffers()
    {
        var current = Volatile.Read(ref _current);
        if (current is null)
        {
            Log.Warn(LogTag, "swap: no current surface");
            return 0;
        }
        if (!current.ApplyPendingSurface())
        {
            Log.Warn(LogTag, "swap: pending surface not applied");
            return 0;
        }
        if (!current._isCurrent)
        {
            // 旧版本（1.7.10-1.16.5）在渲染线程上会丢失当前上下文；交换前
            // 重新绑定一次，否则 SwapBuffers 直接返回，画面会停在白屏。
            var rebound = current._egl is { } builderEgl
                ? builderEgl.MakeCurrent(current._display, current._surface, current._surface, current._context)
                : EGL14.EglMakeCurrent(current._legacy.Display!, current._legacy.Surface!,
                    current._legacy.Surface!, current._legacy.Context!);
            current._isCurrent = rebound;
            if (!rebound)
            {
                Log.Warn(LogTag, "swap: context not current, rebind failed");
                return 0;
            }
        }
        var ok = current._egl is { } egl
            ? egl.SwapBuffers(current._display, current._surface)
            : EGL14.EglSwapBuffers(current._legacy.Display!, current._legacy.Surface!);
        if (!ok) return 0;
        current.Present();
        return 1;
    }

    [UnmanagedCallersOnly]
    private static void SwapInterval(int interval) { /* Android vsync follows the surface compositor. */ }

    [UnmanagedCallersOnly]
    private static nint GetProcAddress(byte* name)
    {
        var current = Volatile.Read(ref _current);
        if (current is null || name is null) return 0;
        var symbol = Marshal.PtrToStringUTF8((nint)name);
        if (symbol is null) return 0;
        // Desktop-GL entry points such as glAlphaFunc are exported by libGL.so but
        // not returned by the translator's eglGetProcAddress. Fall back to the
        // translator's export table before falling back to GLES.
        if (current._egl is { } hookEgl && hookEgl.GetProcAddress(symbol) is var translated && translated != 0)
            return translated;
        if (current._translator != 0 && NativeLibrary.TryGetExport(current._translator, symbol, out var desktop))
            return desktop;
        return current._gles != 0 && NativeLibrary.TryGetExport(current._gles, symbol, out var address) ? address : 0;
    }

    public void Dispose()
    {
        RequestClose();
        Interlocked.CompareExchange(ref _current, null, this);
        if (_shim != 0)
        {
            ((delegate* unmanaged<void>)NativeLibrary.GetExport(_shim, "wmcl_glfw_detach"))();
            NativeLibrary.Free(_shim);
            _shim = 0;
        }
        if (_egl is { } egl)
        {
            if (_isCurrent) egl.MakeCurrent(_display, 0, 0, 0);
            if (_surface != 0) egl.DestroySurface(_display, _surface);
            if (_context != 0) egl.DestroyContext(_display, _context);
            if (_initialized) egl.Terminate(_display);
            _surface = _context = _display = 0;
        }
        else if (_legacy.Display is { } display && !display.Equals(EGL14.EglNoDisplay))
        {
            if (_isCurrent)
                EGL14.EglMakeCurrent(display, EGL14.EglNoSurface, EGL14.EglNoSurface, EGL14.EglNoContext);
            if (_legacy.Surface is { } surface && !surface.Equals(EGL14.EglNoSurface))
                EGL14.EglDestroySurface(display, surface);
            if (_legacy.Context is { } context && !context.Equals(EGL14.EglNoContext))
                EGL14.EglDestroyContext(display, context);
            if (_initialized) EGL14.EglTerminate(display);
            EGL14.EglReleaseThread();
        }
        if (_translator != 0)
        {
            NativeLibrary.Free(_translator);
            _translator = 0;
        }
        if (_gles != 0)
        {
            NativeLibrary.Free(_gles);
            _gles = 0;
        }
        if (_nativeWindow != 0)
        {
            ANativeWindowRelease(_nativeWindow);
            _nativeWindow = 0;
        }
        _attached = false;
        if (_ownsWindow)
            _window.Dispose();
        Log.Info(LogTag, $"EGL released; frames={_frames} touches={_touches}");
    }

    private readonly struct LegacyEgl
    {
        public EGLDisplay? Display { get; init; }
        public EGLSurface? Surface { get; init; }
        public EGLContext? Context { get; init; }
    }

    internal static nint AcquireNativeWindow(Surface surface) =>
        ANativeWindowFromSurface(JNIEnv.Handle, surface.Handle);

    [DllImport("libandroid.so", EntryPoint = "ANativeWindow_fromSurface")]
    private static extern nint ANativeWindowFromSurface(nint env, nint surface);

    [DllImport("libandroid.so", EntryPoint = "ANativeWindow_release")]
    private static extern void ANativeWindowRelease(nint window);

    [DllImport("libandroid.so", EntryPoint = "ANativeWindow_getWidth")]
    private static extern int ANativeWindowGetWidth(nint window);

    [DllImport("libandroid.so", EntryPoint = "ANativeWindow_getHeight")]
    private static extern int ANativeWindowGetHeight(nint window);

    [DllImport("libandroid.so", EntryPoint = "ANativeWindow_setBuffersGeometry")]
    private static extern int ANativeWindowSetBuffersGeometry(nint window, int width, int height, int format);

    [StructLayout(LayoutKind.Sequential)]
    private struct GlfwHost
    {
        public int Width;
        public int Height;
        public nint MakeCurrent;
        public nint SwapBuffers;
        public nint SwapInterval;
        public nint GetProcAddress;
    }
}
