using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Views.Pages.Tools;
using PCL.Views.Shell;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Navigation.Catalog;

/// <summary>联机主入口：复用现有联机大厅页，独立成一个顶级页面。</summary>
public sealed class LinkPageModule : IPageModule
{
    public IReadOnlyList<PageDescriptor> Pages { get; } =
    [
        new(
            PageIds.Link,
            "Main.Tab.Link",
            "lucide/users",
            MainTab.Link,
            0d,
            SubPageIds.LinkLobby,
            [],
            [
                Sub(
                    PageIds.Link,
                    SubPageIds.LinkLobby,
                    "Tools.Left.Lobby",
                    "lucide/users",
                    null,
                    0,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageToolsGameLink>(sp),
                    () => !Config.Preference.Hide.ToolsGameLink,
                    refresh: true)
            ],
            (sp, descriptor) => ActivatorUtilities.CreateInstance<LinkPageHost>(sp, descriptor))
    ];

    public IReadOnlyList<MainTabDescriptor> MainTabs { get; } =
    [
        new(
            MainTab.Link,
            PageIds.Link,
            "Main.Tab.Link",
            "lucide/users",
            3,
            1.05d)
        {
            IsVisible = () => HiddenFeatureState.ForceShow
                || !Config.Preference.Hide.PageLink
        }
    ];
}
