using Android.App;
using PCL;

namespace PCL.Android;

/// <summary>
/// Replaces the desktop "extract natives / Process.Start / wait" tail with the Android game
/// Activity. Everything before it — instance files, login, arguments, Java selection — stays
/// in PCL.Launcher.Core.
/// </summary>
internal static class AndroidLaunchTail
{
    public static List<Loading.LoaderBase> Create() =>
    [
        new Loading.LoaderTask<int, int>("启动 Android 游戏", Run)
        {
            ProgressWeight = 1d,
            Identifier = "LaunchStageAndroidGame",
            DisplayNameFactory = () => "启动 Android 游戏"
        }
    ];

    private static void Run(Loading.LoaderTask<int, int> task)
    {
        var plan = GameLaunch.CurrentLaunchPlan
            ?? throw new InvalidOperationException("启动计划尚未生成。");
        var selected = GameLaunch.mcLaunchJavaSelected
            ?? throw new InvalidOperationException("尚未选择 Java。");
        var package = JavaRuntimePackage.Catalog.FirstOrDefault(
            candidate => candidate.Major == selected.Installation.MajorVersion)
            ?? throw new InvalidOperationException(
                $"没有 Java {selected.Installation.MajorVersion} 的 Android 发行包。");
        var owner = MainActivity.Current
            ?? throw new InvalidOperationException("没有可用的启动器 Activity。");

        var launch = LauncherCommon.RunInUiWait(() => AndroidGameHost.LaunchAsync(owner, package, plan));
        if (launch is null)
            throw new InvalidOperationException("无法启动 Android 游戏 Activity。");

        var error = launch.GetAwaiter().GetResult();
        if (error is not null)
            throw new InvalidOperationException(error.Message, error);
    }
}
