using CommunityToolkit.Mvvm.ComponentModel;
using PCL.Core.App;
using PCL.Core.App.Localization;
using PCL.Core.UI.Dialogs;
using PCL.Core.UI.Theme;
using PCL.Core.ViewModel;

namespace PCL;

/// <summary>界面个性化设置页的视图模型。</summary>
public partial class PageSetupUIViewModel : ViewModelBase
{
    [ObservableProperty] private int _backgroundBlur =
        Config.Preference.Background.WallpaperBlurRadius;

    [ObservableProperty] private bool _backgroundBlurVisible;

    [ObservableProperty] private bool _backgroundClearEnabled = true;

    [ObservableProperty] private bool _backgroundClearVisible;

    private int _backgroundCount;

    [ObservableProperty] private int _backgroundOpacity =
        Config.Preference.Background.WallpaperOpacity;

    [ObservableProperty] private bool _backgroundOpacityVisible;

    [ObservableProperty] private int _backgroundSuitSelectedIndex;

    [ObservableProperty] private bool _backgroundSuitVisible;
    
    [ObservableProperty] private int _blurRadius = Config.Preference.Blur.Radius;

    [ObservableProperty] private string _customNetText = string.Empty;

    [ObservableProperty] private int _customPresetSelectedIndex = -1;

    [ObservableProperty] private int _darkColorSelectedIndex = -1;

    [ObservableProperty] private int _darkModeSelectedIndex = -1;

    [ObservableProperty] private bool _featureHideVisible = true;

    private bool _forceShowFeatureHide;
    private bool _hasBackground;
    private bool _hasMusic;
    [ObservableProperty] private bool _launcherHideVisible;

    [ObservableProperty] private int _launcherOpacity = Config.Preference.Theme.WindowOpacity;

    /// <summary>界面缩放百分比（80~150）。</summary>
    [ObservableProperty] private int _uiScalePercent = Config.Preference.UiScalePercent;

    public int UiScaleOffset
    {
        get => Math.Clamp(UiScalePercent - 80, 0, 70);
        set => UiScalePercent = Math.Clamp(value, 0, 70) + 80;
    }

    /// <summary>主题微调：色相（0–100，50 为不变）。</summary>
    [ObservableProperty] private int _themeHueOffset = Config.Preference.Theme.ThemeHueOffset;

    /// <summary>主题微调：明度。</summary>
    [ObservableProperty] private int _themeLightOffset = Config.Preference.Theme.ThemeLightOffset;

    /// <summary>主题微调：色度。</summary>
    [ObservableProperty] private int _themeChromaOffset = Config.Preference.Theme.ThemeChromaOffset;

    [ObservableProperty] private int _lightColorSelectedIndex = -1;

    [ObservableProperty] private string _logoText = string.Empty;

    [ObservableProperty] private bool _musicClearEnabled = true;

    [ObservableProperty] private bool _musicClearVisible;

    private int _musicCount;

    [ObservableProperty] private bool _musicDetailVisible;

    [ObservableProperty] private int _musicVolume = Config.Preference.Music.Volume;

    [ObservableProperty] private bool _musicVolumeVisible;

    private bool _reloading;

    public string BackgroundTitle =>
        _hasBackground
            ? Lang.Text("Setup.Ui.Background.TitleWithCount", _backgroundCount)
            : Lang.Text("Setup.Ui.Background.TitleDefault");

    public string FeatureHideTitle =>
        _forceShowFeatureHide
            ? Lang.Text(OperatingSystem.IsAndroid()
                ? "Setup.Ui.FeatureHide.TitleTemporarilyDisabled.Mobile"
                : "Setup.Ui.FeatureHide.TitleTemporarilyDisabled")
            : Lang.Text("Setup.Ui.FeatureHide.Title");

    public string MusicTitle =>
        _hasMusic
            ? Lang.Text("Setup.Ui.Music.TitleWithCount", _musicCount)
            : Lang.Text("Setup.Ui.Music.Title");

