using Android.Content;

namespace PCL.Android;

/// <summary>
/// Installs one of our LWJGL runtimes from APK assets. Java jars always match
/// the native libraries selected by the same version string.
/// </summary>
internal static class AndroidLwjglAssets
{
    internal sealed record Runtime(
        string Version,
        IReadOnlyList<string> Jars,
        string? NativeDirectory);

    private const string InstalledMarker = ".installed-171";

    private static readonly (string Version, string[] Jars)[] Catalogs =
    [
        ("3.2.3",
        [
            "lwjgl.jar", "lwjgl-glfw.jar", "lwjgl-opengl.jar", "lwjgl-openal.jar",
            "lwjgl-stb.jar", "lwjgl-tinyfd.jar", "lwjgl-vma.jar", "lwjgl-opengles.jar",
            "lwjgl-egl.jar"
        ]),
        ("3.3.3",
        [
            "lwjgl.jar", "lwjgl-glfw.jar", "lwjgl-opengl.jar", "lwjgl-openal.jar",
            "lwjgl-stb.jar", "lwjgl-tinyfd.jar", "lwjgl-nanovg.jar", "lwjgl-vma.jar",
            "lwjgl-freetype.jar", "lwjgl-shaderc.jar", "lwjgl-spvc.jar",
            "lwjgl-lwjglx.jar"
        ]),
        ("3.4.3",
        [
            "lwjgl.jar", "lwjgl-glfw.jar", "lwjgl-opengl.jar", "lwjgl-openal.jar",
            "lwjgl-stb.jar", "lwjgl-tinyfd.jar", "lwjgl-vma.jar", "lwjgl-freetype.jar",
            "lwjgl-shaderc.jar", "lwjgl-spvc.jar", "lwjgl-vulkan.jar",
            "lwjgl-opengles.jar", "lwjgl-sdl.jar"
        ])
    ];

    public static string SelectVersion(IReadOnlyList<string> classPath)
    {
        var names = classPath.Select(Path.GetFileName).Where(name => name is not null).ToArray();
        if (names.Any(name => name!.Contains("lwjgl-3.4", StringComparison.OrdinalIgnoreCase)))
            return "3.4.3";
        if (names.Any(name => name!.Contains("lwjgl-3.2", StringComparison.OrdinalIgnoreCase) ||
                             name.Contains("lwjgl-3.1", StringComparison.OrdinalIgnoreCase)))
            return "3.2.3";
        return "3.3.3";
    }

    public static Runtime EnsureInstalled(Context context, string version)
    {
        var catalog = Catalogs.FirstOrDefault(entry => entry.Version == version);
        if (catalog.Version is null)
            throw new InvalidOperationException($"没有内置 LWJGL {version} 运行时。");

        var files = context.FilesDir!.AbsolutePath;
        var jarRoot = Path.Combine(files, "lwjgl", version);
        var nativeRoot = Path.Combine(files, "lwjgl-native", version);
        var jarMarker = Path.Combine(jarRoot, InstalledMarker);
        var nativeMarker = Path.Combine(nativeRoot, InstalledMarker);
        var assets = context.Assets ?? throw new InvalidOperationException("Android AssetManager unavailable.");

        if (!File.Exists(jarMarker))
        {
            Directory.CreateDirectory(jarRoot);
            CopyAssets(assets, $"lwjgl/{version}", jarRoot);
            File.WriteAllText(jarMarker, "ok");
        }

        string? nativeDirectory = null;
        var nativeAssets = assets.List($"native/{version}") ?? [];
        if (nativeAssets.Length > 0)
        {
            if (!File.Exists(nativeMarker))
            {
                Directory.CreateDirectory(nativeRoot);
                CopyAssets(assets, $"native/{version}", nativeRoot);
                File.WriteAllText(nativeMarker, "ok");
            }
            nativeDirectory = nativeRoot;
        }

        return new Runtime(
            version,
            catalog.Jars.Select(name => Path.Combine(jarRoot, name)).ToArray(),
            nativeDirectory);
    }

    private static void CopyAssets(global::Android.Content.Res.AssetManager assets, string assetRoot, string destination)
    {
        var names = assets.List(assetRoot) ?? [];
        foreach (var assetName in names)
        {
            string outputName;
            if (assetName.EndsWith(".jar.bin", StringComparison.OrdinalIgnoreCase))
                outputName = assetName[..^4];
            else if (assetName.EndsWith(".so.bin", StringComparison.OrdinalIgnoreCase))
                outputName = assetName[..^4];
            else if (assetName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                outputName = assetName;
            else
                continue;

            var target = Path.Combine(destination, outputName);
            // SDL3 is chmod'ed read-only so Android 14 will load it. Clear that
            // before upgrading, otherwise File.Create fails with access denied.
            if (File.Exists(target))
            {
                try
                {
                    File.SetAttributes(target, FileAttributes.Normal);
                    File.Delete(target);
                }
                catch
                {
                }
            }
            using var input = assets.Open($"{assetRoot}/{assetName}");
            using var output = File.Create(target);
            input.CopyTo(output);
        }
    }

    public static IReadOnlyList<string> Filter(IReadOnlyList<string> classPath, Runtime runtime)
    {
        var needsReplacement = classPath.Any(IsGameLwjglJar) &&
                               classPath.Where(IsGameLwjglJar)
                                   .Any(path => !Path.GetFileName(path)
                                       .Contains(runtime.Version, StringComparison.Ordinal));
        if (!needsReplacement)
            return classPath;

        var usesLwjgl2 = classPath.Any(path =>
        {
            var name = Path.GetFileName(path);
            return name.StartsWith("lwjgl-2.", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("lwjgl_util-2.", StringComparison.OrdinalIgnoreCase);
        });
        var lwjglx = runtime.Jars.FirstOrDefault(path =>
            Path.GetFileName(path).Equals("lwjgl-lwjglx.jar", StringComparison.OrdinalIgnoreCase));
        var output = new List<string>(classPath.Count + runtime.Jars.Count + 1);
        // lwjglx replaces classes that also exist in LWJGL3 (AL, GL20, ...).
        // It must come before the LWJGL3 module jars on the classpath.
        if (usesLwjgl2 && lwjglx is not null)
            output.Add(lwjglx);
        output.AddRange(runtime.Jars.Where(path => !ReferenceEquals(path, lwjglx)));
        foreach (var entry in classPath)
        {
            var name = Path.GetFileName(entry);
            if (IsGameLwjglJar(entry) ||
                name.StartsWith("lwjgl_util", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("jinput", StringComparison.OrdinalIgnoreCase))
                continue;
            output.Add(entry);
        }
        return output;
    }

    private static bool IsGameLwjglJar(string path)
    {
        var name = Path.GetFileName(path);
        if (name.Equals("lwjgl-unsafe-agent.jar", StringComparison.OrdinalIgnoreCase))
            return false;
        // Minecraft ships per-module jars such as lwjgl-opengl-3.2.2.jar and
        // lwjgl-glfw-3.2.2.jar. They must all leave the classpath when we inject a
        // runtime, otherwise old classes shadow the injected LWJGL version.
        return name.Equals("lwjgl.jar", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("lwjgl-", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("lwjgl_", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("jinput", StringComparison.OrdinalIgnoreCase);
    }
}
