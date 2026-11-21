using Android.Content;
using PCL;

namespace PCL.Android;

/// <summary>Adds the device paths and LWJGL overrides Android needs to a desktop-shaped plan.</summary>
internal static class AndroidLaunchPlan
{
    public static JavaLaunchPlan ForDevice(JavaLaunchPlan desktop, Context context)
    {
        var nativeDirectory = context.ApplicationInfo?.NativeLibraryDir
            ?? throw new InvalidOperationException("Android native library directory is unavailable.");
        var options = desktop.JvmOptions
            .Where(option => !IsDeviceProperty(option))
            .ToList();
        options.Add("-Djava.awt.headless=true");
        options.Add($"-Djava.library.path={nativeDirectory}");
        options.Add($"-Dorg.lwjgl.librarypath={nativeDirectory}");
        // Android has no libGLX.so.0; name the translator so GL.create() never probes it.
        options.Add($"-Dorg.lwjgl.opengl.libname={Path.Combine(nativeDirectory, "libGL.so")}");
        options.Add($"-Dorg.lwjgl.glfw.libname={Path.Combine(nativeDirectory, "libwmcl_glfw.so")}");
        var lwjglJars = AndroidLwjglAssets.EnsureInstalled(context);
        var classPath = AndroidLwjglAssets.Filter(desktop.ClassPathEntries, lwjglJars);
        return new JavaLaunchPlan(
            options,
            desktop.MainClass,
            desktop.GameArguments,
            desktop.WorkingDirectory,
            nativeDirectory,
            classPath);
    }

    private static bool IsDeviceProperty(string option) =>
        option.StartsWith("-Djava.library.path=", StringComparison.Ordinal) ||
        option.StartsWith("-Dorg.lwjgl.librarypath=", StringComparison.Ordinal) ||
        option.StartsWith("-Dorg.lwjgl.opengl.libname=", StringComparison.Ordinal) ||
        option.StartsWith("-Dorg.lwjgl.glfw.libname=", StringComparison.Ordinal) ||
        option.StartsWith("-Djava.awt.headless=", StringComparison.Ordinal);
}
