using Microsoft.Extensions.DependencyInjection;
using PCL.Views.Pages.More;
using PCL.Views.Pages.Setup;
using PCL.Views.Pages.Tools;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Navigation.Catalog;

/// <summary>更多页：工具箱、关于、反馈与日志。</summary>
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
                    (sp, _) => ActivatorUtilities.CreateInstance<PageToolsTest>(sp)),
                Sub(PageIds.More, SubPageIds.MoreHelp, "More.Left.Help",
                    "lucide/circle-help", "tools", 1,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageMoreHelp>(sp)),
                Sub(PageIds.More, SubPageIds.MoreAbout, "Setup.Left.Item.About",
                    "lucide/info", "tools", 1,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageSetupAbout>(sp)),
                Sub(PageIds.More, SubPageIds.MoreFeedback, "Setup.Left.Item.Feedback",
                    "lucide/message-circle", "tools", 2,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageSetupFeedback>(sp)),
                Sub(PageIds.More, SubPageIds.MoreLog, "Setup.Left.Item.Log",
                    "lucide/scroll-text", "tools", 3,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageSetupLog>(sp))
            ],
            (sp, descriptor) => ActivatorUtilities.CreateInstance<MorePageHost>(sp, descriptor))
    ];

    public IReadOnlyList<MainTabDescriptor> MainTabs { get; } =
    [
        new(MainTab.More, PageIds.More, "Main.Tab.More", "lucide/ellipsis", 4)
    ];
}
