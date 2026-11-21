using Android.App;
using Android.Content;
using PCL;

namespace PCL.Android;

/// <summary>
/// Carries one launch plan from the shared loader pipeline to the game Activity. The
/// Activity owns the Surface; the non-exported :jvm service only receives it over Binder.
/// </summary>
internal sealed record AndroidGameRequest(JavaRuntimePackage Package, JavaLaunchPlan Plan);

internal static class AndroidGameHost
{
    private static AndroidGameRequest? _pending;
    private static TaskCompletionSource<Exception?>? _completion;

    /// <summary>Must be called on the UI thread.</summary>
    public static Task<Exception?> LaunchAsync(Activity owner, JavaRuntimePackage package, JavaLaunchPlan plan)
    {
        if (_completion is not null)
            throw new InvalidOperationException("Android 游戏 Activity 已在运行。");

        var completion = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending = new AndroidGameRequest(package, plan);
        _completion = completion;
        try
        {
            using var intent = new Intent(owner, typeof(AndroidGameActivity));
            owner.StartActivity(intent);
        }
        catch
        {
            _pending = null;
            _completion = null;
            throw;
        }

        return completion.Task;
    }

    internal static AndroidGameRequest? TakePending()
    {
        var pending = _pending;
        _pending = null;
        return pending;
    }

    internal static void Complete(Exception? error)
    {
        var completion = Interlocked.Exchange(ref _completion, null);
        _pending = null;
        completion?.TrySetResult(error);
    }
}
