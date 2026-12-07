using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using PCL.Core.App.Localization;
using PCL.Core.Minecraft.Profile;
using PCL.Core.Minecraft.Profile.Models;
using PCL.UI.Controls;
using PCL.UI.Controls.Skin;

namespace PCL.Views.Pages.Launch;

/// <summary>
/// 当前账号视图：皮肤头像、玩家名与验证方式，并提供皮肤与披风、修改信息、选择档案三个入口。 档案信息与菜单命令由
/// <see cref="PageLoginProfileSkinViewModel" /> 负责，页面保留菜单、 悬停动画与皮肤控件交互。
/// </summary>
public partial class PageLoginProfileSkin : LoginPageBase
{
    private readonly MyIconButton _btnEdit;
    private readonly MyIconButton _btnSelect;
    private readonly MyIconButton _btnSkin;
    private readonly MyCard _panButtons;
    private readonly MySkin _skin;
    private MyMenuItem? _menuSave;

    public PageLoginProfileSkin()
    {
        InitializeComponent();
        DataContext = ViewModel;
        _skin = this.FindControl<MySkin>("Skin")!;
        _panButtons = this.FindControl<MyCard>("PanButtons")!;
        _btnSkin = this.FindControl<MyIconButton>("BtnSkin")!;
        _btnEdit = this.FindControl<MyIconButton>("BtnEdit")!;
        _btnSelect = this.FindControl<MyIconButton>("BtnSelect")!;

        BuildSkinMenu();
        BuildEditMenu();

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.SaveSkinRequested += () => _ = _skin.SaveSkinAsync();
        ViewModel.RefreshSkinRequested += () => _skin.RefreshSource();
        ViewModel.RefreshRequested += RequestRefresh;

        _btnSkin.Click += (_, _) => _btnSkin.ContextMenu?.Open(_btnSkin);
        _btnEdit.Click += (_, _) => _btnEdit.ContextMenu?.Open(_btnEdit);
        ContextMenuHelper.Attach(_btnSkin, () => _btnSkin.ContextMenu);
        ContextMenuHelper.Attach(_btnEdit, () => _btnEdit.ContextMenu);
        _btnSelect.Click += (_, _) => ViewModel.SelectProfileCommand.Execute(null);
        _skin.CapeRequested += (_, _) => ViewModel.ChangeCapeCommand.Execute(null);
        _skin.Click += (_, _) => ShowSkinPreview();

        PointerEntered += (_, _) => ShowButtons();
        PointerExited += (_, e) =>
        {
            if (e.Pointer.Type != PointerType.Mouse)
                return;
            if (IsPointerOver || IsMenuOpen())
                return;
            HideButtons();
        };
        PointerReleased += (_, e) =>
        {
            if (e.Pointer.Type == PointerType.Mouse || IsMenuOpen())
                return;
            var pos = e.GetPosition(_panButtons);
            if (pos.X >= 0 && pos.Y >= 0 && pos.X <= _panButtons.Bounds.Width && pos.Y <= _panButtons.Bounds.Height)
                return;
            if (_panButtons.Opacity < 0.5d)
                ShowButtons();
            else
                HideButtons();
        };
    }

    private void ShowButtons()
    {
        AnimationService.Run(
            new OpacityAnimation(_panButtons, 1d - _panButtons.Opacity, 120),
            "PageLoginProfileSkin Button");
    }

    public PageLoginProfileSkinViewModel ViewModel { get; } = new();

