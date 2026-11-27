using PCL.Core.Minecraft.Java;

namespace PCL;

public static partial class GameLaunch
{
    /// <summary>Android keeps natives inside the APK.</summary>
    public static Func<string>? PlatformNativesFolder { get; set; }

    /// <summary>Android-owned launch tail loaders.</summary>
    public static Func<List<Loading.LoaderBase>>? PlatformLaunchLoaders { get; set; }

    /// <summary>The plan produced by the argument step for a platform-owned tail.</summary>
    public static JavaLaunchPlan? CurrentLaunchPlan => _mcLaunchPlan;

    /// <summary>Android runtime selector.</summary>
    public static Func<Version, Version, IReadOnlySet<int>?, JavaEntry?>? PlatformJavaSelector { get; set; }

    public static void SelectJava(JavaEntry entry) => mcLaunchJavaSelected = entry;
}