    partial void OnDarkModeSelectedIndexChanged(int value)
    {
        if (!_reloading && value >= 0)
            Config.Preference.Theme.ColorMode = (ColorMode)value;
    }

    partial void OnLightColorSelectedIndexChanged(int value)
    {
        if (!_reloading && value >= 0)
            Config.Preference.Theme.LightColor =
                ThemePresetCatalog.At(value, Basics.IsAprilFool).Value;
    }

    partial void OnDarkColorSelectedIndexChanged(int value)
    {
        if (!_reloading && value >= 0)
            Config.Preference.Theme.DarkColor =
                ThemePresetCatalog.At(value, Basics.IsAprilFool).Value;
    }

    partial void OnBackgroundSuitSelectedIndexChanged(int value)
    {
        if (!_reloading && value >= 0)
            Config.Preference.Background.WallpaperSuitMode = value;
    }

    partial void OnCustomPresetSelectedIndexChanged(int value)
    {
        if (!_reloading && value >= 0)
            Config.Preference.Homepage.SelectedPreset = value;
    }

    partial void OnLogoTextChanged(string value)
    {
        if (!_reloading)
            Config.Preference.WindowTitleCustomText = value ?? string.Empty;
    }

    partial void OnLauncherOpacityChanged(int value)
    {
        if (!_reloading) Config.Preference.Theme.WindowOpacity = value;
    }

    partial void OnUiScalePercentChanged(int value)
    {
        if (!_reloading) Config.Preference.UiScalePercent = Math.Clamp(value, 80, 150);
        OnPropertyChanged(nameof(UiScaleOffset));
        if (!_reloading) PCL.UI.UiScaleNotifier.Notify();
    }

    partial void OnThemeHueOffsetChanged(int value)
    {
        if (_reloading) return;
        Config.Preference.Theme.ThemeHueOffset = Math.Clamp(value, 0, 100);
        ThemeService.ApplyColorResources();
    }

    partial void OnThemeLightOffsetChanged(int value)
    {
        if (_reloading) return;
        Config.Preference.Theme.ThemeLightOffset = Math.Clamp(value, 0, 100);
        ThemeService.ApplyColorResources();
    }

    partial void OnThemeChromaOffsetChanged(int value)
    {
        if (_reloading) return;
        Config.Preference.Theme.ThemeChromaOffset = Math.Clamp(value, 0, 100);
        ThemeService.ApplyColorResources();
    }

    partial void OnBackgroundOpacityChanged(int value)
    {
        if (!_reloading) Config.Preference.Background.WallpaperOpacity = value;
    }

    partial void OnBackgroundBlurChanged(int value)
    {
        if (!_reloading) Config.Preference.Background.WallpaperBlurRadius = value;
    }
    
    partial void OnBlurRadiusChanged(int value)
    {
        if (!_reloading) Config.Preference.Blur.Radius = value;
    }

    partial void OnMusicVolumeChanged(int value)
    {
        if (!_reloading) Config.Preference.Music.Volume = value;
    }

    /// <summary>内置主题数量（不含自定义主题）。</summary>
    public int BuiltinThemeCount { get; set; } = 4;

