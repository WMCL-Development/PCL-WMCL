using Avalonia.Controls;
using PCL.Core.App.Localization;
using PCL.Navigation;

namespace PCL.Views.Pages.More;

/// <summary>更多页宿主：左栏常驻，右栏按子页描述缓存。</summary>
public sealed class MorePageHost : IPageHost
{
    private readonly PageDescriptor _descriptor;
    private readonly PageMoreLeft _left;
    private readonly PageViewFactory _views;
    private readonly Dictionary<SubPageId, Control> _pages = [];

    public MorePageHost(PageDescriptor descriptor, PageMoreLeft left, PageViewFactory views)
    {
        _descriptor = descriptor;
        _left = left;
        _views = views;
        _left.PageSelected += sub => PageRouter.Navigate(PageIds.More, sub);
    }

    public PageId Page => PageIds.More;
    public MainTab? Tab => MainTab.More;
    public double LeftWidth => _descriptor.LeftWidth;

    public string GetTitle(PageRoute route)
    {
        var sub = _descriptor.NormalizeSubPage(route.SubPage);
        var page = _descriptor.FindSubPage(sub);
        return page is null ? string.Empty : Lang.Text(page.TitleKey);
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
            ?? throw new InvalidOperationException($"未找到更多子页：{sub}");
        return _pages[sub] = _views.Create(page, route);
    }
}
