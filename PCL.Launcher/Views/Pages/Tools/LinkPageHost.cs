using Avalonia.Controls;
using PCL.Core.App.Localization;
using PCL.Navigation;

namespace PCL.Views.Pages.Tools;

/// <summary>联机页宿主：左栏常驻，右栏按联机方式子页描述缓存。</summary>
public sealed class LinkPageHost : IPageHost
{
    private readonly PageDescriptor _descriptor;
    private readonly PageLinkLeft _left;
    private readonly PageViewFactory _views;
    private readonly Dictionary<SubPageId, Control> _pages = [];

    public LinkPageHost(PageDescriptor descriptor, PageLinkLeft left, PageViewFactory views)
    {
        _descriptor = descriptor;
        _left = left;
        _views = views;
        _left.PageSelected += sub => PageRouter.Navigate(PageIds.Link, sub);
    }

    public PageId Page => PageIds.Link;

    public MainTab? Tab => MainTab.Link;

    public double LeftWidth => _descriptor.LeftWidth;

    public string GetTitle(PageRoute route)
    {
        var sub = _descriptor.NormalizeSubPage(route.SubPage);
        var page = _descriptor.FindSubPage(sub);
        return page is null ? Lang.Text("Main.Tab.Link") : Lang.Text(page.TitleKey);
    }

    public Control? GetLeft(PageRoute route)
    {
        _left.Select(_descriptor.NormalizeSubPage(route.SubPage));
        return _left;
    }

    public Control GetRight(PageRoute route)
    {
        var sub = _descriptor.NormalizeSubPage(route.SubPage);
        if (_pages.TryGetValue(sub, out var cached)) return cached;
        var page = _descriptor.FindSubPage(sub)
            ?? throw new InvalidOperationException($"未找到联机子页：{sub}");
        return _pages[sub] = _views.Create(page, route);
    }
}
