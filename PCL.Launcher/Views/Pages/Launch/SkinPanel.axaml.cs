using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using PCL.UI.Controls;
using Avalonia.Media.Imaging;
using PCL.Core.App;
using PCL.Core.App.Localization;
using PCL.Core.Logging;
using PCL.Core.Minecraft.Profile;
using PCL.Core.Minecraft.Profile.Models;
using PCL.Core.UI;
using PCL.Core.UI.Hints;
using PCL.UI.Controls.Skin;

namespace PCL.Views.Pages.Launch;

/// <summary>
///     皮肤界面：左侧 3D 预览（含披风），右侧本地预览、账号上传与皮肤编辑器入口。
///     与 WMCL 的皮肤窗口职责一致，但复用启动器已有的档案服务。
/// </summary>
public partial class SkinPanel : UserControl
{
    private readonly SkinModelPreview _model;
    private string? _localSkinPath;
    private bool _hasCustomSkin;
    private bool _updatingModelCombo;

    public SkinPanel()
    {
        InitializeComponent();

        // 桌面弹窗需要足够大的初始尺寸；Android 子页按可用空间自适应。
        if (OperatingSystem.IsAndroid())
        {
            MinWidth = 520;
            MinHeight = 300;
        }
        else
        {
            MinWidth = 620;
            MinHeight = 420;
        }

        _model = this.FindControl<SkinModelPreview>("Model")!;
        var walk = this.FindControl<CheckBox>("ChkWalk")!;
        walk.IsCheckedChanged += (_, _) => _model.WalkAnimation = walk.IsChecked == true;

        BtnPickSkin.Click += async (_, _) => await PickSkinAsync().ConfigureAwait(true);
        BtnUploadSkin.Click += async (_, _) => await UploadSkinAsync().ConfigureAwait(true);
        BtnSaveSkin.Click += async (_, _) => await SaveSkinAsync().ConfigureAwait(true);
        ComboModel.SelectionChanged += OnModelSelectionChanged;

        BtnOpenEditor.Click += (_, _) => OpenEditor();

        this.FindControl<MyButton>("BtnFront").Click += OnFront;
        this.FindControl<MyButton>("BtnBack").Click += OnBack;
        this.FindControl<MyButton>("BtnReset").Click += OnReset;

        Loaded += (_, _) => _ = LoadCurrentSkinAsync();
    }

