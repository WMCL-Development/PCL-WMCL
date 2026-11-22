using Android.Content;
using PCL;

namespace PCL.Android;

/// <summary>Adapts the desktop launch plan to Android's LWJGL/native layout.</summary>
internal static class AndroidLaunchPlan
{
    public static JavaLaunchPlan ForDevice(JavaLaunchPlan desktop, Context context)
    {
        var appNative = context.ApplicationInfo?.NativeLibraryDir
            ?? throw new InvalidOperationException("Android native library directory is unavailable.");
        var options = desktop.JvmOptions
            .Where(option => !IsDeviceProperty(option))
            // The bundled Android JDK is a stripped runtime without java.instrument.
            // Desktop-only agents (e.g. lwjgl-unsafe-agent) abort JVM startup here.
            .Where(option => !option.StartsWith("-javaagent:", StringComparison.Ordinal))
            .ToList();

        // The desktop plan normally carries its classpath in a -cp option rather than
        // in ClassPathEntries. Read it before rewriting anything.
        var classPath = desktop.ClassPathEntries.ToList();
        var classPathOption = -1;
        for (var index = 0; index + 1 < options.Count; index++)
        {
            if (options[index] is "-cp" or "-classpath")
            {
                classPathOption = index + 1;
                if (classPath.Count == 0)
                    classPath = options[index + 1].Split(Path.PathSeparator).ToList();
                break;
            }
            if (options[index].StartsWith("--class-path=", StringComparison.Ordinal))
            {
                if (classPath.Count == 0)
                    classPath = options[index]["--class-path=".Length..].Split(Path.PathSeparator).ToList();
                break;
            }
            if (options[index].StartsWith("-Djava.class.path=", StringComparison.Ordinal))
            {
                if (classPath.Count == 0)
                    classPath = options[index]["-Djava.class.path=".Length..].Split(Path.PathSeparator).ToList();
                break;
            }
        }

        var runtime = AndroidLwjglAssets.EnsureInstalled(
            context, AndroidLwjglAssets.SelectVersion(classPath));
        var filteredClassPath = AndroidLwjglAssets.Filter(classPath, runtime);
        if (classPathOption >= 0)
            options[classPathOption] = string.Join(Path.PathSeparator, filteredClassPath);
        else
        {
            for (var index = 0; index < options.Count; index++)
            {
                if (options[index].StartsWith("--class-path=", StringComparison.Ordinal))
                    options[index] = "--class-path=" + string.Join(Path.PathSeparator, filteredClassPath);
                else if (options[index].StartsWith("-Djava.class.path=", StringComparison.Ordinal))
                    options[index] = "-Djava.class.path=" + string.Join(Path.PathSeparator, filteredClassPath);
            }
        }

        options.Add("-Djava.awt.headless=true");
        var tempDirectory = Path.Combine(context.FilesDir!.AbsolutePath, "tmp");
        Directory.CreateDirectory(tempDirectory);
        options.Add($"-Djna.tmpdir={tempDirectory}");
        options.Add($"-Djava.io.tmpdir={tempDirectory}");
        options.Add($"-Dio.netty.native.workdir={Path.Combine(tempDirectory, "netty")}");
        // Minecraft 26.x creates a "lwjgl" directory under java.library.path. The APK
        // native library directory is read-only, so point it at our writable runtime.
        var libraryPath = runtime.NativeDirectory ?? appNative;
        options.Add($"-Djava.library.path={libraryPath}");
        options.Add($"-Dorg.lwjgl.librarypath={libraryPath}");
        options.Add($"-Dorg.lwjgl.system.SharedLibraryExtractPath={libraryPath}");
        // Android has no libGLX.so.0; name the translator so GL.create() never probes it.
        options.Add($"-Dorg.lwjgl.opengl.libname={Path.Combine(appNative, "libSimpleFPEWrapper.so")}");
        options.Add($"-Dorg.lwjgl.glfw.libname={Path.Combine(appNative, "libwmcl_glfw.so")}");
        var openal = runtime.NativeDirectory is { } nativeLibraries
            ? Path.Combine(nativeLibraries, "libopenal.so")
            : Path.Combine(appNative, "libopenal.so");
        options.Add($"-Dorg.lwjgl.openal.libname={openal}");
        // Android 13+ tagged pointers abort inside bionic free() when LWJGL's
        // malloc_usable_size-based allocator gets a tagged pointer.
        options.Add("-Dorg.lwjgl.system.allocator=system");
        options.Add("-Dorg.lwjgl.util.Debug=true");
        options.Add("-Dorg.lwjgl.util.DebugLoader=true");

        return new JavaLaunchPlan(
            options,
            desktop.MainClass,
            desktop.GameArguments,
            desktop.WorkingDirectory,
            appNative,
            filteredClassPath);
    }

    private static bool IsDeviceProperty(string option) =>
        option.StartsWith("-Djava.library.path=", StringComparison.Ordinal) ||
        option.StartsWith("-Dorg.lwjgl.librarypath=", StringComparison.Ordinal) ||
        option.StartsWith("-Dorg.lwjgl.opengl.libname=", StringComparison.Ordinal) ||
        option.StartsWith("-Dorg.lwjgl.glfw.libname=", StringComparison.Ordinal) ||
        option.StartsWith("-Dorg.lwjgl.openal.libname=", StringComparison.Ordinal) ||
        option.StartsWith("-Dorg.lwjgl.system.SharedLibraryExtractPath=", StringComparison.Ordinal) ||
        option.StartsWith("-Djna.tmpdir=", StringComparison.Ordinal) ||
        option.StartsWith("-Djava.io.tmpdir=", StringComparison.Ordinal) ||
        option.StartsWith("-Dio.netty.native.workdir=", StringComparison.Ordinal) ||
        option.StartsWith("-Djava.awt.headless=", StringComparison.Ordinal);
}
