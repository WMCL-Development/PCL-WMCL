using PCL.Network.Loaders;

namespace PCL.Network;

public sealed class NetManager
{
    private static readonly Lazy<NetManager> _instance = new(() => new NetManager());
    public static NetManager Instance => _instance.Value;

    public Dictionary<string, DownloadFile> Files { get; } = new();
    public object LockFiles { get; } = new();
    public SafeList<LoaderDownload> Tasks { get; } = new();
    public object LockRemain { get; } = new();

    public int FileRemain
    {
        get
        {
            lock (LockFiles)
            {
                return Files.Values.Count(file => file.State != NetState.Finished);
            }
        }
    }

    public object LockDone { get; } = new();

    public long DownloadDone
    {
        get
        {
            lock (LockDone)
            {
                return field;
            }
        }
        set
        {
            lock (LockDone)
            {
                field = value;
            }
        }
    }

    public long Speed => DownloadResourceManager.DownloadSpeed;

    /// <summary>供非 FileDownloader 的自定义下载流（如 Android JDK 安装器）向共享速度统计器上报已下载字节数。</summary>
    public static void RecordDownloadedBytes(long bytes) =>
        DownloadResourceManager.RecordDownloadedBytes(bytes);

    public int ConnectionCount => DownloadResourceManager.ActiveConnectionCount;

    [Obsolete("请使用 ConnectionCount。")] public int ThreadCount => ConnectionCount;

    public void Start(LoaderDownload task)
    {
        lock (LockFiles)
        {
            Tasks.Remove(task);
            Tasks.Add(task);
            foreach (var file in task.files)
                Files[file.LocalPath] = file;
        }
    }

    public void Finish(LoaderDownload task)
    {
        lock (LockFiles)
        {
            Tasks.Remove(task);
            foreach (var file in task.files)
                Files.Remove(file.LocalPath);
        }
    }
}