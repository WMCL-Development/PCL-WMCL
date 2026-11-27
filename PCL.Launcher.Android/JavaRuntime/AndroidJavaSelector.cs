using PCL.Core.App;
using PCL.Core.Minecraft.Java;
using PCL.Core.Minecraft.Java.UserPreference;
using PCL.Core.Utils;

namespace PCL.Android;

/// <summary>
/// Supplies the runtime that <see cref="GameLaunch"/> should use for a launch. The desktop
/// scanner never sees Android's app-private JDK directory, and the argument stage needs a
/// Java version before the harness downloads the archive. Returning the catalog entry now
/// lets the normal argument builder run; InProcessJvmHost installs that exact package at launch.
/// </summary>
internal static class AndroidJavaSelector
{
    public static JavaEntry? Select(Version minVersion, Version maxVersion, IReadOnlySet<int>? compatibleMajors)
    {
        // Respect PCL's global/instance Java preference before applying Android's
        // automatic version policy. The platform selector used to bypass all user
        // settings, which made the Java management page ineffective.
        if (TrySelectUserJava(minVersion, maxVersion, compatibleMajors) is { } userJava)
            return userJava;

        var context = global::Android.App.Application.Context;
        var root = AndroidJavaPaths.Runtimes(context);
        var candidates = JavaRuntimePackage.Catalog
            .Where(package => IsCompatible(package, minVersion, maxVersion, compatibleMajors))
            .OrderBy(package => package.Major)
            .ToList();
        if (candidates.Count == 0) return null;

        // Old LWJGL 3.2.2/3.3.x + Java 8 on Android 13 aborts in the VM's native free()
        // with "Pointer tag ... was truncated". Minecraft 1.13-1.16.5 can run on Java 17,
        // so use the modern runtime for those versions instead of the desktop-preferred 8.
        var androidPreferred = AndroidPreferredMajor();
        if (androidPreferred is { } preferred)
        {
            var preferredCandidates = candidates.Where(package => package.Major == preferred).ToList();
            if (preferredCandidates.Count > 0)
                candidates = preferredCandidates;
        }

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

    private static JavaEntry? TrySelectUserJava(Version minVersion, Version maxVersion,
        IReadOnlySet<int>? compatibleMajors)
    {
        var instance = InstanceList.McMcInstanceSelected;
        var preference = instance is null ? null : JavaRuntime.GetInstanceJavaPreference(instance);
        var useUser = instance is null
            ? !string.IsNullOrWhiteSpace(Config.Launch.SelectedJava)
            : preference switch
            {
                ExistingJava or UseRelativePath => true,
                UseGlobalPreference => !string.IsNullOrWhiteSpace(Config.Launch.SelectedJava),
                _ => false
            };
        if (!useUser) return null;
        return JavaRuntime.JavaSelect("$$", minVersion, maxVersion, instance, false, compatibleMajors);
    }

    private static int? AndroidPreferredMajor()
    {
        var instance = InstanceList.McMcInstanceSelected;
        if (instance?.Info is not { Valid: true } info) return null;
        // Info.vanilla normalizes 1.16.5 to 16.0.5.
        return info.vanilla.Major switch
        {
            >= 13 and <= 16 => 17,
            <= 12 => 8,
            _ => null
        };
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
