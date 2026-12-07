using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PCL.Core.App;
using PCL.Core.App.Configuration;
using PCL.Core.App.Localization;
using PCL.Core.App.Tools;
using PCL.Core.Media;
using PCL.Core.Platform;
using PCL.Core.UI;
using PCL.Core.UI.Background;
using PCL.Core.UI.Dialogs;
using PCL.Core.UI.Hints;
using PCL.Core.UI.Theme;
using PCL.Core.Utils.Validate;
using PCL.Navigation;
using PCL.UI.Controls;
using PCL.UI.Controls.Common;
using PCL.Views.Pages.Launch;
using PCL.Views.Shell;

namespace PCL.Views.Pages.Setup;

/// <summary>
/// 外观设置页：窗口透明度、深浅色模式、配色主题、字体、标题栏类型、背景、背景音乐、自定义主页与功能隐藏。 状态与配置写入由
/// <see cref="PageSetupUIViewModel" /> 承担；页面负责动态控件构建、文件选择与标题栏刷新。
/// </summary>
public partial class PageSetupUI : MyPageRight, ISetupResetPage
{
    private static IReadOnlyList<ThemePresetInfo> ThemePresets =>
        ThemePresetCatalog.Visible(Basics.IsAprilFool);

    private readonly BackgroundFfmpegSettings _FfmpegSettings;
    private readonly List<MyCheckBox> _hideChecks = [];
    private List<ColorTheme> _builtinThemes = [];
    private List<CustomThemeInfo> _customThemes = [];
    private readonly MyRadioBox[] _homepageRadios;
    private readonly MyRadioBox[] _logoTypeRadios;
    private readonly MyRadioBox[] _macTitleBarStyleRadios;
    private int _backgroundStateGeneration;
    private bool _backgroundStateSubscribed;
    private bool _clearingBackground;
    private bool _loaded;
    private bool _reloading;
    private bool _selectingLogo;

