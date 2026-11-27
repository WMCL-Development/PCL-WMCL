using Avalonia.Controls;
using PCL.Core.App.Localization;
using PCL.Navigation;

namespace PCL.Views.Pages.Tools;

/// <summary>联机主页宿主：没有左栏，直接呈现联机大厅。</summary>
public sealed class LinkPageHost : IPageHost
{
    private readonly PageDescriptor _descriptor;
    private readonly PageViewFactory _views;
    private Control? _right;

    public LinkPageHost(PageDescriptor descriptor, PageViewFactory views)
    {
        _descriptor = descriptor;
        _views = views;
    }

    public PageId Page => PageIds.Link;

    public MainTab? Tab => MainTab.Link;

    public double LeftWidth => 0d;

    public string GetTitle(PageRoute route) => Lang.Text("Main.Tab.Link");

    public Control? GetLeft(PageRoute route) => null;

    public Control GetRight(PageRoute route)
    {
        return _right ??= _views.Create(_descriptor.SubPages[0], route);
    }
}
