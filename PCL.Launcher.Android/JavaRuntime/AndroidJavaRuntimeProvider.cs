using PCL;
using PCL.Core.Minecraft.Java;

namespace PCL.Android;

/// <summary>
/// Downloads the Android runtime from the project's own JDK releases. The catalog pins every
/// archive by SHA-256 and the installer verifies before unpacking, so a broken transfer or a
/// mirror cannot silently produce a half-valid runtime.
/// </summary>
internal sealed class AndroidJavaRuntimeProvider : IJavaRuntimeProvider
{
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromMinutes(5) };

    public bool IsAvailable => true;

    public IReadOnlyList<string> Options { get; } =
        JavaRuntimePackage.Catalog.Select(package => package.ToString()).ToList();

    public async Task<string> InstallAsync(
        int optionIndex,
        Action<string, double> progress,
        CancellationToken token)
    {
        var package = JavaRuntimePackage.Catalog[optionIndex];
        JavaRuntimeInstaller.OnBytesDownloaded = PCL.Network.NetManager.RecordDownloadedBytes;
        progress("正在下载 " + package, 0);
        var root = AndroidJavaPaths.Runtimes(global::Android.App.Application.Context);
        var installer = new JavaRuntimeInstaller(root, _client);
        var installed = await installer.EnsureInstalledAsync(
            package,
            new InlineProgress<JavaInstallProgress>(value => progress(
                StageLabel(value.Stage, package),
                MapProgress(package, value))),
            token,
            package.ArchiveUris);
        return installed.JavaHome;
    }

    private static string StageLabel(JavaInstallStage stage, JavaRuntimePackage package) => stage switch
    {
        JavaInstallStage.Downloading => "正在下载 " + package,
        JavaInstallStage.Verifying => "正在校验 " + package,
        JavaInstallStage.Extracting => "正在解压 " + package,
        _ => package.ToString()
    };

    /// <summary>
    /// Makes runtimes that are already on disk show up after an app update, without asking
    /// the player to download them again. Called after the Java manager is ready.
    /// </summary>
    public static void RegisterInstalledRuntimes()
    {
        var root = AndroidJavaPaths.Runtimes(global::Android.App.Application.Context);
        foreach (var package in JavaRuntimePackage.Catalog)
        {
            if (JavaRuntimeInstaller.FindInstalled(root, package) is not { } installed)
                continue;
            JavaRuntime.Javas.AddOrUpdate(AndroidJavaSelector.CreateEntry(package, installed.JavaHome));
        }
    }

    public JavaEntry? CreateEntry(string javaExePath)
    {
        var root = AndroidJavaPaths.Runtimes(global::Android.App.Application.Context);
        var target = Path.GetFullPath(javaExePath);
        foreach (var package in JavaRuntimePackage.Catalog)
        {
            if (JavaRuntimeInstaller.FindInstalled(root, package) is not { } installed)
                continue;
            if (string.Equals(
                    Path.GetFullPath(JavaExecutableLayout.GetJavaExePath(installed.JavaHome)),
                    target,
                    StringComparison.OrdinalIgnoreCase))
                return AndroidJavaSelector.CreateEntry(package, installed.JavaHome);
        }

        return null;
    }

    public Task<string> ImportArchiveAsync(string archivePath, CancellationToken token) =>
        Task.Run(async () =>
        {
            var name = Path.GetFileName(archivePath);
            foreach (var suffix in new[] { ".tar.xz", ".tar.gz", ".zip" })
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    name = name[..^suffix.Length];
                    break;
                }

            var home = Path.Combine(AndroidJavaPaths.Runtimes(global::Android.App.Application.Context), "imported", name);
            await JavaRuntimeTar.ExtractAsync(archivePath, home, token);
            return home;
        }, token);

    private static double MapProgress(JavaRuntimePackage package, JavaInstallProgress value)
    {
        var download = package.ArchiveSize <= 0
            ? 0d
            : Math.Clamp((double)value.Bytes / package.ArchiveSize, 0d, 1d);

        // Verification/extraction report their own byte counts (or zero), so using the
        // download ratio directly made the task jump back to 0% after the archive arrived.
        return value.Stage switch
        {
            JavaInstallStage.Downloading => download * 0.75d,
            JavaInstallStage.Verifying => 0.78d,
            JavaInstallStage.Extracting => 0.80d + Math.Min(0.19d, download * 0.19d),
            _ => download
        };
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
