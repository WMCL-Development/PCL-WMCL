using System.Collections.Generic;

namespace PCL.Core.Platform;

/// <summary>平台能力值集合。仅数据，不包含平台行为。</summary>
public sealed record PlatformCapabilities : IPlatformCapabilities
{
    public static PlatformCapabilities Windows { get; } = new()
    {
        SupportsBundledLauncher = true,
        SupportsShortcutIcon = false,
        NativeLibraryExtensions = [".dll"],
        SupportsWindowsStoreDependencies = true,
        SuppressAltMenu = true,
        SupportsDisplayProtocolSelection = false,
        SupportsTitleBarStyleSelection = false,
        SupportsProcessPriority = true,
        SupportsGameWindowTitle = true,
        SupportsGameWindowSize = true,
        SupportsLauncherVisibility = true,
        SupportsRendererSelection = true,
        SupportsGpuPreferenceSelection = true
    };

    public static PlatformCapabilities Linux { get; } = new()
    {
        SupportsBundledLauncher = false,
        SupportsShortcutIcon = true,
        NativeLibraryExtensions = [".dll", ".so", ".dylib"],
        SupportsWindowsStoreDependencies = false,
        SuppressAltMenu = false,
        SupportsDisplayProtocolSelection = true,
        SupportsTitleBarStyleSelection = false,
        SupportsProcessPriority = false,
        SupportsGameWindowTitle = true,
        SupportsGameWindowSize = true,
        SupportsLauncherVisibility = true,
        SupportsRendererSelection = true,
        SupportsGpuPreferenceSelection = false
    };

    public static PlatformCapabilities Android { get; } = new()
    {
        SupportsBundledLauncher = false,
        SupportsShortcutIcon = false,
        NativeLibraryExtensions = [".so"],
        SupportsWindowsStoreDependencies = false,
        SuppressAltMenu = false,
        SupportsDisplayProtocolSelection = false,
        SupportsTitleBarStyleSelection = false,
        SupportsProcessPriority = false,
        SupportsGameWindowTitle = false,
        SupportsGameWindowSize = false,
        SupportsLauncherVisibility = false,
        SupportsRendererSelection = false,
        SupportsGpuPreferenceSelection = false
    };

    public static PlatformCapabilities MacOs { get; } = new()
    {
        SupportsBundledLauncher = false,
        SupportsShortcutIcon = false,
        NativeLibraryExtensions = [".dll", ".so", ".dylib"],
        SupportsWindowsStoreDependencies = false,
        SuppressAltMenu = false,
        SupportsDisplayProtocolSelection = false,
        SupportsTitleBarStyleSelection = true,
        SupportsProcessPriority = false,
        SupportsGameWindowTitle = false,
        SupportsGameWindowSize = true,
        SupportsLauncherVisibility = true,
        SupportsRendererSelection = false,
        SupportsGpuPreferenceSelection = false
    };

    public required bool SupportsBundledLauncher { get; init; }
    public required bool SupportsShortcutIcon { get; init; }
    public required IReadOnlyList<string> NativeLibraryExtensions { get; init; }
    public required bool SupportsWindowsStoreDependencies { get; init; }
    public required bool SuppressAltMenu { get; init; }
    public required bool SupportsDisplayProtocolSelection { get; init; }
    public required bool SupportsTitleBarStyleSelection { get; init; }
    public required bool SupportsProcessPriority { get; init; }
    public required bool SupportsGameWindowTitle { get; init; }
    public required bool SupportsGameWindowSize { get; init; }
    public required bool SupportsLauncherVisibility { get; init; }
    public required bool SupportsRendererSelection { get; init; }
    public required bool SupportsGpuPreferenceSelection { get; init; }
}