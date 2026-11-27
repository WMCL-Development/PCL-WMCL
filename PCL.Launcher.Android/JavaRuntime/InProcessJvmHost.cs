using Android.Content;
using Android.Views;
using PCL.Core.IO.Net;
using System.Runtime.InteropServices;

namespace PCL.Android;

/// <summary>
/// Hosts the Android HotSpot runtime in the launcher process. This is the A path:
/// the game activity owns the Surface, the JVM runs on a dedicated native thread,
/// and input/frame/surface calls stay in-process instead of crossing Binder.
/// </summary>
internal static class InProcessJvmHost
{
    private const string LogTag = "WMCL.INPROC";

    public static async Task RunAsync(
        Context context,
        JavaRuntimePackage package,
        JavaLaunchPlan plan,
        IProgress<JavaInstallProgress>? installProgress,
        Action? onStarting,
        CancellationToken cancellationToken,
        AndroidGameInput window,
        Action? onFirstFrame)
    {
        if (!AndroidJavaPaths.IsSupported)
            throw new PlatformNotSupportedException("目前只有 arm64-v8a 的 Android JDK 发行包。");

        var root = AndroidJavaPaths.Runtimes(context);
        if (JavaRuntimeInstaller.FindInstalled(root, package) is null)
        {
            using var client = NetworkService.GetClient();
            client.Timeout = Timeout.InfiniteTimeSpan;
            var installer = new JavaRuntimeInstaller(root, client);
            await installer.EnsureInstalledAsync(package, installProgress, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        onStarting?.Invoke();

        var graphics = new AndroidLwjglSurface(window.Surface!, (frames, _) =>
        {
            if (frames == 1) onFirstFrame?.Invoke();
        }, ownsWindow: false);
        window.SurfaceReplaced += graphics.ReplaceSurface;
        window.Touched += graphics.Touch;
        window.Moved += graphics.Move;
        window.PointerMoved += (x, y, dx, dy) => graphics.Pointer(x, y, dx, dy);
        window.Scrolled += (dx, dy) => graphics.Scroll(dx, dy);
        window.KeyPressed += graphics.Key;
        window.CharTyped += graphics.Char;
        window.MouseButtonPushed += graphics.MouseButton;
        window.Resized += graphics.Resize;
        window.Resumed += graphics.Resume;

        var options = AndroidJavaArguments.BuildVmOptions(plan);
        // Only 26.3+ uses the SDL main wrapper. Other versions still use the GLFW shim
        // and must attach the Surface before the JVM starts.
        // PclProbeMain is also used for GLFW; only PclMain is the SDL backend.
        var sdl = plan.MainClass == "pcl.sdl.PclMain";

        // EGL attach and JNI_CreateJavaVM block for a long time. They must never run on
        // the Android UI thread or the Activity will ANR before the game window appears.
        await Task.Run(() => RunNative(context, package, plan, root, window, graphics, options, sdl));
    }

    private static void RunNative(
        Context context,
        JavaRuntimePackage package,
        JavaLaunchPlan plan,
        string root,
        AndroidGameInput window,
        AndroidLwjglSurface graphics,
        string[] options,
        bool sdl)
    {
        var status = "OK";
        try
        {
            Directory.CreateDirectory(AndroidJavaPaths.Diagnostics(context));
            RedirectOutput(AndroidJavaPaths.Log(context));
            var runtime = JavaRuntimeInstaller.FindInstalled(root, package)
                          ?? throw new InvalidOperationException("找不到已校验的 Android JDK。");
            InjectAwtXawtDummy(context, runtime);

            var home = AndroidJavaPaths.Home(context);
            var temp = Path.Combine(context.CacheDir!.AbsolutePath, "jvm");
            Directory.CreateDirectory(home);
            Directory.CreateDirectory(temp);
            Directory.SetCurrentDirectory(plan.WorkingDirectory);
            SetNativeEnvironment("JAVA_HOME", runtime.JavaHome);
            SetNativeEnvironment("HOME", home);
            SetNativeEnvironment("TMPDIR", temp);
            // SFPEW must be enabled for every render path, not just SDL: MC
            // 1.7.10-1.16.5 use fixed-function GL and show black/white frames
            // without the compatibility layer. SDL additionally needs the
            // explicit EGL/GL library hints.
            var appNative = context.ApplicationInfo?.NativeLibraryDir;
            if (!string.IsNullOrEmpty(appNative))
            {
                var mobileGlues = Path.Combine(appNative, "libGL.so");
                if (File.Exists(mobileGlues))
                {
                    SetNativeEnvironment("SFPEW_LAYER", "1");
                    SetNativeEnvironment("SFPEW_EGL", mobileGlues);
                    // Legacy fixed-function contexts need the relaxed profile;
                    // without it SFPEW/MobileGlues produce striped, torn GUI and
                    // terrain output on 1.7.10-1.16.5.
                    SetNativeEnvironment("SFPEW_RELAXED_CONTEXT", "1");
                    SetNativeEnvironment("POJAV_RENDERER", "opengles3_mobileglues");
                    SetNativeEnvironment("LIBGL_ES", "3");
                    SetNativeEnvironment("LIBGL_EGL", "libGL.so");
                    SetNativeEnvironment("POJAVEXEC_EGL", mobileGlues);
                    if (sdl)
                    {
                        SetNativeEnvironment("SDL_EGL_LIBRARY", mobileGlues);
                        SetNativeEnvironment("SDL_OPENGL_LIBRARY", mobileGlues);
                    }
                }
            }
            var translatorSettings = Path.Combine(context.CacheDir!.AbsolutePath, "mobileglues");
            Directory.CreateDirectory(translatorSettings);
            SetNativeEnvironment("MG_DIR_PATH", translatorSettings);

            if (!sdl)
                graphics.Attach();

            // Do not cache an ANativeWindow pointer: SDL must resolve the
            // current Surface through the Java SDLSurface after resume.
            AndroidHotSpot.Run(
                runtime,
                ["-Xrs", "-XX:-UsePerfData", "-XX:+DisableAttachMechanism", .. options,
                    $"-Djava.home={runtime.JavaHome}", $"-Djava.io.tmpdir={temp}", $"-Duser.home={home}",
                    $"-XX:ErrorFile={Path.Combine(AndroidJavaPaths.Diagnostics(context), "hs_err_pid%p.log")}"],
                plan.MainClass,
                plan.GameArguments.ToArray());
        }
        catch (Exception exception)
        {
            status = exception.Message;
            global::Android.Util.Log.Error(LogTag, exception.ToString());
        }
        finally
        {
            try { graphics.Dispose(); } catch (Exception exception) { global::Android.Util.Log.Warn(LogTag, "dispose failed: " + exception.Message); }
            FlushNative(0);
            global::Android.Util.Log.Info(LogTag, "InProcessJvmHost finished status=" + status);
        }
    }

    private static void WriteNativeWindow(Surface? surface)
    {
        if (surface is not { IsValid: true }) return;
        var pointer = AndroidLwjglSurface.AcquireNativeWindow(surface);
        if (pointer == 0) return;
        var path = "/sdcard/Download/DSH-Go/sdl-window.txt";
        try
        {
            File.WriteAllText(path, pointer.ToString(System.Globalization.CultureInfo.InvariantCulture));
            global::System.Environment.SetEnvironmentVariable("PCL_SDL_WINDOW_FILE", path);
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Warn(LogTag, "write sdl window failed: " + exception.Message);
        }
    }

    private static void InjectAwtXawtDummy(Context context, InstalledJavaRuntime runtime)
    {
        var source = Path.Combine(context.ApplicationInfo?.NativeLibraryDir ?? string.Empty, "libawt_xawt.so");
        var target = Path.Combine(runtime.LibraryDirectory, "libawt_xawt.so");
        try
        {
            if (File.Exists(source) && !File.Exists(target))
                File.Copy(source, target);
        }
        catch (IOException)
        {
            // A runtime may already contain its own copy; missing dummy is not fatal.
        }
    }

    private static void RedirectOutput(string path)
    {
        using var output = File.OpenHandle(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        var fd = (int)output.DangerousGetHandle();
        if (Dup2(fd, 1) == -1 || Dup2(fd, 2) == -1)
            throw new IOException($"无法重定向 JVM 输出（errno {Marshal.GetLastPInvokeError()}）。");
    }

    private static void SetNativeEnvironment(string key, string value)
    {
        if (SetEnv(key, value, 1) != 0)
            throw new IOException($"无法设置 JVM 环境变量 {key}（errno {Marshal.GetLastPInvokeError()}）。");
    }

    [DllImport("libc.so", EntryPoint = "setenv", SetLastError = true)]
    private static extern int SetEnv([MarshalAs(UnmanagedType.LPUTF8Str)] string key,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int overwrite);

    [DllImport("libc.so", EntryPoint = "dup2", SetLastError = true)]
    private static extern int Dup2(int oldFd, int newFd);

    [DllImport("libc.so", EntryPoint = "fflush")]
    private static extern int FlushNative(nint stream);
}
