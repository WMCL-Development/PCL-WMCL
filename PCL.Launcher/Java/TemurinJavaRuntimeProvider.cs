using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using PCL.Network;

namespace PCL;

/// <summary>
/// Desktop JDK source. Temurin is the Eclipse Adoptium build of OpenJDK and is the one
/// OpenJDK distribution with real mainland mirrors (TUNA/USTC); the official Adoptium API
/// provides an exact version, size and SHA-256 for every artifact.
/// </summary>
internal sealed class TemurinJavaRuntimeProvider : IJavaRuntimeProvider
{
    private static readonly int[] Majors = [8, 11, 17, 21, 25];
    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromMinutes(2)
    };

    public bool IsAvailable => true;

    public IReadOnlyList<string> Options { get; } = Majors
        .Select(major => $"Java {major} (Temurin)")
        .ToArray();

    public async Task<string> InstallAsync(int optionIndex, Action<string, double> progress,
        CancellationToken token)
    {
        if (optionIndex < 0 || optionIndex >= Majors.Length)
            throw new ArgumentOutOfRangeException(nameof(optionIndex));

        var major = Majors[optionIndex];
        var asset = await ResolveAssetAsync(major, token).ConfigureAwait(false);
        var runtimeRoot = GetRuntimeRoot();
        var target = Path.Combine(runtimeRoot, $"temurin-{major}");
        if (FindJavaHome(target) is { } existing)
            return existing;

        var staging = target + ".installing-" + Guid.NewGuid().ToString("N");
        var archivePath = Path.Combine(staging, asset.Name);
        var archiveStaging = Path.Combine(staging, "archive");
        Directory.CreateDirectory(archiveStaging);
        archivePath = Path.Combine(archiveStaging, asset.Name);

        try
        {
            var sources = BuildSources(major, asset);
            var download = new DownloadFile(
                sources,
                archivePath,
                new FileChecker(actualSize: asset.Size, hash: asset.Sha256),
                preferSlowFallback: true);
            progress("Downloading", 0);
            await DownloadWithProgressAsync(download, archivePath, asset.Size, progress, token)
                .ConfigureAwait(false);
            progress("Verifying", 0.8);
            if (download.Check?.Check(archivePath) is { } checkError)
                throw new InvalidDataException($"Temurin 安装包校验失败：{checkError}");

            progress("Extracting", 0.85);
            var extracted = Path.Combine(staging, "payload");
            Directory.CreateDirectory(extracted);
            ExtractArchive(archivePath, extracted);

            var home = FindJavaHome(extracted)
                ?? throw new InvalidDataException("Temurin 安装包中未找到 JDK 目录。");
            Directory.CreateDirectory(runtimeRoot);
            if (Directory.Exists(target))
                Directory.Delete(target, true);
            Directory.Move(home, target);
            progress("Done", 1);
            return target;
        }
        finally
        {
            TryDelete(staging);
        }
    }

    public async Task<string> ImportArchiveAsync(string archivePath, CancellationToken token)
    {
        if (!File.Exists(archivePath))
            throw new FileNotFoundException("找不到 JDK 安装包。", archivePath);

        var staging = Path.Combine(GetRuntimeRoot(), ".import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            ExtractArchive(archivePath, staging);
            var home = FindJavaHome(staging)
                ?? throw new InvalidDataException("安装包中未找到 JDK 目录。");
            var target = Path.Combine(GetRuntimeRoot(), "imported-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(GetRuntimeRoot());
            Directory.Move(home, target);
            return await Task.FromResult(target).ConfigureAwait(false);
        }
        finally
        {
            TryDelete(staging);
        }
    }

    private static async Task DownloadWithProgressAsync(DownloadFile file, string path, long totalSize,
        Action<string, double> progress, CancellationToken token)
    {
        var download = FileDownloader.DownloadAsync(
            file.Urls,
            path,
            cancellationToken: token,
            trackedFile: file);
        var timer = Stopwatch.StartNew();
        while (!download.IsCompleted)
        {
            await Task.Delay(250, token).ConfigureAwait(false);
            var value = totalSize <= 0 ? 0 : Math.Clamp((double)file.DownloadedBytes / totalSize, 0, 1);
            progress("Downloading", value);
            if (timer.Elapsed > TimeSpan.FromMinutes(30))
                throw new TimeoutException("Temurin 下载超时。");
        }

        await download.ConfigureAwait(false);
    }

    private static IReadOnlyList<string> BuildSources(int major, TemurinAsset asset)
    {
        // Try the university mirrors first. They are fast when the current build has
        // synced; otherwise GitHub direct is often unreachable from mainland China, so
        // put the public GitHub proxy ahead of it and keep the official URL last.
        var urls = new List<string>();
        var osDir = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "mac"
            : "linux";
        var archDir = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "aarch64",
            Architecture.X64 => "x64",
            Architecture.X86 => "x86",
            _ => "x64"
        };

        // TUNA mirrors the Adoptium layout. It may lag a few patch releases; a missing file
        // simply falls through to the next source.
        urls.Add($"https://mirrors.tuna.tsinghua.edu.cn/Adoptium/{major}/jdk/{archDir}/{osDir}/{asset.Name}");

        // USTC mirrors the GitHub release tree, including the tag segment.
        if (Uri.TryCreate(asset.Url, UriKind.Absolute, out var officialUri)
            && officialUri.Segments.Length >= 7)
        {
            var tag = Uri.UnescapeDataString(officialUri.Segments[^2].TrimEnd('/'));
            urls.Add($"https://mirrors.ustc.edu.cn/adoptium/releases/temurin{major}-binaries/{tag}/{asset.Name}");
        }

        // Public GitHub proxy; works even when the university mirror has not synced the build.
        if (asset.Url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            urls.Add("https://gh-proxy.com/" + asset.Url);

        urls.Add(asset.Url);
        return urls.Distinct().ToList();
    }

    private static async Task<TemurinAsset> ResolveAssetAsync(int major, CancellationToken token)
    {
        var os = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "mac"
            : "linux";
        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "aarch64",
            Architecture.X64 => "x64",
            Architecture.X86 => "x86",
            _ => "x64"
        };

        var url = "https://api.adoptium.net/v3/assets/latest/" + major
            + "/hotspot?os=" + os + "&arch=" + arch + "&image_type=jdk&vendor=eclipse";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseContentRead, token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var json = await JsonNode.ParseAsync(stream, cancellationToken: token).ConfigureAwait(false);
        var package = json?.AsArray().FirstOrDefault()?["binary"]?["package"]
            ?? throw new InvalidDataException("Adoptium API 没有返回可用的 JDK 安装包。");
        return new TemurinAsset(
            package["name"]?.ToString() ?? throw new InvalidDataException("Adoptium 安装包缺少文件名。"),
            package["link"]?.ToString() ?? throw new InvalidDataException("Adoptium 安装包缺少下载地址。"),
            package["checksum"]?.ToString() ?? throw new InvalidDataException("Adoptium 安装包缺少 SHA-256。"),
            package["size"]?.GetValue<long>() ?? 0);
    }

    private static void ExtractArchive(string archivePath, string destination)
    {
        if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ZipFile.ExtractToDirectory(archivePath, destination, overwriteFiles: true);
            return;
        }

        if (archivePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
            || archivePath.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
        {
            using var file = File.OpenRead(archivePath);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            TarFile.ExtractToDirectory(gzip, destination, overwriteFiles: true);
            return;
        }

        throw new NotSupportedException("只支持 .zip 或 .tar.gz 格式的 JDK 安装包。");
    }

    private static string? FindJavaHome(string directory)
    {
        if (!Directory.Exists(directory)) return null;
        var exe = OperatingSystem.IsWindows() ? "java.exe" : "java";
        if (File.Exists(Path.Combine(directory, "bin", exe)))
            return directory;
        return Directory.EnumerateDirectories(directory)
            .Select(FindJavaHome)
            .FirstOrDefault(home => home is not null);
    }

    private static string GetRuntimeRoot() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        ".minecraft", "runtime");

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
        catch
        {
            // Keep the extraction directory for a later cleanup attempt.
        }
    }

    private sealed record TemurinAsset(string Name, string Url, string Sha256, long Size);
}