    public void Reload(int themeColorCount = 4)
    {
        _reloading = true;
        try
        {
            var theme = Config.Preference.Theme;
            var builtinCount = Math.Max(1, Math.Min(themeColorCount, BuiltinThemeCount));
            var colorMax = builtinCount - 1;
            LauncherOpacity = theme.WindowOpacity;
            UiScalePercent = Config.Preference.UiScalePercent;
            ThemeHueOffset = theme.ThemeHueOffset;
            ThemeLightOffset = theme.ThemeLightOffset;
            ThemeChromaOffset = theme.ThemeChromaOffset;
            DarkModeSelectedIndex = Math.Clamp((int)theme.ColorMode, 0, 2);
            LightColorSelectedIndex = Math.Clamp(
                ThemePresetCatalog.IndexOf(theme.LightColor, Basics.IsAprilFool), 0, colorMax);
            DarkColorSelectedIndex = Math.Clamp(
                ThemePresetCatalog.IndexOf(theme.DarkColor, Basics.IsAprilFool), 0, colorMax);
            
            BlurRadius = Config.Preference.Blur.Radius;

            BackgroundOpacity = Config.Preference.Background.WallpaperOpacity;
            BackgroundBlur = Config.Preference.Background.WallpaperBlurRadius;
            BackgroundSuitSelectedIndex = Math.Clamp(
                Config.Preference.Background.WallpaperSuitMode,
                0,
                8);
            LogoText = Config.Preference.WindowTitleCustomText;
            CustomNetText = Config.Preference.Homepage.CustomUrl;
            CustomPresetSelectedIndex = Math.Clamp(
                Config.Preference.Homepage.SelectedPreset,
                0,
                15);

            MusicVolume = Config.Preference.Music.Volume;
        }
        finally
        {
            _reloading = false;
        }
    }

    public void ShowLauncherHint()
    {
        LauncherHideVisible = true;
    }

    public void ApplyBackgroundState(bool show, int count)
    {
        BackgroundOpacityVisible = show;
        BackgroundBlurVisible = show;
        BackgroundSuitVisible = show;
        BackgroundClearVisible = show;
        _hasBackground = show;
        _backgroundCount = count;
        OnPropertyChanged(nameof(BackgroundTitle));
    }

    public void ApplyMusicState(bool hasMusic, int count)
    {
        MusicVolumeVisible = hasMusic;
        MusicDetailVisible = hasMusic;
        MusicClearVisible = hasMusic;
        _hasMusic = hasMusic;
        _musicCount = count;
        OnPropertyChanged(nameof(MusicTitle));
    }

    public void ApplyFeatureHideState(bool forceShow, bool functionHidden)
    {
        _forceShowFeatureHide = forceShow;
        FeatureHideVisible = forceShow || !functionHidden;
        OnPropertyChanged(nameof(FeatureHideTitle));
    }

    public async Task<bool> ConfirmBackgroundClearAsync()
    {
        return (await Dialog.ShowAsync(
            new TextDialogRequest
            {
                Title = Lang.Text("Common.Dialog.Warning"),
                Content = Lang.Text("Setup.Ui.Background.Clear.Confirm.Message"),
                Buttons = DialogButtons.OkCancel,
                IsWarn = true
            })).IsConfirmed;
    }

    public async Task<bool> ConfirmMusicClearAsync()
    {
        return (await Dialog.ShowAsync(
            new TextDialogRequest
            {
                Title = Lang.Text("Common.Dialog.Warning"),
                Content = Lang.Text("Setup.Ui.Music.Clear.Confirm.Message"),
                Buttons = DialogButtons.OkCancel,
                IsWarn = true
            })).IsConfirmed;
    }

    /// <summary>统计目录中的背景图片数量；只统计图片扩展名。</summary>
    public static int CountContentFiles(string directory)
    {
        if (!Directory.Exists(directory)) return 0;
        try
        {
            string[] extensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif"];
            return Directory
                .EnumerateFiles(directory)
                .Count(file => extensions.Contains(
                    Path.GetExtension(file),
                    StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return 0;
        }
    }

    public static object FormatMusicVolumeHint(object value)
    {
        return Lang.Number(Math.Ceiling(Convert.ToDouble(value) * 0.1d) / 100d, "P0");
    }

    public static object FormatLauncherOpacityHint(object value)
    {
        return Lang.Number(Math.Round(40 + Convert.ToDouble(value) * 0.1d) / 100d, "P0");
    }

    public static object FormatBackgroundOpacityHint(object value)
    {
        return Lang.Number(Math.Round(Convert.ToDouble(value) * 0.1d) / 100d, "P0");
    }

    public static object FormatPixelHint(object value)
    {
        return Lang.Text("Setup.Ui.Slider.Pixel", Lang.Number(Convert.ToDouble(value), "N0"));
    }
}