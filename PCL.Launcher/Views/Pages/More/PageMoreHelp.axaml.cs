using Avalonia.Controls;
using PCL.UI.Controls;

namespace PCL.Views.Pages.More;

/// <summary>帮助入口：打开项目帮助视频。</summary>
public partial class PageMoreHelp : MyPageRight
{
    private const string HelpUrl = "https://www.bilibili.com/video/BV1uT4y1P7CX";

    public PageMoreHelp()
    {
        InitializeComponent();
        BtnOpen.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
                await launcher.LaunchUriAsync(new Uri(HelpUrl));
        };
    }
}