    public PageSetupUI()
    {
        InitializeComponent();
        PanScroll = PanBack;
        DataContext = ViewModel;
        if (OperatingSystem.IsAndroid())
            TextFeatureHideDescription.Text = Lang.Text("Setup.Ui.FeatureHide.Description.Mobile");
        _FfmpegSettings = this.TryFindResource(
                "BackgroundFfmpegSettings",
                out var ffmpegSettingsResource)
            && ffmpegSettingsResource is BackgroundFfmpegSettings ffmpegSettings
                ? ffmpegSettings
                : throw new InvalidOperationException(
                    "BackgroundFfmpegSettings resource is missing.");
        _FfmpegSettings.StatusThemeChanged += OnFfmpegStatusThemeChanged;
        OnFfmpegStatusThemeChanged(_FfmpegSettings.FfmpegStatusTheme);

        _logoTypeRadios = [RadioLogoType0, RadioLogoType1, RadioLogoType2, RadioLogoType3];
        _homepageRadios = [RadioCustomType0, RadioCustomType3, RadioCustomType1, RadioCustomType2];
        _macTitleBarStyleRadios = [RadioMacTitleBarStyle0, RadioMacTitleBarStyle1];

        SliderLauncherOpacity.getHintText =
            new Func<object, object>(PageSetupUIViewModel.FormatLauncherOpacityHint);
        if (OperatingSystem.IsAndroid())
        {
            PanLauncherOpacity.IsVisible = false;
            CheckLockWindowSize.IsVisible = false;
            PanelBlur.IsVisible = false;
        }
        SliderUiScale.getHintText =
            new Func<object, object>(value => $"{Convert.ToInt32(value) + 80}%");
        SliderBackgroundOpacity.getHintText =
            new Func<object, object>(PageSetupUIViewModel.FormatBackgroundOpacityHint);
        SliderBackgroundBlur.getHintText =
            new Func<object, object>(PageSetupUIViewModel.FormatPixelHint);
        SliderBlurValue.getHintText =
            new Func<object, object>(PageSetupUIViewModel.FormatPixelHint);
        SliderMusicVolume.getHintText =
            new Func<object, object>(PageSetupUIViewModel.FormatMusicVolumeHint);

        TextCustomNet.ValidateRules.Add(
            new HttpValidator
            {
                AllowsNullOrEmpty = true
            });
        TextCustomNet.ValidatedTextChanged += (_, _) => WriteIfReady(() =>
        {
            Config.Preference.Homepage.CustomUrl = TextCustomNet.Text ?? string.Empty;
            ViewModel.CustomNetText = TextCustomNet.Text ?? string.Empty;
        });

        var supportsTitleBarStyle = ApplicationRuntime.Current.Platform.Capabilities
            .SupportsTitleBarStyleSelection;
        foreach (var radio in _macTitleBarStyleRadios)
            radio.IsEnabled = supportsTitleBarStyle;
        if (!supportsTitleBarStyle)
        {
            LabMacTitleBarStyle.Bind(
                TextBlock.ForegroundProperty,
                new DynamicResourceExtension(InputTheme.DisabledTextKey));
            PanMacTitleBarStyle.SetLocalizedValue(
                ToolTip.TipProperty,
                "Setup.Ui.Logo.MacTitleBarStyle.OnlyMacOS");
        }

        foreach (var (index, radio) in _macTitleBarStyleRadios.Index())
            radio.Check += (_, _) => WriteIfReady(() =>
            {
                if (!radio.Checked) return;
                Config.Preference.MacTitleBarStyle = index;
                _RefreshLogoTypeLock();
            });
        CheckLockWindowSize.Change += (_, _) => WriteIfReady(() =>
            Config.Preference.LockWindowSize = CheckLockWindowSize.Checked == true);
        CheckShowLaunchingHint.Change += (_, _) => WriteIfReady(() =>
            Config.Preference.ShowLaunchingHint = CheckShowLaunchingHint.Checked == true);
        CheckBackgroundColorful.Change += (_, _) => WriteIfReady(() =>
            Config.Preference.Background.BackgroundColorful =
                CheckBackgroundColorful.Checked == true);
        CheckLogoLeft.Change += (_, _) => WriteIfReady(() =>
            Config.Preference.TopBarLeftAlign = CheckLogoLeft.Checked == true);
        CheckBlur.Change += (_, _) => WriteIfReady(() =>
        {
            Config.Preference.Blur.IsEnabled = CheckBlur.Checked == true;
            PanBlurValue.IsVisible = CheckBlur.Checked == true;
        });

        CheckMusicRandom.Change += (_, _) => WriteIfReady(() =>
            Config.Preference.Music.ShufflePlayback = CheckMusicRandom.Checked == true);
        CheckMusicAuto.Change += (_, _) => WriteIfReady(() =>
            Config.Preference.Music.StartOnStartup = CheckMusicAuto.Checked == true);
        CheckMusicStart.Change += (_, _) => WriteIfReady(() =>
        {
            Config.Preference.Music.StartInGame = CheckMusicStart.Checked == true;
            if (CheckMusicStart.Checked == true && CheckMusicStop.Checked == true)
                CheckMusicStop.Checked = false;
        });
        CheckMusicStop.Change += (_, _) => WriteIfReady(() =>
        {
            Config.Preference.Music.StopInGame = CheckMusicStop.Checked == true;
            if (CheckMusicStop.Checked == true && CheckMusicStart.Checked == true)
                CheckMusicStart.Checked = false;
        });
        CheckMusicSMTC.Change += (_, _) => WriteIfReady(() =>
            Config.Preference.Music.EnableSMTC = CheckMusicSMTC.Checked == true);

        foreach (var (index, radio) in _logoTypeRadios.Index())
            radio.Check += (_, _) => WriteIfReady(() =>
            {
                if (!radio.Checked) return;
                Config.Preference.WindowTitleType = (LauncherTitleType)index;
                RefreshLogoPanels();
                RefreshTitleBar();
            });

        foreach (var (index, radio) in _homepageRadios.Index())
        {
            var type = index switch
            {
                0 => 0,
                1 => 3,
                2 => 1,
                _ => 2
            };
            radio.Check += (_, _) => WriteIfReady(() =>
            {
                if (!radio.Checked) return;
                Config.Preference.Homepage.Type = type;
                RefreshHomepagePanels();
            });
        }

        ComboUiFont.SelectionChanged += (_, _) =>
            WriteIfReady(() => Config.Preference.Font = ComboUiFont.SelectedFontTag);
        ComboUiMotdFont.SelectionChanged += (_, _) =>
            WriteIfReady(() => Config.Preference.MotdFont = ComboUiMotdFont.SelectedFontTag);

        BtnLogoChange.Click += (_, _) => OnChangeLogo();
        BtnLogoDelete.Click += (_, _) => OnDeleteLogo();
        BtnBackgroundOpen.Click += (_, _) => OpenBackgroundFolder();
        BtnBackgroundRefresh.Click += async (_, _) => await RefreshBackgroundAsync();
        BtnBackgroundClear.Click += async (_, _) => await ClearBackgroundAsync();
        BtnMusicOpen.Click += (_, _) => OpenFolder(MusicFolder);
        BtnMusicRefresh.Click += (_, _) =>
        {
            if (MediaService.Current is not { IsMusicAvailable: true } media)
            {
                HintService.Show(Hints.Error(Lang.Text("Music.Error.OperationFailed")));
                RefreshMusicState();
                return;
            }

            media.RefreshMusic(true);
            RefreshMusicState();
        };
        BtnMusicClear.Click += async (_, _) => await ClearMusicAsync();
        BtnCustomRefresh.Click += (_, _) =>
        {
            PageLaunchRight.Current?.ForceRefresh();
            HintService.Show(Hints.Success(Lang.Text("Setup.Ui.Homepage.Refresh.Success")));
        };
        BtnCustomTutorial.Click += (_, _) =>
            Basics.OpenPath("https://docs.pclc.cc/ce/customization/xaml-format");

        BuildHideGrid();
        BuildThemeColorItems();
        ComboLightColor.SelectionChanged += (_, _) => OnThemeSelectionChanged(true);
        ComboDarkColor.SelectionChanged += (_, _) => OnThemeSelectionChanged(false);
        BtnThemeAdd.Click += async (_, _) => await ShowThemeEditorAsync(null);

        HiddenFeatureState.Changed += OnHiddenFeatureStateChanged;

        Loaded += (_, _) =>
        {
            if (_loaded) return;
            _loaded = true;
            Reload();
            ViewModel.ShowLauncherHint();
        };
        Loaded += (_, _) => SubscribeBackgroundState();
        Unloaded += (_, _) => UnsubscribeBackgroundState();
    }

    public PageSetupUIViewModel ViewModel { get; } = new();

    public void Reset()
    {
        try
        {
            Config.Preference.Reset();
            Reload();
            HiddenFeatureState.Notify();
            HintService.Show(Hints.Success(Lang.Text("Setup.Ui.Initialized"), false));
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(
                ex,
                Lang.Text("Setup.Ui.Error.InitFailed"),
                LauncherLogLevel.Msgbox,
                userSummary: Lang.Text("Setup.Ui.Error.InitFailed"));
        }
    }

    private void SubscribeBackgroundState()
    {
        if (_backgroundStateSubscribed) return;
        _backgroundStateSubscribed = true;
        BackgroundHost.StateChanged += OnBackgroundStateChanged;
    }

    private void UnsubscribeBackgroundState()
    {
        if (!_backgroundStateSubscribed) return;
        _backgroundStateSubscribed = false;
        BackgroundHost.StateChanged -= OnBackgroundStateChanged;
    }

    private void OnBackgroundStateChanged()
    {
        _ = RefreshBackgroundStateAsync();
    }

    public override void OnNavigatedTo(PageParameter? parameter)
    {
        PanBack.ScrollToHome();
        if (_loaded) Reload();
        _ = RefreshBackgroundStateAsync();
        RefreshMusicState();
    }

    public override void OnNavigatedFrom()
    {
    }

