using Android.App;
using Android.Content;
using PCL;

namespace PCL.Android;

/// <summary>
/// Carries one launch plan from the shared loader pipeline to the game Activity.
/// The Activity runs in the :game process and hosts the JVM there.
/// </summary>
internal sealed record AndroidGameRequest(JavaRuntimePackage Package, JavaLaunchPlan Plan);

internal static class AndroidGameHost
{
    internal const int RequestCode = 0x4741; // 'GA'
    private const string ExtraMajor = "pcl.game.major";
    private const string ExtraJvmOptions = "pcl.game.jvmOptions";
    private const string ExtraClassPath = "pcl.game.classPath";
    private const string ExtraMainClass = "pcl.game.mainClass";
    private const string ExtraGameArguments = "pcl.game.arguments";
    private const string ExtraWorkingDirectory = "pcl.game.workingDirectory";
    private const string ExtraNativesDirectory = "pcl.game.nativesDirectory";
    private const string ExtraError = "pcl.game.error";

    /// <summary>
    /// Starts the :game Activity and returns once Android has accepted the launch.
    /// The loader must not wait for the whole game session; otherwise the launcher UI
    /// stays in "launching" for the entire play session.
    /// </summary>
    public static Task<Exception?> LaunchAsync(Activity owner, JavaRuntimePackage package, JavaLaunchPlan plan)
    {
        try
        {
            using var intent = new Intent(owner, typeof(AndroidGameActivity));
            intent.PutExtra(ExtraMajor, package.Major);
            intent.PutExtra(ExtraJvmOptions, plan.JvmOptions.ToArray());
            intent.PutExtra(ExtraClassPath, plan.ClassPathEntries.ToArray());
            intent.PutExtra(ExtraMainClass, plan.MainClass);
            intent.PutExtra(ExtraGameArguments, plan.GameArguments.ToArray());
            intent.PutExtra(ExtraWorkingDirectory, plan.WorkingDirectory);
            intent.PutExtra(ExtraNativesDirectory, plan.NativesDirectory);
            owner.StartActivityForResult(intent, RequestCode);
            return Task.FromResult<Exception?>(null);
        }
        catch (Exception exception)
        {
            return Task.FromResult<Exception?>(exception);
        }
    }

    internal static AndroidGameRequest? RequestFromIntent(Intent? intent)
    {
        if (intent is null) return null;
        var major = intent.GetIntExtra(ExtraMajor, -1);
        var mainClass = intent.GetStringExtra(ExtraMainClass);
        var workingDirectory = intent.GetStringExtra(ExtraWorkingDirectory);
        if (major < 0 || string.IsNullOrWhiteSpace(mainClass) || string.IsNullOrWhiteSpace(workingDirectory))
            return null;
        var package = JavaRuntimePackage.Catalog.FirstOrDefault(candidate => candidate.Major == major);
        if (package is null) return null;
        var options = intent.GetStringArrayExtra(ExtraJvmOptions) ?? [];
        var arguments = intent.GetStringArrayExtra(ExtraGameArguments) ?? [];
        var classPath = intent.GetStringArrayExtra(ExtraClassPath) ?? [];
        var plan = new JavaLaunchPlan(
            options,
            mainClass,
            arguments,
            workingDirectory,
            intent.GetStringExtra(ExtraNativesDirectory),
            classPath);
        return new AndroidGameRequest(package, plan);
    }

    internal static bool HandleActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != RequestCode) return false;
        var error = data?.GetStringExtra(ExtraError);
        if (error is not null)
            global::Android.Util.Log.Warn("WMCL.GAME", "game result: " + error);
        return true;
    }

    internal static Intent CreateResultIntent(Exception? error)
    {
        var intent = new Intent();
        if (error is not null)
            intent.PutExtra(ExtraError, error.Message);
        return intent;
    }
}
