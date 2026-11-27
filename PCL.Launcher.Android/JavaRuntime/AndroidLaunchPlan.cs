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
        var filteredClassPath = AndroidLwjglAssets.Filter(classPath, runtime).ToList();
        var gameArgs = desktop.GameArguments.ToList();
        var userTypePosition = gameArgs.IndexOf("--userType");
        var offlineProfile = userTypePosition >= 0 && userTypePosition + 1 < gameArgs.Count &&
                             gameArgs[userTypePosition + 1] == "legacy";
        var clientJarIndex = filteredClassPath.FindIndex(path =>
            Path.GetFileName(path).Equals("1.16.5.jar", StringComparison.OrdinalIgnoreCase));
        PCL.Core.Logging.LogWrapper.Info("AndroidLaunch",
            $"patch-check offline={offlineProfile} idx={clientJarIndex} first={Path.GetFileName(filteredClassPath.FirstOrDefault() ?? "")}");
        if (offlineProfile && clientJarIndex >= 0)
        {
            try
            {
                var original = filteredClassPath[clientJarIndex];
                var cacheDir = Path.Combine(context.FilesDir!.AbsolutePath, "patched");
                Directory.CreateDirectory(cacheDir);
                var patched = Path.Combine(cacheDir, "1.16.5-multiplayer-unsigned2.jar");
                if (!File.Exists(patched) ||
                    File.GetLastWriteTimeUtc(patched) < File.GetLastWriteTimeUtc(original))
                    Patch1165Jar(context, original, patched);
                filteredClassPath[clientJarIndex] = patched;
                PCL.Core.Logging.LogWrapper.Info("AndroidLaunch", "已注入 1.16.5 离线联机补丁");
            }
            catch (Exception ex)
            {
                PCL.Core.Logging.LogWrapper.Warn("AndroidLaunch", "1.16.5 离线联机补丁失败：" + ex.Message);
            }
        }
        var mainClassOverride = desktop.MainClass;
        var jar263 = filteredClassPath.FindIndex(path =>
            Path.GetFileName(path).Equals("26.3.jar", StringComparison.OrdinalIgnoreCase));
        if (jar263 >= 0)
        {
            try
            {
                var original = filteredClassPath[jar263];
                var cacheDir = Path.Combine(context.FilesDir!.AbsolutePath, "patched");
                Directory.CreateDirectory(cacheDir);
                var patched = Path.Combine(cacheDir, "26.3-sdlmain.jar");
                if (!File.Exists(patched) ||
                    File.GetLastWriteTimeUtc(patched) < File.GetLastWriteTimeUtc(original))
                    Patch263Jar(context, original, patched);
                filteredClassPath[jar263] = patched;
                var sdlDir = Path.Combine(context.FilesDir!.AbsolutePath, "sdl");
                Directory.CreateDirectory(sdlDir);
                var sdlClasses = Path.Combine(sdlDir, "sdl-classes2.jar");
                // Always refresh: keeping an old sdl-classes2.jar silently defeats
                // PclMain/PclSdlBridge updates.
                using (var input = context.Assets!.Open("sdl-classes.jar.bin"))
                using (var output = File.Create(sdlClasses))
                    input.CopyTo(output);
                filteredClassPath.Insert(jar263, sdlClasses);
                mainClassOverride = "pcl.sdl.PclMain";
                PCL.Core.Logging.LogWrapper.Info("AndroidLaunch", "已注入 26.3 SDL main 补丁");
            }
            catch (Exception ex)
            {
                PCL.Core.Logging.LogWrapper.Warn("AndroidLaunch", "26.3 SDL main 补丁失败：" + ex.Message);
            }
        }
        else
        {
            try
            {
                var sdlDir = Path.Combine(context.FilesDir!.AbsolutePath, "sdl");
                Directory.CreateDirectory(sdlDir);
                var sdlClasses = Path.Combine(sdlDir, "sdl-classes2.jar");
                using (var input = context.Assets!.Open("sdl-classes.jar.bin"))
                using (var output = File.Create(sdlClasses))
                    input.CopyTo(output);
                filteredClassPath.Insert(0, sdlClasses);
                options.Add("-Dpcl.realMain=" + desktop.MainClass);
                mainClassOverride = "pcl.sdl.PclProbeMain";
                PCL.Core.Logging.LogWrapper.Info("AndroidLaunch", "已注入通用 GUI scale 探针");
            }
            catch (Exception ex)
            {
                PCL.Core.Logging.LogWrapper.Warn("AndroidLaunch", "GUI scale 探针注入失败：" + ex.Message);
            }
        }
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
        // Java 8 + Android 13 tagged pointers: disabling compressed oops keeps
        // heap-derived pointer bits out of native free() in the LWJGLX path.
        options.Add("-XX:-UseCompressedOops");
        var tempDirectory = Path.Combine(context.FilesDir!.AbsolutePath, "tmp");
        Directory.CreateDirectory(tempDirectory);
        options.Add($"-Djna.tmpdir={tempDirectory}");
        options.Add($"-Djava.io.tmpdir={tempDirectory}");
        options.Add($"-Dio.netty.native.workdir={Path.Combine(tempDirectory, "netty")}");
        // Minecraft 26.x creates a "lwjgl" directory under java.library.path. The APK
        // native library directory is read-only, so point it at our writable runtime.
        var libraryPath = runtime.NativeDirectory ?? appNative;
        var searchPath = string.IsNullOrEmpty(appNative)
            ? libraryPath
            : libraryPath + Path.PathSeparator + appNative;
        options.Add($"-Djava.library.path={searchPath}");
        options.Add($"-Dorg.lwjgl.librarypath={searchPath}");
        // JNA otherwise extracts jnidispatch into a writable temp file, which
        // Android 14 rejects. Load the APK-packaged copy instead.
        options.Add($"-Djna.boot.library.path={appNative}");
        options.Add($"-Djna.library.path={appNative}");
        options.Add($"-Dorg.lwjgl.system.SharedLibraryExtractPath={libraryPath}");
        // Android has no libGLX.so.0; name the translator so GL.create() never probes it.
        // LWJGL must resolve GL entry points through SFPEW, not directly from
        // MobileGlues; otherwise 1.7.10-1.16.5 fixed-function calls bypass the
        // compatibility layer and render white screens.
        options.Add($"-Dorg.lwjgl.opengl.libname={Path.Combine(appNative, "libSimpleFPEWrapper.so")}");
        options.Add($"-Dorg.lwjgl.glfw.libname={Path.Combine(appNative, "libwmcl_glfw.so")}");
        var openal = runtime.NativeDirectory is { } nativeLibraries
            ? Path.Combine(nativeLibraries, "libopenal.so")
            : Path.Combine(appNative, "libopenal.so");
        options.Add($"-Dorg.lwjgl.openal.libname={openal}");
        // Android 13+ tagged pointers abort inside bionic free() when LWJGL's
        // malloc_usable_size-based allocator gets a tagged pointer.
        options.Add("-Dorg.lwjgl.system.allocator=system");
        var args = desktop.GameArguments;
        var userTypeIndex = args.ToList().IndexOf("--userType");
        var argsList = args.ToList();
        var userType = userTypeIndex >= 0 && userTypeIndex + 1 < argsList.Count ? argsList[userTypeIndex + 1] : "(none)";
        PCL.Core.Logging.LogWrapper.Info("AndroidLaunch",
            $"userType={userType} disableMultiplayer={args.Contains("--disableMultiplayer")} demo={args.Contains("--demo")} cp={string.Join("|", filteredClassPath.Select(Path.GetFileName))}");

        return new JavaLaunchPlan(
            options,
            mainClassOverride,
            desktop.GameArguments,
            desktop.WorkingDirectory,
            appNative,
            filteredClassPath);
    }

    private static void Patch263Jar(Context context, string sourcePath, string destinationPath)
    {
        using var input = context.Assets!.Open("mp263.bin");
        using var memory = new MemoryStream(); input.CopyTo(memory);
        var replacement = memory.ToArray();
        var temp = destinationPath + ".tmp";
        using (var source = System.IO.Compression.ZipFile.OpenRead(sourcePath))
        using (var destination = System.IO.Compression.ZipFile.Open(temp, System.IO.Compression.ZipArchiveMode.Create))
        {
            foreach (var entry in source.Entries)
            {
                var name = entry.FullName;
                if (name.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) &&
                    (name.EndsWith(".SF", StringComparison.OrdinalIgnoreCase) ||
                     name.EndsWith(".RSA", StringComparison.OrdinalIgnoreCase) ||
                     name.EndsWith(".DSA", StringComparison.OrdinalIgnoreCase) ||
                     name.Equals("META-INF/MANIFEST.MF", StringComparison.OrdinalIgnoreCase)))
                    continue;
                var target = destination.CreateEntry(name);
                using var output = target.Open();
                if (name == "com/mojang/blaze3d/systems/RenderSystem.class")
                    output.Write(replacement, 0, replacement.Length);
                else { using var entryInput = entry.Open(); entryInput.CopyTo(output); }
            }
        }
        File.Move(temp, destinationPath, true);
    }

    private static void Patch1165Jar(Context context, string sourcePath, string destinationPath)
    {
        using var classStream = context.Assets!.Open("mp1165.bin");
        using var classBytes = new MemoryStream();
        classStream.CopyTo(classBytes);
        var replacement = classBytes.ToArray();
        var temp = destinationPath + ".tmp";
        using (var source = System.IO.Compression.ZipFile.OpenRead(sourcePath))
        using (var destination = System.IO.Compression.ZipFile.Open(
                   temp, System.IO.Compression.ZipArchiveMode.Create))
        {
            foreach (var entry in source.Entries)
            {
                var name = entry.FullName;
                if (name.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) &&
                    (name.EndsWith(".SF", StringComparison.OrdinalIgnoreCase) ||
                     name.EndsWith(".RSA", StringComparison.OrdinalIgnoreCase) ||
                     name.EndsWith(".DSA", StringComparison.OrdinalIgnoreCase) ||
                     name.Equals("META-INF/MANIFEST.MF", StringComparison.OrdinalIgnoreCase)))
                    continue;
                var target = destination.CreateEntry(entry.FullName);
                using var output = target.Open();
                if (entry.FullName == "djz.class")
                {
                    output.Write(replacement, 0, replacement.Length);
                }
                else
                {
                    using var input = entry.Open();
                    input.CopyTo(output);
                }
            }
        }
        File.Move(temp, destinationPath, true);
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
