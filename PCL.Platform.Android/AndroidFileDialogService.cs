using System;
using System.Threading;
using System.Threading.Tasks;
using PCL.Core.Platform;

namespace PCL.Platform.Android;

/// <summary>
///     由 App 注入的 SAF 文件选择实现。
///     PCL.Platform.Android 是类库，拿不到 Activity 的 onActivityResult，
///     所以真正的实现由 PCL.Launcher.Android 在 Activity 创建时挂进来。
/// </summary>
public static class AndroidFilePickerBridge
{
    public static Func<bool, Task<string[]>>? PickFiles;
    public static Func<string, Task<string>>? SaveFile;
    public static Func<Task<string>>? PickFolder;
    public static Func<bool>? IsMainThread;
}

/// <summary>Android 文件对话框：走系统 SAF 选择器，选择结果由 App 侧转换成临时文件路径。</summary>
public sealed class AndroidFileDialogService : IFileDialogService
{
    public bool IsAvailable => AndroidFilePickerBridge.PickFiles is not null;

    public async Task<string> SelectSaveFileAsync(
        string? title,
        string fileName,
        string? fileFilter = null,
        string? initialDirectory = null,
        CancellationToken cancellationToken = default)
    {
        if (AndroidFilePickerBridge.SaveFile is null) return "";
        return await AndroidFilePickerBridge.SaveFile(
            string.IsNullOrWhiteSpace(fileName) ? "save.bin" : fileName).ConfigureAwait(false);
    }

    public async Task<string> SelectFileAsync(
        string? fileFilter = null,
        string? title = null,
        string? initialDirectory = null,
        CancellationToken cancellationToken = default)
    {
        if (AndroidFilePickerBridge.PickFiles is null) return "";
        var files = await AndroidFilePickerBridge.PickFiles(false).ConfigureAwait(false);
        return files.Length == 0 ? "" : files[0];
    }

    public async Task<string[]> SelectFilesAsync(
        string? fileFilter = null,
        string? title = null,
        string? initialDirectory = null,
        bool allowMultiSelect = true,
        CancellationToken cancellationToken = default)
    {
        if (AndroidFilePickerBridge.PickFiles is null) return [];
        return await AndroidFilePickerBridge.PickFiles(allowMultiSelect).ConfigureAwait(false);
    }

    public async Task<string> SelectFolderAsync(
        string? title = null,
        string? initialDirectory = null,
        CancellationToken cancellationToken = default)
    {
        if (AndroidFilePickerBridge.PickFolder is null) return "";
        return await AndroidFilePickerBridge.PickFolder().ConfigureAwait(false);
    }
}
