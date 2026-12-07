using Avalonia.Controls;
using PCL.Core.App.Localization;
using PCL.Navigation;
using PCL.UI.Controls;

namespace PCL.Views.Pages.Setup;

/// <summary>虚拟按键布局编辑器宿主：作为标准二级子页接入 PageRouter，复用主顶栏与统一的页面切换动画。</summary>
public sealed class PageSetupControlsEditorHost : IPageHost
{
    public PageId Page => PageIds.ControlsEditor;

    public MainTab? Tab => null;

    public double LeftWidth => 0d;

    public string GetTitle(PageRoute stack) => Lang.Text("Setup.Controls.Edit");

    public Control? GetLeft(PageRoute stack) => null;

    public Control GetRight(PageRoute stack)
    {
        var filePath = stack.Parameter?.Value as string;
        var items = ControlLayoutStore.LoadAll();
        var item = (!string.IsNullOrWhiteSpace(filePath)
                       ? items.FirstOrDefault(x => string.Equals(x.FilePath, filePath, StringComparison.OrdinalIgnoreCase))
                       : null)
                   ?? items.FirstOrDefault();

        var editor = new ControlsEditorView(item?.Json.ToJsonString());
        if (item is not null)
        {
            editor.SaveRequested += root =>
            {
                item.Json = root;
                ControlLayoutStore.SetActive(item);
            };
        }

        editor.CloseRequested += () => PageRouter.Back();
        return new ControlsEditorPage(editor);
    }

    private sealed class ControlsEditorPage : MyPageRight
    {
        public ControlsEditorPage(Control content)
        {
            Child = content;
        }
    }
}
