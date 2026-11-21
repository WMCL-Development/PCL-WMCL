using Android.Content;

namespace PCL.Android;

/// <summary>
/// Ships our own LWJGL 3.3.3 Java bindings (built from WMCL-Development/lwjgl3)
/// with the launcher. Game versions that bundle another LWJGL version are
/// filtered and use this ABI-matched Java/native pair instead.
/// </summary>
internal static class AndroidLwjglAssets
{
    private const string AssetRoot = "lwjgl/3.3.3";
    private const string InstalledMarker = ".installed-1";

    private static readonly string[] JarNames =
    [
        "lwjgl.jar",
        "lwjgl-glfw.jar",
        "lwjgl-opengl.jar",
        "lwjgl-openal.jar",
        "lwjgl-stb.jar",
        "lwjgl-tinyfd.jar",
        "lwjgl-nanovg.jar",
        "lwjgl-vma.jar",
        "lwjgl-freetype.jar",
        "lwjgl-shaderc.jar",
        "lwjgl-spvc.jar",
        "lwjgl-lwjglx.jar"
    ];

    public static IReadOnlyList<string> EnsureInstalled(Context context)
    {
        var root = Path.Combine(context.FilesDir!.AbsolutePath, "lwjgl", "3.3.3");
        var marker = Path.Combine(root, InstalledMarker);
        if (File.Exists(marker))
            return JarNames.Select(name => Path.Combine(root, name)).ToArray();

        Directory.CreateDirectory(root);
        var assets = context.Assets ?? throw new InvalidOperationException("Android AssetManager unavailable.");
        var listed = assets.List(AssetRoot);
        if (listed is null || listed.Length == 0)
            throw new InvalidOperationException("APK is missing the bundled LWJGL 3.3.3 jars.");

        foreach (var assetName in listed)
        {
            if (!assetName.EndsWith(".jar.bin", StringComparison.OrdinalIgnoreCase)) continue;
            var destination = Path.Combine(root, assetName[..^4]);
            using var input = assets.Open($"{AssetRoot}/{assetName}");
            using var output = File.Create(destination);
            input.CopyTo(output);
        }
        File.WriteAllText(marker, "ok");
        return JarNames.Select(name => Path.Combine(root, name)).ToArray();
    }

    public static IReadOnlyList<string> Filter(IReadOnlyList<string> classPath, IReadOnlyList<string> lwjglJars)
    {
        var needsReplacement = classPath.Any(IsGameLwjglJar) &&
                               classPath.Where(IsGameLwjglJar)
                                   .Any(path => !Path.GetFileName(path).Contains("3.3.3", StringComparison.Ordinal));
        if (!needsReplacement)
            return classPath;

        var usesLwjgl2 = classPath.Any(path =>
        {
            var name = Path.GetFileName(path);
            return name.StartsWith("lwjgl-2.", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("lwjgl_util-2.", StringComparison.OrdinalIgnoreCase);
        });
        var lwjglx = lwjglJars.FirstOrDefault(path =>
            Path.GetFileName(path).Equals("lwjgl-lwjglx.jar", StringComparison.OrdinalIgnoreCase));
        var output = new List<string>(classPath.Count + lwjglJars.Count + 1);
        output.AddRange(lwjglJars.Where(path => !ReferenceEquals(path, lwjglx)));
        if (usesLwjgl2 && lwjglx is not null)
            output.Add(lwjglx);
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
        // Keep PCL's own lwjgl-unsafe-agent.jar; only replace Minecraft's LWJGL modules.
        if (name.Equals("lwjgl-unsafe-agent.jar", StringComparison.OrdinalIgnoreCase))
            return false;
        return name.Equals("lwjgl.jar", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("lwjgl-3.", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("lwjgl-2.", StringComparison.OrdinalIgnoreCase);
    }
}
