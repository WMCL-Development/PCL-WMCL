using Avalonia.Controls;

namespace PCL.Views;

/// <summary>Window or shell that can host a full-screen layer.</summary>
public interface IFullScreenHost
{
    void ShowFullScreen(Control control);
    void CloseFullScreen();
}
