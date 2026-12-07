using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Views.Pages.More;
using PCL.Views.Pages.Setup;
using PCL.Views.Pages.Tools;
using PCL.Views.Shell;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Navigation.Catalog;

/// <summary>更多页：工具箱、帮助、关于、反馈与日志。</summary>
public sealed class MorePageModule : IPageModule
{
    public IReadOnlyList<PageDescriptor> Pages { get; } =
    [
        new(
            PageIds.More,
            "Main.Tab.More",
            "lucide/ellipsis",
            MainTab.More,
            150d,
            SubPageIds.MoreToolbox,
            [new PageGroupDescriptor("tools", "Tools.Left.Utilities", 0)],
            [
                Sub(PageIds.More, SubPageIds.MoreToolbox, "Tools.Left.Utilities.Title",
                    "lucide/tool-case", "tools", 0,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageToolsTest>(sp),
                    () => !Config.Preference.Hide.ToolsTest),
                Sub(PageIds.More, SubPageIds.MoreHelp, "More.Left.Help",
                    "lucide/circle-help", "tools", 1,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageMoreHelp>(sp),
                    () => !Config.Preference.Hide.MoreHelp),
                Sub(PageIds.More, SubPageIds.MoreAbout, "Setup.Left.Item.About",
                    "lucide/info", "tools", 2,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageSetupAbout>(sp),
                    () => !Config.Preference.Hide.SetupAbout),
                Sub(PageIds.More, SubPageIds.MoreFeedback, "Setup.Left.Item.Feedback",
                    "lucide/message-circle", "tools", 3,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageSetupFeedback>(sp),
                    () => !Config.Preference.Hide.SetupFeedback),
                Sub(PageIds.More, SubPageIds.MoreLog, "Setup.Left.Item.Log",
                    "lucide/scroll-text", "tools", 4,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageSetupLog>(sp),
                    () => !Config.Preference.Hide.SetupLog)
            ],
            (sp, descriptor) => ActivatorUtilities.CreateInstance<MorePageHost>(sp, descriptor)),
        new(
            PageIds.Collection,
            "Tools.Test.Lottery.CollectionHeader",
            "lucide/package",
            null,
            0d,
            null,
            [],
            [],
            (sp, _) => ActivatorUtilities.CreateInstance<CollectionHost>(sp)),
        new(
            PageIds.ItemPicker,
            "Tools.Test.Achievement.Pick",
            "lucide/search",
            null,
            0d,
            null,
            [],
            [],
            (sp, _) => ActivatorUtilities.CreateInstance<ItemPickerHost>(sp))
    ];

    public IReadOnlyList<MainTabDescriptor> MainTabs { get; } =
    [
        new(MainTab.More, PageIds.More, "Main.Tab.More", "lucide/ellipsis", 4)
        {
            IsVisible = () => HiddenFeatureState.ForceShow
                || !Config.Preference.Hide.PageMore
        }
    ];
}
