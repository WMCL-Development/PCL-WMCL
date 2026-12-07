using Android.Content;
using Microsoft.Extensions.DependencyInjection;
using PCL;
using PCL.Core.Platform;
using PCL.Core.UI;
using PCL.Navigation;
using PCL.Platform;
using PCL.Platform.Android;

namespace PCL.Android;

/// <summary>Android 组合根：初始化应用运行时、构建 DI 容器并接入页面宿主工厂。</summary>
public static class AndroidComposition
{
    private static ServiceProvider? _services;

    /// <summary>当前服务容器。</summary>
    public static IServiceProvider Services =>
        _services ?? throw new InvalidOperationException("Android 组合根尚未初始化");

    public static void Initialize()
    {
        PlatformServiceRegistration.CustomRegistration = services => services.AddAndroidPlatformServices();
        AvaloniaUiServiceRegistration.CustomRegistration = services =>
        {
            services.AddAndroidUiServices();
            services.AddSingleton<IJavaRuntimeProvider, AndroidJavaRuntimeProvider>();
        };

        var applicationServices = new ApplicationServices
        {
            Platform = new PlatformModule
            {
                Kind = PlatformKind.Android,
                Capabilities = PlatformCapabilities.Android
            },
            Ui = new UiModule()
        };
        ApplicationRuntime.Initialize(applicationServices);

        _services = LauncherServiceRegistration.Build(applicationServices);
        PageRegistry.Initialize(_services.GetRequiredService<PageHostFactory>());
        PCL.UI.UiInteraction.PlatformRestart = RestartAndroidApp;
    }

    private static void RestartAndroidApp()
    {
        try
        {
            var context = global::Android.App.Application.Context;
            var launchIntent = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
            if (launchIntent?.Component is null) return;
            var restartIntent = Intent.MakeRestartActivityTask(launchIntent.Component);
            restartIntent?.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTask);
            if (restartIntent is null) return;
            context.StartActivity(restartIntent);
            global::Android.OS.Process.KillProcess(global::Android.OS.Process.MyPid());
        }
        catch (Exception ex)
        {
            PCL.Core.Logging.LogWrapper.Warn(ex, "Android", "重启应用失败");
        }
    }

    /// <summary>
    /// Points the launcher's existing download and launch pipeline at app-private storage and
    /// at the natives that ship inside the APK. Without this the mature Minecraft code would
    /// keep resolving desktop paths that do not exist on Android.
    /// </summary>
    public static void ConfigureMinecraftStorage(Context context)
    {
        // The folder itself comes from the shared default resolution (app-private on Android);
        // only the natives question is platform specific, because every native library already
        // sits in the APK's lib directory and nothing has to be extracted.
        GameLaunch.PlatformNativesFolder = () => context.ApplicationInfo!.NativeLibraryDir!;
        GameLaunch.PlatformJavaSelector = AndroidJavaSelector.Select;
        GameLaunch.PlatformLaunchLoaders = AndroidLaunchTail.Create;
    }
}
