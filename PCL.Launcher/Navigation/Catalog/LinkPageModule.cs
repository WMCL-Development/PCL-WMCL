using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Views.Pages.Tools;
using PCL.Views.Shell;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Navigation.Catalog;

/// <summary>联机主入口：联机大厅、Astral 联机、陶瓦联机与 EasyTier 直连。</summary>
public sealed class LinkPageModule : IPageModule
{
    public IReadOnlyList<PageDescriptor> Pages { get; } =
    [
        new(
            PageIds.Link,
            "Main.Tab.Link",
            "lucide/link-2",
            MainTab.Link,
            152d,
            SubPageIds.LinkLobby,
            [new PageGroupDescriptor("multiplayer", "Tools.Left.Multiplayer", 0)],
            [
                Sub(
                    PageIds.Link,
                    SubPageIds.LinkLobby,
                    "Tools.Left.Lobby",
                    "lucide/globe",
                    "multiplayer",
                    0,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageToolsGameLink>(sp),
                    () => !Config.Preference.Hide.ToolsGameLink,
                    refresh: true),
                Sub(
                    PageIds.Link,
                    SubPageIds.LinkAstral,
                    "Tools.Left.Astral",
                    "lucide/send",
                    "multiplayer",
                    1,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageToolsAstral>(sp),
                    () => !Config.Preference.Hide.LinkAstral),
                Sub(
                    PageIds.Link,
                    SubPageIds.LinkTerracotta,
                    "Tools.GameLink.Mode.Terracotta",
                    "lucide/box",
                    "multiplayer",
                    2,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageToolsTerracotta>(sp),
                    () => !Config.Preference.Hide.LinkTerracotta),
                Sub(
                    PageIds.Link,
                    SubPageIds.LinkDirect,
                    "Tools.GameLink.Mode.Direct",
                    "lucide/network",
                    "multiplayer",
                    3,
                    (sp, _) => ActivatorUtilities.CreateInstance<PageToolsDirect>(sp),
                    () => !Config.Preference.Hide.LinkDirect)
            ],
            (sp, descriptor) => ActivatorUtilities.CreateInstance<LinkPageHost>(sp, descriptor))
    ];

    public IReadOnlyList<MainTabDescriptor> MainTabs { get; } =
    [
        new(
            MainTab.Link,
            PageIds.Link,
            "Main.Tab.Link",
            "lucide/link-2",
            3,
            1.05d)
        {
            IsVisible = () => HiddenFeatureState.ForceShow
                || !Config.Preference.Hide.PageLink
        }
    ];
}