    /// <summary>载入当前账号皮肤作为预览起点（正版 / 第三方账号从统一缓存读取）。</summary>
    private async Task LoadCurrentSkinAsync()
    {
        var profile = ProfileService.Current;
        if (profile is null)
        {
            LabAccount.IsVisible = false;
            BtnUploadSkin.IsVisible = false;
            return;
        }

        var canUpload = profile.ProfileType != ProfileType.Offline;
        LabAccount.IsVisible = canUpload;
        BtnUploadSkin.IsVisible = canUpload;
        IsEnabled = false;
        try
        {
            var address = profile.ProfileType == ProfileType.Offline
                ? LaunchLoginHelper.GetOfflineSkinAddress(profile)
                : await Task.Run(() =>
                {
                    try
                    {
                        return LaunchLoginHelper.GetOnlineSkinAddress(profile);
                    }
                    catch (Exception ex)
                    {
                        LogWrapper.Warn("Skin", $"获取在线皮肤失败：{profile.UserName}：{ex.Message}");
                        return LaunchLoginHelper.GetOfflineSkinAddress(profile);
                    }
                }).ConfigureAwait(true);

            if (string.IsNullOrWhiteSpace(address))
                return;

            Bitmap bitmap;
            if (address.StartsWith("avares://", StringComparison.OrdinalIgnoreCase))
            {
                await using var assetStream = Avalonia.Platform.AssetLoader.Open(new Uri(address));
                bitmap = new Bitmap(assetStream);
                _localSkinPath = null;
                _hasCustomSkin = false;
            }
            else if (File.Exists(address))
            {
                using var stream = File.OpenRead(address);
                bitmap = new Bitmap(stream);
                _localSkinPath = address;
                _hasCustomSkin = true;
            }
            else
            {
                return;
            }

            _model.Skin = bitmap;
            _model.Variant = SkinModelDetector.Detect(bitmap);
            SetComboIndexSilently(ResolveInitialComboIndex(profile, _hasCustomSkin));
        }
        catch (Exception exception)
        {
            LogWrapper.Warn("Skin", "载入当前皮肤失败：" + exception.Message);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private static int ResolveInitialComboIndex(McProfile profile, bool hasCustomSkin)
    {
        if (hasCustomSkin || profile.ProfileType != ProfileType.Offline)
            return 0; // Auto

        if (string.Equals(profile.SkinHeadId, "Steve", StringComparison.OrdinalIgnoreCase))
            return 1;
        if (string.Equals(profile.SkinHeadId, "Alex", StringComparison.OrdinalIgnoreCase))
            return 2;
        return 0;
    }

    private void SetComboIndexSilently(int index)
    {
        _updatingModelCombo = true;
        try
        {
            ComboModel.SelectedIndex = index;
        }
        finally
        {
            _updatingModelCombo = false;
        }
    }

    private async Task PickSkinAsync()
    {
        var path = await SystemDialogs.SelectFileAsync(
            Lang.Text("Tools.Test.Avatar.FileFilter"),
            Lang.Text("Launch.Skin.PickSkin")).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            _localSkinPath = path;
            _hasCustomSkin = true;
            using var stream = File.OpenRead(path);
            var bitmap = new Bitmap(stream);
            _model.Skin = bitmap;
            _model.Variant = SkinModelDetector.Detect(bitmap);
            SetComboIndexSilently(0);
        }
        catch (Exception exception)
        {
            LogWrapper.Warn("Skin", "加载皮肤失败：" + exception.Message);
            HintService.Show(Hints.Error(Lang.Text("Tools.Test.Avatar.LoadFailed")));
        }
    }

    private async Task UploadSkinAsync()
    {
        var profile = ProfileService.Current;
        if (profile is null || _localSkinPath is null)
        {
            HintService.Show(Hints.Warning(Lang.Text("Launch.Skin.NeedLocalFile")));
            return;
        }

        if (profile.ProfileType != ProfileType.Microsoft)
        {
            // 第三方账号没有开放上传接口，交给其个人中心处理。
            if (!string.IsNullOrWhiteSpace(profile.Server))
                Basics.OpenUrl(profile.Server.TrimEnd('/') + "/user/closet");
            else
                HintService.Show(Hints.Warning(Lang.Text("Launch.Skin.Unsupported")));
            return;
        }

        if (string.IsNullOrWhiteSpace(profile.AccessToken))
        {
            HintService.Show(Hints.Warning(Lang.Text("Launch.Skin.NeedLogin")));
            return;
        }

        HintService.Show(Hints.Info(Lang.Text("Launch.Skin.Uploading")));
        var ok = await MinecraftSkinService
            .UploadSkinAsync(profile.AccessToken, MinecraftSkinService.ReadPng(_localSkinPath),
                _model.Variant)
            .ConfigureAwait(true);

        HintService.Show(ok
            ? Hints.Success(Lang.Text("Launch.Skin.Uploaded"))
            : Hints.Error(Lang.Text("Launch.Skin.UploadFailed")));
    }

    private void OnModelSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingModelCombo) return;
        var index = ComboModel.SelectedIndex;
        if (index < 0) return;

        if (_hasCustomSkin)
        {
            // 已自选皮肤时：Auto 自动识别，Steve 切粗臂，Alex 切细臂，不替换皮肤贴图。
            _model.Variant = index switch
            {
                1 => "classic",
                2 => "slim",
                _ => _model.Skin is not null ? SkinModelDetector.Detect(_model.Skin) : "classic"
            };
            return;
        }