    public void Reload()
    {
        _reloading = true;
        try
        {
            BuildThemeColorItems();
            ViewModel.BuiltinThemeCount = _builtinThemes.Count;
            ViewModel.Reload(Math.Max(1, _builtinThemes.Count));
            SelectThemeCombo(
                ComboLightColor,
                Config.Preference.Theme.LightColor,
                Config.Preference.Theme.LightCustomTheme);
            SelectThemeCombo(
                ComboDarkColor,
                Config.Preference.Theme.DarkColor,
                Config.Preference.Theme.DarkCustomTheme);
            RefreshComboContextMenus();
            _macTitleBarStyleRadios[Math.Clamp(Config.Preference.MacTitleBarStyle, 0, 1)].SetChecked(true, false);
            CheckLockWindowSize.Checked = Config.Preference.LockWindowSize;
            CheckShowLaunchingHint.Checked = Config.Preference.ShowLaunchingHint;
            
            CheckBlur.Checked = Config.Preference.Blur.IsEnabled;
            PanBlurValue.IsVisible = Config.Preference.Blur.IsEnabled;

            ComboUiFont.SelectedFontTag = Config.Preference.Font;
            ComboUiMotdFont.SelectedFontTag = Config.Preference.MotdFont;

            CheckBackgroundColorful.Checked = Config.Preference.Background.BackgroundColorful;

            CheckLogoLeft.Checked = Config.Preference.TopBarLeftAlign;
            _RefreshLogoTypeLock();

            CheckMusicRandom.Checked = Config.Preference.Music.ShufflePlayback;
            CheckMusicAuto.Checked = Config.Preference.Music.StartOnStartup;
            CheckMusicStart.Checked = Config.Preference.Music.StartInGame;
            CheckMusicStop.Checked = Config.Preference.Music.StopInGame;
            CheckMusicSMTC.Checked = Config.Preference.Music.EnableSMTC;

            var homepageType = Math.Clamp(Config.Preference.Homepage.Type, 0, 3);
            var homepageIndex = homepageType switch
            {
                0 => 0,
                3 => 1,
                1 => 2,
                _ => 3
            };
            _homepageRadios[homepageIndex].SetChecked(true, false);
            TextCustomNet.Text = Config.Preference.Homepage.CustomUrl;
            RefreshHomepagePanels();

            RefreshFeatureHideState();
            ReloadHideChecks();
        }
        finally
        {
            _reloading = false;
        }

        _ = RefreshBackgroundStateAsync();
        RefreshMusicState();
    }

