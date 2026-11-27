using Android.App;
using Android.Content;

namespace PCL.Android;

/// <summary>
/// Single completion path for the :game Activity. Both a normal JVM return and
/// an Activity destroyed by the system race through here; only the first caller
/// writes the result and calls SetResult.
/// </summary>
internal static class GameExitChannel
{
    private static int _completed;

    public static bool TryComplete(Activity activity, Exception? error, Result result)
    {
        if (Interlocked.Exchange(ref _completed, 1) != 0) return false;
        try
        {
            File.WriteAllText(AndroidJavaPaths.GameResultFile(activity), error?.Message ?? "");
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Warn("WMCL.GAME", "write result failed: " + exception.Message);
        }
        try
        {
            activity.SetResult(result, AndroidGameHost.CreateResultIntent(error));
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Warn("WMCL.GAME", "set result failed: " + exception.Message);
        }
        return true;
    }
}