    private async void ShowSkinPreview()
    {
        if (OperatingSystem.IsAndroid())
        {
            PCL.Navigation.PageRouter.Navigate(PCL.Navigation.PageIds.LaunchSkin);
            return;
        }

        if (_skin.ViewModel.SkinTexture is not { } texture) return;

        var preview = new SkinModelPreview
        {
            Skin = texture,
            Variant = SkinModelDetector.Detect(texture),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
        };
        var window = new Window
        {
            Title = Lang.Text("Launch.Account.ProfileSkin.SkinsAndCapes"),
            Width = 760,
            Height = 800,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = preview
        };
        window.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) window.Close();
        };
        if (TopLevel.GetTopLevel(this) is Window owner)
            await window.ShowDialog(owner);
        else
            window.Show();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PageLoginProfileSkinViewModel.SkinAddress):
                if (string.IsNullOrEmpty(ViewModel.SkinAddress))
                    _skin.Clear();
                else
                    _skin.Address = ViewModel.SkinAddress;
                break;
            case nameof(PageLoginProfileSkinViewModel.CanSave):
                _menuSave?.IsEnabled = ViewModel.CanSave;
                break;
            case nameof(PageLoginProfileSkinViewModel.HasCape):
                _skin.HasCape = ViewModel.HasCape;
                break;
        }
    }

    private void HideButtons()
    {
        AnimationService.Run(
            new OpacityAnimation(_panButtons, -_panButtons.Opacity, 120),
            "PageLoginProfileSkin Button");
    }

    private bool IsMenuOpen()
    {
        return _btnSkin.ContextMenu?.IsOpen == true || _btnEdit.ContextMenu?.IsOpen == true;
    }

    public override void Reload()
    {
        _ = ViewModel.ReloadAsync();
    }

    #region 菜单

    private void BuildSkinMenu()
    {
        var items = new List<MyMenuItem>();

        // 精简菜单：皮肤管理与刷新头像；正版/外置账号走官方切换，离线账号在 Android 进皮肤管理子页。
        AddItem(
            "Launch.Skin.Title",
            "lucide/shirt",
            OpenSkinPage);
        AddItem(
            "Launch.Account.ProfileSkin.RefreshSkin",
            "lucide/refresh-cw",
            () => ViewModel.RefreshSkinCommand.Execute(null));

        _btnSkin.ContextMenu = new ContextMenu
        {
            ItemsSource = items,
            HorizontalOffset = 10d,
            VerticalOffset = 18d
        };
        _btnSkin.ContextMenu.Closed += (_, _) =>
        {
            if (!IsPointerOver) HideButtons();
        };
        return;

        MyMenuItem AddItem(string headerKey, string svgIcon, Action action)
        {
            var item = new MyMenuItem
            {
                SvgIcon = svgIcon
            };
            item.SetLocalizedValue(MenuItem.HeaderProperty, headerKey);
            item.Click += (_, _) =>
            {
                action();
                HideButtons();
            };
            items.Add(item);
            return item;
        }
    }

    private void OpenSkinPage()
    {
        var profile = ProfileService.Current;
        if (profile?.ProfileType is ProfileType.Microsoft
            or ProfileType.Authlib
            or ProfileType.YggdrasilConnect)
        {
            ViewModel.ChangeSkinCommand.Execute(null);
            return;
        }

        if (OperatingSystem.IsAndroid())
        {
            PCL.Navigation.PageRouter.Navigate(PCL.Navigation.PageIds.LaunchSkin);
            return;
        }

        ViewModel.ChangeSkinCommand.Execute(null);
    }

    private void BuildEditMenu()
    {
        var items = new List<MyMenuItem>();

        AddItem(
            "Launch.Account.ProfileSkin.EditPassword",
            "lucide/key-round",
            () => ViewModel.EditPasswordCommand.Execute(null));
        AddItem(
            "Launch.Account.ProfileSkin.EditUsername",
            "lucide/user-pen",
            () => ViewModel.EditUserNameCommand.Execute(null));

        _btnEdit.ContextMenu = new ContextMenu
        {
            ItemsSource = items,
            HorizontalOffset = 10d,
            VerticalOffset = 18d
        };
        _btnEdit.ContextMenu.Closed += (_, _) =>
        {
            if (!IsPointerOver) HideButtons();
        };
        return;

        void AddItem(string headerKey, string svgIcon, Action action)
        {
            var item = new MyMenuItem
            {
                SvgIcon = svgIcon
            };
            item.SetLocalizedValue(MenuItem.HeaderProperty, headerKey);
            item.Click += (_, _) =>
            {
                action();
                HideButtons();
            };
            items.Add(item);
        }
    }

    #endregion
}