    private void WriteIfReady(Action action)
    {
        if (_reloading) return;
        try
        {
            action();
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, Lang.Text("Setup.Ui.Error.LoadFailed"));
        }
    }

    #region 主题色

    private void BuildThemeColorItems()
    {
        var presets = ThemePresets;
        _builtinThemes = presets.Select(preset => preset.Value).ToList();
        _customThemes = CustomThemeStore.Load(Config.Preference.Theme.CustomThemes);
        var customPrefix = Lang.Text("Setup.Ui.Theme.Custom");

        foreach (var combo in new[] { ComboLightColor, ComboDarkColor })
        {
            combo.Items.Clear();
            foreach (var preset in presets)
            {
                var item = new MyComboBoxItem { Tag = preset.Value };
                item.SetLocalizedValue(ContentControl.ContentProperty, preset.NameKey);
                combo.Items.Add(item);
            }

            foreach (var custom in _customThemes)
            {
                var item = new MyComboBoxItem
                {
                    Tag = custom,
                    Content = $"{customPrefix} · {custom.Name}"
                };
                item.ContextMenu = BuildCustomThemeMenu(custom);
                ContextMenuHelper.Attach(item, () => item.ContextMenu);
                AttachCustomThemeLongPress(item, custom, combo);
                combo.Items.Add(item);
            }
        }
    }

    /// <summary>
    ///     Android 的长按菜单由 LongPressContextMenu 通过 ContextMenu 属性触发，
    ///     因此这里按当前选中项动态挂载；没有选中自定义主题时清空。
    /// </summary>
    private void RefreshComboContextMenus()
    {
        ComboLightColor.ContextMenu = BuildSelectedCustomThemeMenu(ComboLightColor);
        ComboDarkColor.ContextMenu = BuildSelectedCustomThemeMenu(ComboDarkColor);
    }

    private ContextMenu? BuildSelectedCustomThemeMenu(MyComboBox combo)
    {
        var index = combo.SelectedIndex - _builtinThemes.Count;
        return index >= 0 && index < _customThemes.Count
            ? BuildCustomThemeMenu(_customThemes[index])
            : null;
    }

    private ContextMenu BuildCustomThemeMenu(CustomThemeInfo custom)
    {
        var edit = new MyMenuItem
        {
            Header = Lang.Text("Setup.Ui.Theme.Custom.Edit"),
            SvgIcon = "lucide/pencil"
        };
        edit.Click += async (_, _) => await ShowThemeEditorAsync(custom);

        var delete = new MyMenuItem
        {
            Header = Lang.Text("Setup.Ui.Theme.Custom.Delete"),
            SvgIcon = "lucide/trash-2"
        };
        delete.Click += async (_, _) => await DeleteCustomThemeAsync(custom);

        return new ContextMenu
        {
            ItemsSource = new List<MyMenuItem> { edit, delete }
        };
    }

    private void SelectThemeCombo(MyComboBox combo, ColorTheme theme, string customName)
    {
        var index = _builtinThemes.IndexOf(theme);
        if (index < 0) index = 0;
        if (!string.IsNullOrWhiteSpace(customName))
        {
            var customIndex = _customThemes.FindIndex(custom => custom.Name == customName);
            if (customIndex >= 0) index = _builtinThemes.Count + customIndex;
        }

        combo.SelectedIndex = index;
    }

    private void OnThemeSelectionChanged(bool light)
    {
        if (_reloading) return;
        var combo = light ? ComboLightColor : ComboDarkColor;
        var index = combo.SelectedIndex;
        if (index < 0) return;

        var theme = Config.Preference.Theme;
        if (index < _builtinThemes.Count)
        {
            theme.ThemeHueOffset = 50;
            theme.ThemeLightOffset = 50;
            theme.ThemeChromaOffset = 50;
            ViewModel.ThemeHueOffset = 50;
            ViewModel.ThemeLightOffset = 50;
            ViewModel.ThemeChromaOffset = 50;
            if (light)
            {
                theme.LightColor = _builtinThemes[index];
                theme.LightCustomTheme = "";
            }
            else
            {
                theme.DarkColor = _builtinThemes[index];
                theme.DarkCustomTheme = "";
            }

            RefreshComboContextMenus();
            ThemeService.RefreshTheme();
            return;
        }

        var customIndex = index - _builtinThemes.Count;
        if (customIndex >= _customThemes.Count) return;
        ApplyCustomTheme(_customThemes[customIndex], light);
    }

    private void ApplyCustomTheme(CustomThemeInfo custom, bool light)
    {
        var theme = Config.Preference.Theme;
        theme.ThemeHueOffset = Math.Clamp(custom.Hue, 0, 100);
        theme.ThemeLightOffset = Math.Clamp(custom.Light, 0, 100);
        theme.ThemeChromaOffset = Math.Clamp(custom.Chroma, 0, 100);
        if (light) theme.LightCustomTheme = custom.Name;
        else theme.DarkCustomTheme = custom.Name;

        ViewModel.ThemeHueOffset = theme.ThemeHueOffset;
        ViewModel.ThemeLightOffset = theme.ThemeLightOffset;
        ViewModel.ThemeChromaOffset = theme.ThemeChromaOffset;
        RefreshComboContextMenus();
        ThemeService.RefreshTheme();
    }

    private async Task ShowThemeEditorAsync(CustomThemeInfo? existing)
    {
        CloseThemeDropdowns();
        var originalHue = Config.Preference.Theme.ThemeHueOffset;
        var originalLight = Config.Preference.Theme.ThemeLightOffset;
        var originalChroma = Config.Preference.Theme.ThemeChromaOffset;

        var nameBox = new MyTextBox
        {
            Text = existing?.Name ?? "",
            HintText = Lang.Text("Setup.Ui.Theme.Editor.NameHint"),
            MaxLength = 32
        };
        var hueSlider = CreateThemeValueSlider(existing?.Hue ?? ViewModel.ThemeHueOffset);
        var lightSlider = CreateThemeValueSlider(existing?.Light ?? ViewModel.ThemeLightOffset);
        var chromaSlider = CreateThemeValueSlider(existing?.Chroma ?? ViewModel.ThemeChromaOffset);

        // 编辑已有主题时先按它的数值预览；拖动滑块也实时预览，取消时还原。
        if (existing is not null) SetPreviewOffsets(existing.Hue, existing.Light, existing.Chroma);
        hueSlider.Change += (_, _) => SetPreviewOffsets(hueSlider.Value, lightSlider.Value, chromaSlider.Value);
        lightSlider.Change += (_, _) => SetPreviewOffsets(hueSlider.Value, lightSlider.Value, chromaSlider.Value);
        chromaSlider.Change += (_, _) => SetPreviewOffsets(hueSlider.Value, lightSlider.Value, chromaSlider.Value);

        var panel = new StackPanel
        {
            Spacing = 7,
            MaxWidth = 440,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 2, 0, 2)
        };
        panel.Children.Add(new TextBlock { Text = Lang.Text("Setup.Ui.Theme.Editor.Name") });
        panel.Children.Add(nameBox);
        panel.Children.Add(CreateThemeSliderRow("Setup.Ui.Theme.Tweak.Hue", hueSlider));
        panel.Children.Add(CreateThemeSliderRow("Setup.Ui.Theme.Tweak.Light", lightSlider));
        panel.Children.Add(CreateThemeSliderRow("Setup.Ui.Theme.Tweak.Chroma", chromaSlider));

        var result = await DialogService.Instance.ShowAsync(
            new PCL.UI.Dialogs.ContentDialogRequest
            {
                Title = Lang.Text(
                    existing is null
                        ? "Setup.Ui.Theme.Editor.Title"
                        : "Setup.Ui.Theme.Editor.EditTitle"),
                ContentFactory = () => panel,
                Buttons = DialogButtons.From(
                    DialogButton.Create(Lang.Text("Setup.Ui.Theme.Editor.Save")),
                    DialogButton.Create(Lang.Text("Common.Action.Cancel"))),
                HighLight = false
            });
        if (result.Button != 1)
        {
            SetPreviewOffsets(originalHue, originalLight, originalChroma);
            ViewModel.ThemeHueOffset = originalHue;
            ViewModel.ThemeLightOffset = originalLight;
            ViewModel.ThemeChromaOffset = originalChroma;
            ThemeService.RefreshTheme();
            return;
        }

        var name = nameBox.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(name))
        {
            SetPreviewOffsets(originalHue, originalLight, originalChroma);
            HintService.Show(Hints.Error(Lang.Text("Setup.Ui.Theme.Editor.NameEmpty")));
            return;
        }

        if (_customThemes.Any(custom => custom.Name == name && custom.Name != existing?.Name))
        {
            SetPreviewOffsets(originalHue, originalLight, originalChroma);
            HintService.Show(Hints.Error(Lang.Text("Setup.Ui.Theme.Editor.NameExists")));
            return;
        }

        var info = new CustomThemeInfo(name, hueSlider.Value, lightSlider.Value, chromaSlider.Value);
        var theme = Config.Preference.Theme;
        if (existing is not null)
        {
            var index = _customThemes.FindIndex(custom => custom.Name == existing.Name);
            if (index >= 0) _customThemes[index] = info;
            else _customThemes.Add(info);
            if (theme.LightCustomTheme == existing.Name) theme.LightCustomTheme = name;
            if (theme.DarkCustomTheme == existing.Name) theme.DarkCustomTheme = name;
        }
        else
        {
            var index = _customThemes.FindIndex(custom => custom.Name == name);
            if (index >= 0) _customThemes[index] = info;
            else _customThemes.Add(info);
        }

        theme.CustomThemes = CustomThemeStore.Save(_customThemes);
        if (ThemeService.IsDarkMode) theme.DarkCustomTheme = name;
        else theme.LightCustomTheme = name;

        BuildThemeColorItems();
        Reload();
        ApplyCustomTheme(info, !ThemeService.IsDarkMode);
        HintService.Show(Hints.Success(Lang.Text("Setup.Ui.Theme.Editor.Saved")));
    }

    private async Task DeleteCustomThemeAsync(CustomThemeInfo custom)
    {
        CloseThemeDropdowns();
        var result = await DialogService.Instance.ShowAsync(
            new TextDialogRequest
            {
                Title = Lang.Text("Setup.Ui.Theme.Delete.Title"),
                Content = Lang.Text("Setup.Ui.Theme.Delete.Message", custom.Name),
                Buttons = DialogButtons.From(
                    DialogButton.Create(Lang.Text("Setup.Ui.Theme.Delete.Button")),
                    DialogButton.Create(Lang.Text("Common.Action.Cancel"))),
                IsWarn = true
            });
        if (result.Button != 1) return;

        _customThemes.RemoveAll(item => item.Name == custom.Name);
        var theme = Config.Preference.Theme;
        theme.CustomThemes = CustomThemeStore.Save(_customThemes);
        if (theme.LightCustomTheme == custom.Name) theme.LightCustomTheme = "";
        if (theme.DarkCustomTheme == custom.Name) theme.DarkCustomTheme = "";

        BuildThemeColorItems();
        Reload();
        ThemeService.RefreshTheme();
        HintService.Show(Hints.Success(Lang.Text("Setup.Ui.Theme.Deleted")));
    }

    private void CloseThemeDropdowns()
    {
        ComboLightColor.IsDropDownOpen = false;
        ComboDarkColor.IsDropDownOpen = false;
    }

    private void SetPreviewOffsets(int hue, int light, int chroma)
    {
        var theme = Config.Preference.Theme;
        theme.ThemeHueOffset = Math.Clamp(hue, 0, 100);
        theme.ThemeLightOffset = Math.Clamp(light, 0, 100);
        theme.ThemeChromaOffset = Math.Clamp(chroma, 0, 100);
        ThemeService.RefreshTheme();
    }

    /// <summary>
    ///     下拉项在 Popup 独立窗口里，页面的长按辅助收不到事件，
    ///     这里直接在项上做长按检测：达标后收起下拉并在下拉框上打开菜单。
    /// </summary>
    private void AttachCustomThemeLongPress(MyComboBoxItem item, CustomThemeInfo custom, MyComboBox combo)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        var origin = new Point();
        var pressed = false;
        var fired = false;

        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!pressed || fired) return;
            fired = true;
            combo.IsDropDownOpen = false;
            var menu = BuildCustomThemeMenu(custom);
            Dispatcher.UIThread.Post(() => menu.Open(combo));
        };

        item.AddHandler(
            InputElement.PointerPressedEvent,
            (_, e) =>
            {
                if (!e.GetCurrentPoint(item).Properties.IsLeftButtonPressed) return;
                pressed = true;
                fired = false;
                origin = e.GetPosition(item);
                timer.Start();
            },
            RoutingStrategies.Tunnel,
            true);

        item.AddHandler(
            InputElement.PointerMovedEvent,
            (_, e) =>
            {
                if (!pressed || fired) return;
                var delta = e.GetPosition(item) - origin;
                if (Math.Abs(delta.X) > 12d || Math.Abs(delta.Y) > 12d)
                {
                    pressed = false;
                    timer.Stop();
                }
            },
            RoutingStrategies.Tunnel,
            true);

        item.AddHandler(
            InputElement.PointerReleasedEvent,
            (_, e) =>
            {
                timer.Stop();
                pressed = false;
                if (!fired) return;
                fired = false;
                e.Handled = true;
            },
            RoutingStrategies.Tunnel,
            true);
    }

    private static MySlider CreateThemeValueSlider(int value)
    {
        return new MySlider
        {
            MaxValue = 100,
            ValueByKey = 10,
            Value = Math.Clamp(value, 0, 100),
            AllowInDialog = true
        };
    }

    private Grid CreateThemeSliderRow(string labelKey, MySlider slider)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*")
        };
        grid.Children.Add(new TextBlock
        {
            Text = Lang.Text(labelKey),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 20, 0)
        });
        slider.HorizontalAlignment = HorizontalAlignment.Stretch;
        grid.Children.Add(slider);
        Grid.SetColumn(slider, 1);
        return grid;
    }

    #endregion

    #region 标题栏与主页

    private void RefreshLogoPanels()
    {
        var type = _IsLogoTypeLocked() ? LauncherTitleType.None : Config.Preference.WindowTitleType;
        CheckLogoLeft.IsVisible = type == LauncherTitleType.None;
        PanLogoText.IsVisible = type == LauncherTitleType.Text;
        PanLogoChange.IsVisible = type == LauncherTitleType.Image;
    }

    private static bool _IsLogoTypeLocked()
    {
        return ApplicationRuntime.Current.Platform.Capabilities.SupportsTitleBarStyleSelection
            && Config.Preference.MacTitleBarStyle >= 1;
    }

    private void _RefreshLogoTypeLock()
    {
        var locked = _IsLogoTypeLocked();
        var type = locked ? 0 : (int)Config.Preference.WindowTitleType;
        var reloading = _reloading;
        _reloading = true;
        try
        {
            if (type >= 0 && type < _logoTypeRadios.Length)
                _logoTypeRadios[type].SetChecked(true, false);
        }
        finally
        {
            _reloading = reloading;
        }

        foreach (var radio in _logoTypeRadios)
            radio.IsEnabled = !locked;
        RefreshLogoPanels();
    }

    private void RefreshHomepagePanels()
    {
        var type = Config.Preference.Homepage.Type;
        PanCustomLocal.IsVisible = type == 1;
        PanCustomNet.IsVisible = type == 2;
        PanCustomPreset.IsVisible = type == 3;

        HintCustomMigrationWarn.IsVisible = type != 0;
        var showHint = type is 1 or 2;
        HintCustom.IsVisible = showHint;
        HintCustomWarn.IsVisible = showHint && !States.Hint.UntrustedHomepage;
        if (showHint)
        {
            HintCustom.SetLocalizedValue(
                MyHint.TextProperty,
                type == 1
                    ? "Setup.Ui.Homepage.LocalFile.Hint"
                    : "Setup.Ui.Homepage.NetUpdate.Hint");
            CustomEventService.SetEventType(
                HintCustom,
                type == 2 ? EventType.OpenUrl : EventType.None);
            CustomEventService.SetEventData(
                HintCustom,
                type == 2
                    ? "https://github.com/PCL-Community/PCL-CE/discussions"
                    : "");
        }

        CardCustom.TriggerForceResize();
    }

    private static void RefreshTitleBar()
    {
        var window = Application.Current?.ApplicationLifetime is
            IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null;
        var titleBar = window?.GetVisualDescendants().OfType<TitleBar>().FirstOrDefault();
        if (titleBar is null) return;
        titleBar.RefreshTitleAppearance();
        if (Config.Preference.WindowTitleType == LauncherTitleType.Image
            && titleBar.FindControl<MyImage>("ImageTitleLogo") is { } image)
        {
            image.Source = null;
            image.Source = LogoPath;
        }
    }

    #endregion

    #region 背景

    private static string BackgroundFolder => Path.Combine(Paths.Data, "Pictures");

    private async Task RefreshBackgroundStateAsync()
    {
        var generation = Interlocked.Increment(ref _backgroundStateGeneration);
        try
        {
            var count = await Task.Run(() =>
                BackgroundContent.Count(BackgroundFolder));
            if (generation != Volatile.Read(ref _backgroundStateGeneration)) return;

            var show = count > 0;
            ViewModel.ApplyBackgroundState(show, count);

            var paused = BackgroundHost.Current?.IsGaming == true
                && Config.Preference.Background.AutoPauseVideo;
            BtnBackgroundRefresh.IsEnabled = !paused && !_clearingBackground;
            BtnBackgroundRefresh.SetLocalizedValue(
                ToolTip.TipProperty,
                paused
                    ? "Setup.Ui.Background.PauseVideo.ToolTip"
                    : "Setup.Ui.Background.Refresh.ToolTip");
            ToolTip.SetShowOnDisabled(BtnBackgroundRefresh, true);
        }
        catch (Exception ex)
        {
            if (generation != Volatile.Read(ref _backgroundStateGeneration)) return;
            LauncherCommon.Log(ex, "刷新背景状态失败");
        }
    }

    private async Task RefreshBackgroundAsync()
    {
        try
        {
            var result = await BackgroundHost.RequestRefreshAsync();
            await RefreshBackgroundStateAsync();

            switch (result.Status)
            {
                case BackgroundRefreshStatus.Success:
                    HintService.Show(
                        Hints.Success(
                            Lang.Text(
                                "Setup.Ui.Background.Refresh.Success",
                                result.Path is null
                                    ? string.Empty
                                    : Path.GetFileName(result.Path)),
                            false));
                    break;

                case BackgroundRefreshStatus.NoContent:
                    HintService.Show(
                        Hints.Error(Lang.Text("Setup.Ui.Background.NoAvailableContent")));
                    break;

                case BackgroundRefreshStatus.FfmpegMissing:
                {
                    var probe = BackgroundHost.Current?.LastFfmpegProbe;
                    HintService.Show(
                        probe is { Availability: FfmpegAvailability.Invalid }
                            ? Hints.Error(
                                Lang.Text(
                                    "Setup.Ui.Background.Ffmpeg.Invalid",
                                    probe.Error ?? probe.ExecutablePath ?? string.Empty))
                            : Hints.Warning(Lang.Text("Setup.Ui.Background.Ffmpeg.NotFound")));
                    break;
                }

                case BackgroundRefreshStatus.Canceled:
                    break;

                default:
                    if (!string.IsNullOrWhiteSpace(result.Detail))
                        LauncherCommon.Log(
                            $"刷新背景内容失败：{result.Detail}",
                            LauncherLogLevel.Debug);
                    HintService.Show(
                        Hints.Error(Lang.Text("Setup.Ui.Background.Refresh.Failed")));
                    break;
            }
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(
                ex,
                "刷新背景内容失败",
                LauncherLogLevel.Feedback,
                userSummary: Lang.Text("Setup.Ui.Background.Refresh.Failed"));
        }
    }

    private void OnFfmpegStatusThemeChanged(BackgroundFfmpegStatusTheme theme)
    {
        HintBackgroundFfmpeg.Theme = theme switch
        {
            BackgroundFfmpegStatusTheme.Blue => MyHint.Themes.Blue,
            BackgroundFfmpegStatusTheme.Red => MyHint.Themes.Red,
            _ => MyHint.Themes.Yellow
        };
    }

    private static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Basics.OpenPath(folder);
    }

    private static void OpenBackgroundFolder()
    {
        OpenFolder(BackgroundFolder);
    }

    private async Task ClearBackgroundAsync()
    {
        ViewModel.BackgroundClearEnabled = false;
        _clearingBackground = true;
        BtnBackgroundRefresh.IsEnabled = false;
        try
        {
            if (!await ViewModel.ConfirmBackgroundClearAsync()) return;
            if (BackgroundHost.Current is { } background) await background.ClearAsync();
            await Task.Run(() =>
            {
                if (Directory.Exists(BackgroundFolder))
                    Directory.Delete(BackgroundFolder, true);
                Directory.CreateDirectory(BackgroundFolder);
            });
            await BackgroundHost.RequestRefreshAsync();
            await RefreshBackgroundStateAsync();
            HintService.Show(Hints.Success(Lang.Text("Setup.Ui.Background.Clear.Success")));
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(
                ex,
                "清空背景内容失败",
                LauncherLogLevel.Feedback,
                userSummary: Lang.Text("Setup.Ui.Error.OperationFailed"));
        }
        finally
        {
            ViewModel.BackgroundClearEnabled = true;
            _clearingBackground = false;
            BtnBackgroundRefresh.IsEnabled = true;
            await RefreshBackgroundStateAsync();
        }
    }

    #endregion

    #region 背景音乐

    private static string MusicFolder => Path.Combine(Paths.Data, "Musics");

    private void RefreshMusicState()
    {
        try
        {
            var service = MediaService.Current;
            var count = service?.MusicCount
                ?? PageSetupUIViewModel.CountContentFiles(MusicFolder);
            var hasMusic = count > 0;
            var musicAvailable = !hasMusic || service?.IsMusicAvailable == true;
            ViewModel.ApplyMusicState(hasMusic, count);
            BtnMusicRefresh.IsEnabled = musicAvailable;
            BtnMusicRefresh.SetLocalizedValue(
                ToolTip.TipProperty,
                musicAvailable
                    ? "Setup.Ui.Music.Refresh.ToolTip"
                    : "Tools.GameLink.Finish.Unavailable");
            ToolTip.SetShowOnDisabled(BtnMusicRefresh, true);
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, "刷新背景音乐状态失败");
        }
    }

    private async Task ClearMusicAsync()
    {
        ViewModel.MusicClearEnabled = false;
        try
        {
            if (!await ViewModel.ConfirmMusicClearAsync()) return;
            HintService.Show(Hints.Info(Lang.Text("Setup.Ui.Music.Deleting")));

            MediaService.Current?.ClearMusic();
            await Task.Run(() =>
            {
                if (Directory.Exists(MusicFolder))
                    Directory.Delete(MusicFolder, true);
                Directory.CreateDirectory(MusicFolder);
            });
            MediaService.Current?.RefreshMusic(false);
            RefreshMusicState();
            HintService.Show(Hints.Success(Lang.Text("Setup.Ui.Music.Delete.Success")));
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(
                ex,
                "清空背景音乐失败",
                LauncherLogLevel.Msgbox,
                userSummary: Lang.Text("Setup.Ui.Error.OperationFailed"));
        }
        finally
        {
            ViewModel.MusicClearEnabled = true;
        }
    }

    #endregion

    #region 标题栏图片

    private static string LogoPath => Path.Combine(Paths.Data, "Logo.png");

    private static async void OnChangeLogo()
    {
        var fileName = await SystemDialogs.SelectFileAsync(
            Lang.Text("Setup.Ui.ImageFile.Filter"),
            Lang.Text("Setup.Ui.ImageFile.SelectTitle"));
        if (string.IsNullOrEmpty(fileName)) return;
        try
        {
            File.Copy(fileName, LogoPath, true);
            RefreshTitleBar();
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(
                ex,
                "设置标题栏图片失败",
                LauncherLogLevel.Msgbox,
                userSummary: Lang.Text("Setup.Ui.Error.OperationFailed"));
        }
    }

    private async void RadioLogoType3_PreviewCheck(object? sender, RouteEventArgs e)
    {
        if (_selectingLogo || !e.raiseByMouse || AnimationService.IsSuspended) return;
        if (File.Exists(LogoPath))
        {
            RefreshTitleBar();
            return;
        }

        _selectingLogo = true;
        try
        {
            var fileName = await SystemDialogs.SelectFileAsync(
                Lang.Text("Setup.Ui.ImageFile.Filter"),
                Lang.Text("Setup.Ui.ImageFile.SelectTitle"));
            if (string.IsNullOrEmpty(fileName))
            {
                e.handled = true;
                return;
            }

            try
            {
                File.Copy(fileName, LogoPath, true);
                RefreshTitleBar();
            }
            catch (Exception ex)
            {
                LauncherCommon.Log(
                    ex,
                    "复制标题栏图片失败",
                    LauncherLogLevel.Msgbox,
                    userSummary: Lang.Text("Setup.Ui.Error.OperationFailed"));
                e.handled = true;
            }
        }
        finally
        {
            _selectingLogo = false;
        }
    }

    private void OnDeleteLogo()
    {
        try
        {
            if (File.Exists(LogoPath)) File.Delete(LogoPath);
            Config.Preference.WindowTitleType = LauncherTitleType.Default;
            RadioLogoType1.SetChecked(true, true);
            RefreshTitleBar();
            HintService.Show(Hints.Success(Lang.Text("Setup.Ui.Logo.Clear.Success")));
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(
                ex,
                "清空标题栏图片失败",
                LauncherLogLevel.Msgbox,
                userSummary: Lang.Text("Setup.Ui.Error.OperationFailed"));
        }
    }

    #endregion

    #region 功能隐藏

    private void OnHiddenFeatureStateChanged()
    {
        RefreshFeatureHideState();
    }

    private void RefreshFeatureHideState()
    {
        try
        {
            ViewModel.ApplyFeatureHideState(
                HiddenFeatureState.ForceShow,
                Config.Preference.Hide.FunctionHidden);
        }
        catch (Exception)
        {
            ViewModel.FeatureHideVisible = true;
        }
    }

    private void ReloadHideChecks()
    {
        foreach (var check in _hideChecks)
        {
            if (check.Tag is not string tag) continue;
            if (ConfigService.TryGetConfigItemNoType(tag, out var item)
                && item.GetValueNoType() is bool value)
                check.Checked = value;
        }
    }

    private void BuildHideGrid()
    {
        PanHidePanel.Children.Clear();
        _hideChecks.Clear();

        AddHideGroup(
            "Setup.Ui.FeatureHide.MainPage",
            true,
            [
                new HideCheckDefinition(
                    "UiHiddenPageDownload",
                    "Setup.Ui.FeatureHide.Item.Download"),
                new HideCheckDefinition("UiHiddenPageSetup", "Setup.Ui.FeatureHide.Item.Settings"),
                new HideCheckDefinition("UiHiddenPageLink", "Setup.Ui.FeatureHide.Item.Lobby"),
                new HideCheckDefinition("UiHiddenPageMore", "Setup.Ui.FeatureHide.Item.More")
            ]);

        AddHideGroup(
            "Setup.Ui.FeatureHide.SubSetup",
            false,
            [
                new HideCheckDefinition("UiHiddenSetupLaunch", "Setup.Ui.FeatureHide.Item.Launch"),
                new HideCheckDefinition("UiHiddenSetupJava", "Setup.Ui.FeatureHide.Item.Java"),
                new HideCheckDefinition(
                    "UiHiddenSetupGameManage",
                    "Setup.Ui.FeatureHide.Item.GameManage"),
                new HideCheckDefinition(
                    "UiHiddenSetupGameLink",
                    "Setup.Ui.FeatureHide.Item.GameLink"),
                new HideCheckDefinition("UiHiddenSetupUi", "Setup.Ui.FeatureHide.Item.Ui"),
                new HideCheckDefinition(
                    "UiHiddenSetupLauncherLanguage",
                    "Setup.Ui.FeatureHide.Item.Language"),
                new HideCheckDefinition(
                    "UiHiddenSetupLauncherMisc",
                    "Setup.Ui.FeatureHide.Item.Misc"),
                new HideCheckDefinition("UiHiddenSetupUpdate", "Setup.Ui.FeatureHide.Item.Update")
            ]);

        AddHideGroup(
            "Setup.Ui.FeatureHide.SubLink",
            false,
            [
                new HideCheckDefinition("UiHiddenToolsGameLink", "Setup.Ui.FeatureHide.Item.Lobby"),
                new HideCheckDefinition("UiHiddenLinkAstral", "Setup.Ui.FeatureHide.Item.Astral"),
                new HideCheckDefinition(
                    "UiHiddenLinkTerracotta",
                    "Setup.Ui.FeatureHide.Item.Terracotta"),
                new HideCheckDefinition("UiHiddenLinkDirect", "Setup.Ui.FeatureHide.Item.Direct")
            ]);

        AddHideGroup(
            "Setup.Ui.FeatureHide.SubMore",
            false,
            [
                new HideCheckDefinition("UiHiddenToolsTest", "Setup.Ui.FeatureHide.Item.Toolbox"),
                new HideCheckDefinition("UiHiddenMoreHelp", "Setup.Ui.FeatureHide.Item.Help"),
                new HideCheckDefinition("UiHiddenSetupAbout", "Setup.Ui.FeatureHide.Item.About"),
                new HideCheckDefinition(
                    "UiHiddenSetupFeedback",
                    "Setup.Ui.FeatureHide.Item.Feedback"),
                new HideCheckDefinition("UiHiddenSetupLog", "Setup.Ui.FeatureHide.Item.Log")
            ]);

        AddHideGroup(
            "Setup.Ui.FeatureHide.SubInstance",
            false,
            [
                new HideCheckDefinition("UiHiddenVersionEdit", "Setup.Ui.FeatureHide.Item.Edit"),
                new HideCheckDefinition(
                    "UiHiddenVersionExport",
                    "Setup.Ui.FeatureHide.Item.Export"),
                new HideCheckDefinition("UiHiddenVersionSave", "Setup.Ui.FeatureHide.Item.Save"),
                new HideCheckDefinition(
                    "UiHiddenVersionScreenshot",
                    "Setup.Ui.FeatureHide.Item.Screenshot"),
                new HideCheckDefinition("UiHiddenVersionMod", null, "Mod"),
                new HideCheckDefinition(
                    "UiHiddenVersionResourcePack",
                    "Setup.Ui.FeatureHide.Item.ResourcePack"),
                new HideCheckDefinition(
                    "UiHiddenVersionShader",
                    "Setup.Ui.FeatureHide.Item.Shader"),
                new HideCheckDefinition(
                    "UiHiddenVersionSchematic",
                    "Setup.Ui.FeatureHide.Item.Schematic"),
                new HideCheckDefinition("UiHiddenVersionServer", "Setup.Ui.FeatureHide.Item.Server")
            ]);

        AddHideGroup(
            "Setup.Ui.FeatureHide.SpecificFeature",
            false,
            [
                new HideCheckDefinition(
                    "UiHiddenFunctionSelect",
                    "Setup.Ui.FeatureHide.Item.InstanceSelect",
                    TooltipKey: "Setup.Ui.FeatureHide.Item.InstanceSelect.ToolTip"),
                new HideCheckDefinition(
                    "UiHiddenFunctionModUpdate",
                    "Setup.Ui.FeatureHide.Item.ModUpdate",
                    TooltipKey: "Setup.Ui.FeatureHide.Item.ModUpdate.ToolTip"),
                new HideCheckDefinition(
                    "UiHiddenFunctionHidden",
                    "Setup.Ui.FeatureHide.Item.FeatureHide",
                    TooltipKey: "Setup.Ui.FeatureHide.Item.FeatureHide.ToolTip")
            ]);

        var previous = _reloading;
        _reloading = true;
        try
        {
            ReloadHideChecks();
        }
        finally
        {
            _reloading = previous;
        }
    }

    private void AddHideGroup(
        string titleKey,
        bool isFirst,
        IReadOnlyList<HideCheckDefinition> items)
    {
        var title = new TextBlock
        {
            Margin = new Thickness(0d, isFirst ? 4d : 12d, 0d, 4d),
            FontSize = 12d,
            Opacity = 0.6d
        };
        title.SetLocalizedValue(TextBlock.TextProperty, titleKey);
        PanHidePanel.Children.Add(title);

        var wrap = new WrapPanel();
        foreach (var item in items)
            wrap.Children.Add(CreateHideCheck(item));
        PanHidePanel.Children.Add(wrap);
    }

    private MyCheckBox CreateHideCheck(HideCheckDefinition definition)
    {
        var check = new MyCheckBox
        {
            Height = 22d,
            Margin = new Thickness(0d, 0d, 12d, 4d),
            VerticalAlignment = VerticalAlignment.Center,
            Tag = definition.ConfigKey
        };
        if (definition.Literal is not null)
            check.Text = definition.Literal;
        else
            check.SetLocalizedValue(MyCheckBox.TextProperty, definition.LangKey!);
        if (definition.TooltipKey is not null)
            check.SetLocalizedValue(ToolTip.TipProperty, definition.TooltipKey);
        check.Change += (_, _) =>
        {
            if (_reloading || check.Tag is not string tag) return;
            ConfigService.TrySetValue(tag, check.Checked == true);
            PageSetupLeft.NotifyHiddenSettingChanged();
            if (tag == "UiHiddenFunctionHidden")
                RefreshFeatureHideState();
            else
                HiddenFeatureState.Notify();
        };
        _hideChecks.Add(check);
        return check;
    }

    private readonly record struct HideCheckDefinition(
        string ConfigKey,
        string? LangKey,
        string? Literal = null,
        string? TooltipKey = null);

    #endregion
}