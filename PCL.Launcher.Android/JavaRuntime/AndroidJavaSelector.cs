using PCL.Core.Minecraft.Java;
using PCL.Core.Utils;

namespace PCL.Android;

/// <summary>
/// Supplies the runtime that <see cref="GameLaunch"/> should use for a launch. The desktop
/// scanner never sees Android's app-private JDK directory, and the argument stage needs a
/// Java version before the harness downloads the archive. Returning the catalog entry now
/// lets the normal argument builder run; AndroidJvmSession installs that exact package later.
/// </summary>
internal static class AndroidJavaSelector
{
    public static JavaEntry? Select(Version minVersion, Version maxVersion, IReadOnlySet<int>? compatibleMajors)
    {
        var context = global::Android.App.Application.Context;
        var root = AndroidJavaPaths.Runtimes(context);
        var candidates = JavaRuntimePackage.Catalog
            .Where(package => IsCompatible(package, minVersion, maxVersion, compatibleMajors))
            .OrderBy(package => package.Major)
            .ToList();
        if (candidates.Count == 0) return null;

        // Match PCL's JavaManager.SelectSuitableJavaAsync ordering: the lowest compatible
        // major version wins, not the newest one. That is why 1.12.2 must get Java 8 and
        // 1.21.1 gets Java 21 when available.
        foreach (var package in candidates)
        {
            if (JavaRuntimeInstaller.FindInstalled(root, package) is { } installed)
                return CreateEntry(package, installed.JavaHome);
        }

        // Nothing installed yet: download the lowest compatible runtime, which is the
        // same runtimes.FirstOrDefault() rule used by the desktop launcher.
        return CreateEntry(candidates[0], IntendedHome(root, candidates[0]));
    }

    private static bool IsCompatible(JavaRuntimePackage package, Version minVersion, Version maxVersion,
        IReadOnlySet<int>? compatibleMajors)
    {
        if (compatibleMajors is { Count: > 0 } && !compatibleMajors.Contains(package.Major))
            return false;
        var version = VersionOf(package.Major, package.Version);
        return version is null || (version >= minVersion && version <= maxVersion);
    }

    internal static JavaEntry CreateEntry(JavaRuntimePackage package, string home)
    {
        var version = VersionOf(package.Major, package.Version)
            ?? new Version(package.Major, 0, 0, 0);
        return new JavaEntry
        {
            Installation = new JavaInstallation(
                Path.Combine(home, "bin"), version, JavaBrandType.OpenJDK, MachineType.ARM64, true, false),
            IsEnabled = true,
            Source = JavaSource.AutoInstalled
        };
    }

    private static string IntendedHome(string root, JavaRuntimePackage package) =>
        Path.Combine(root, package.Version, package.Major == 8 ? "jre" : string.Empty);

    private static Version? VersionOf(int major, string? text)
    {
        if (major == 8)
        {
            var update = text?.Split('_') is { Length: 2 } parts
                         && int.TryParse(parts[1], out var parsed)
                ? parsed
                : 0;
            return new Version(1, 8, 0, update);
        }

        return Version.TryParse(text, out var version) ? version : null;
    }
}