        // 未自选皮肤时：Auto 恢复账号默认，Steve / Alex 直接切换对应内置皮肤与模型。
        switch (index)
        {
            case 1:
                ApplyDefaultSkin("Steve", "classic", persistSkinHeadId: "Steve");
                break;
            case 2:
                ApplyDefaultSkin("Alex", "slim", persistSkinHeadId: "Alex");
                break;
            default:
                var profile = ProfileService.Current;
                var defaultAddress = LaunchLoginHelper.GetOfflineSkinAddress(profile?.Uuid);
                var isAlex = defaultAddress.EndsWith("Alex.png", StringComparison.OrdinalIgnoreCase);
                ApplyDefaultSkin(isAlex ? "Alex" : "Steve", isAlex ? "slim" : "classic", persistSkinHeadId: "");
                break;
        }
    }

    private void ApplyDefaultSkin(string skinName, string variant, string persistSkinHeadId)
    {
        try
        {
            var uri = new Uri($"{LauncherPaths.ImageRoot}Skins/{skinName}.png");
            using var stream = Avalonia.Platform.AssetLoader.Open(uri);
            var bitmap = new Bitmap(stream);
            _model.Skin = bitmap;
            _model.Variant = variant;
            _localSkinPath = null;

            if (ProfileService.Current is { ProfileType: ProfileType.Offline } current)
            {
                var updated = current.Clone();
                updated.SkinHeadId = persistSkinHeadId;
                ProfileService.Update(current, updated);
                ProfileService.Select(updated);
                PageLaunchLeft.Current?.RefreshPage(false);
            }
        }
        catch (Exception exception)
        {
            LogWrapper.Warn("Skin", "切换默认皮肤失败：" + exception.Message);
        }
    }

    /// <summary>确保当前预览皮肤（含内置 Steve/Alex）在磁盘上有可编辑/可导出的 PNG 文件。</summary>
    private string? EnsureSkinFileOnDisk()
    {
        if (!string.IsNullOrWhiteSpace(_localSkinPath) && File.Exists(_localSkinPath))
            return _localSkinPath;
        if (_model.Skin is null)
            return null;

        Directory.CreateDirectory(Paths.Temp);
        var tempPath = Path.Combine(Paths.Temp, "skin-current.png");
        _model.Skin.Save(tempPath);
        _localSkinPath = tempPath;
        return tempPath;
    }

    private async Task SaveSkinAsync()
    {
        try
        {
            var source = EnsureSkinFileOnDisk();
            if (source is null)
            {
                HintService.Show(Hints.Warning(Lang.Text("Launch.Skin.NeedLocalFile")));
                return;
            }

            var target = await SystemDialogs.SelectSaveFileAsync(
                Lang.Text("Launch.Skin.SaveAs"), "skin.png",
                Lang.Text("Tools.Test.Achievement.FileFilter")).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(target)) return;

            var parentDir = Path.GetDirectoryName(target);
            if (!string.IsNullOrWhiteSpace(parentDir))
                Directory.CreateDirectory(parentDir);

            await using (var input = File.OpenRead(source))
            await using (var output = File.Create(target))
            {
                await input.CopyToAsync(output).ConfigureAwait(true);
                await output.FlushAsync().ConfigureAwait(true);
            }

            var savedMsg = target.Contains("saf-save", StringComparison.OrdinalIgnoreCase)
                ? Lang.Text("Launch.Skin.Saved")
                : $"{Lang.Text("Launch.Skin.Saved")}：{target}";
            HintService.Show(Hints.Success(savedMsg));
        }
        catch (Exception exception)
        {
            LogWrapper.Warn("Skin", "保存皮肤失败：" + exception.Message);
            HintService.Show(Hints.Error(Lang.Text("Launch.Skin.EditorFailed")));
        }
    }

    private void OpenEditor()
    {
        var path = EnsureSkinFileOnDisk();
        if (path is null || !File.Exists(path))
        {
            HintService.Show(Hints.Warning(Lang.Text("Launch.Skin.NeedLocalFile")));
            return;
        }

        try
        {
            using var stream = File.OpenRead(path);
            var bitmap = new Bitmap(stream);
            ShowSkinEditor(bitmap);
        }
        catch (Exception exception)
        {
            LogWrapper.Warn("Skin", "打开皮肤编辑器失败：" + exception.Message);
            HintService.Show(Hints.Error(Lang.Text("Launch.Skin.EditorFailed")));
        }
    }

    /// <summary>
    ///     Android 上用独立子页打开编辑器（小屏弹窗会被裁切）；桌面保持原有的弹窗行为。
    /// </summary>
    private void ShowSkinEditor(Avalonia.Media.Imaging.Bitmap bitmap)
    {
        if (OperatingSystem.IsAndroid())
        {
            var path = _localSkinPath;
            if (string.IsNullOrWhiteSpace(path)) return;
            PCL.Navigation.PageRouter.Navigate(PCL.Navigation.PageIds.LaunchSkinEditor, parameter: path);
            return;
        }

        var variant = _model.Variant;
        _ = PCL.Core.UI.Dialogs.DialogService.Instance.ShowAsync(
            new PCL.UI.Dialogs.ContentDialogRequest
            {
                Title = Lang.Text("Skin.Editor.Title"),
                ContentFactory = () => new SkinEditorPanel(bitmap, variant)
            });
    }

    private void OnFront(object? sender, PointerReleasedEventArgs? e) => _model.Yaw = 0;
    private void OnBack(object? sender, PointerReleasedEventArgs? e) => _model.Yaw = 180;
    private void OnReset(object? sender, PointerReleasedEventArgs? e) => _model.ResetView();
}
