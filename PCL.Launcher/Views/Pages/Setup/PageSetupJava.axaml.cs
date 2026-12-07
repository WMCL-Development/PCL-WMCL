using Avalonia.Controls;
using Avalonia.Media;
using PCL.Core.App;
using PCL.Core.App.Localization;
using PCL.Core.Minecraft;
using PCL.Core.Minecraft.Java;
using PCL.Core.Platform;
using PCL.Core.UI;
using PCL.Core.UI.Dialogs;
using PCL.Core.UI.Hints;
using PCL.Navigation;
using PCL.UI.Controls;

namespace PCL.Views.Pages.Setup;

/// <summary>
/// Java 设置页：列出本地 Java、启用/禁用、选择全局 Java 与手动添加。 列表操作由
/// <see cref="PageSetupJavaViewModel" /> 负责，页面负责列表控件构建与滚动位置保持。
/// </summary>
public partial class PageSetupJava : MyPageRight, IRefreshable
{
    private readonly Loading.LoaderTask<bool, List<JavaEntry>> _loader;
    private readonly ContextMenu _addMenu;
    private bool _loaded;
    private bool _scanning;

    public PageSetupJava(PageSetupJavaViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        PanScroll = PanBack;

        _loader = new Loading.LoaderTask<bool, List<JavaEntry>>("JavaPageLoader", LoadJavaList);

        // Reuse the launcher's existing ContextMenu component (avatar, skin and server
        // card menus all use it). It owns its MyMenuItem children for the page lifetime,
        // so opening the menu repeatedly is safe, unlike a MenuFlyout of shared items.
        _addMenu = BuildAddMenu();
        BtnAdd.ContextMenu = _addMenu;
        BtnAdd.Click += (_, _) => _addMenu.Open(BtnAdd);
        ContextMenuHelper.Attach(BtnAdd, () => _addMenu);
        Loaded += (_, _) =>
        {
            if (_loaded) return;
            _loaded = true;
            PageLoaderInit(
                PanLoad,
                CardLoad,
                PanMain,
                null,
                _loader,
                _ => OnLoadFinished());
        };
    }

    private ContextMenu BuildAddMenu()
    {
        var download = new MyMenuItem
        {
            SvgIcon = "lucide/download",
            Header = Lang.Text("Setup.Java.Add.Download")
        };
        download.Click += async (_, _) => await DownloadJavaAsync();
        var import = new MyMenuItem
        {
            SvgIcon = "lucide/package-plus",
            Header = Lang.Text("Setup.Java.Add.Import")
        };
        import.Click += async (_, _) => await ImportJavaAsync();
        return new ContextMenu
        {
            ItemsSource = new List<MyMenuItem> { download, import }
        };
    }

    public PageSetupJavaViewModel ViewModel { get; }

    public void Refresh()
    {
        PageLoaderRestart();
    }

    public override void OnNavigatedTo(PageParameter? parameter)
    {
        if (!_loaded) return;
        PageLoaderRestart(null, false);
    }

    public override void OnNavigatedFrom()
    {
    }

    private void LoadJavaList(Loading.LoaderTask<bool, List<JavaEntry>> task)
    {
        if ((task.input || task.isForceRestarting) && !_scanning)
        {
            _scanning = true;
            _ = ScanThenRefreshAsync();
        }

        task.output = JavaService.EnsureStartedAsync().GetAwaiter().GetResult().GetSortedJavaList();
    }

    private async Task ScanThenRefreshAsync()
    {
        try
        {
            await ViewModel.ScanJavaAsync();
            LauncherCommon.RunInUi(OnLoadFinished);
        }
        finally
        {
            _scanning = false;
        }
    }

    private void OnLoadFinished()
    {
        PanContent.Children.Clear();

        var autoItem = new MyListItem
        {
            Type = MyListItem.CheckType.RadioBox
        };
        autoItem.SetLocalizedValue(
            MyListItem.TitleProperty,
            "Setup.Java.AutoSelect.Title");
        autoItem.SetLocalizedValue(
            MyListItem.InfoProperty,
            "Setup.Java.AutoSelect.Info");
        autoItem.Check += (_, _) =>
        {
            if (autoItem.Checked)
                Config.Launch.SelectedJava = "";
        };
        PanContent.Children.Add(autoItem);

        var currentSetJava = Config.Launch.SelectedJava;
        foreach (var entry in JavaRuntime.Javas.GetSortedJavaList())
        {
            var item = BuildItem(entry);
            PanContent.Children.Add(item);
            if (entry.Installation.JavaExePath == currentSetJava)
                item.SetChecked(true, false, false);
        }

        if (string.IsNullOrEmpty(currentSetJava))
            autoItem.SetChecked(true, false, false);
    }

    private MyListItem BuildItem(JavaEntry entry)
    {
        var item = new MyListItem
        {
            Title = PageSetupJavaViewModel.BuildTitle(entry),
            Info = PageSetupJavaViewModel.BuildInfo(entry),
            PlainTags = PageSetupJavaViewModel.BuildTags(entry),
            Type = MyListItem.CheckType.RadioBox
        };
        item.Check += (_, args) =>
        {
            if (!ViewModel.TrySelectJava(entry))
                args.handled = true;
        };

        var btnOpenFolder = new MyIconButton
        {
            SvgIcon = "lucide/folder-open"
        };
        btnOpenFolder.SetLocalizedValue(ToolTip.TipProperty, "Common.Action.Open");
        btnOpenFolder.Click += (_, _) =>
        {
            if (!PageSetupJavaViewModel.EnsureAvailable(entry)) return;
            Basics.OpenPath(entry.Installation.JavaFolder);
        };

        var btnInfo = new MyIconButton
        {
            SvgIcon = "lucide/info"
        };
        btnInfo.SetLocalizedValue(ToolTip.TipProperty, "Setup.Java.Detail.ToolTip");
        btnInfo.Click += async (_, _) =>
        {
            // 防止重复点击打开多个详情弹窗。
            if (!btnInfo.IsEnabled) return;
            if (!PageSetupJavaViewModel.EnsureAvailable(entry)) return;
            btnInfo.IsEnabled = false;
            try
            {
                await DialogService.Instance.ShowAsync(
                    new TextDialogRequest
                    {
                        Title = Lang.Text("Setup.Java.Info.Title"),
                        Content = PageSetupJavaViewModel.BuildInfoMessage(entry),
                        Buttons = DialogButtons.Ok
                    });
            }
            catch (Exception ex)
            {
                LauncherCommon.Log(
                    ex,
                    Lang.Text("Setup.Error.OperationFailed"),
                    LauncherLogLevel.Feedback,
                    userSummary: Lang.Text("Setup.Error.OperationFailed"));
            }
            finally
            {
                btnInfo.IsEnabled = true;
            }
        };

        var btnEnableSwitch = new MyIconButton();
        var btnDelete = new MyIconButton
        {
            SvgIcon = "lucide/trash-2"
        };
        btnDelete.SetLocalizedValue(ToolTip.TipProperty, "Common.Action.Delete");
        btnDelete.Click += async (_, _) => await DeleteJavaAsync(entry);
        item.Buttons = [btnOpenFolder, btnInfo, btnEnableSwitch, btnDelete];

        btnEnableSwitch.Click += (_, _) =>
        {
            var enabled = ViewModel.ToggleJavaEnabled(entry);
            if (enabled is not null)
            {
                entry.IsEnabled = enabled.Value;
                UpdateEnableStyle(enabled.Value);
            }
        };

        UpdateEnableStyle(entry.IsEnabled);
        return item;

        void UpdateEnableStyle(bool isEnabled)
        {
            if (!entry.Installation.IsStillAvailable)
            {
                btnEnableSwitch.SvgIcon = "lucide/circle-minus";
                btnEnableSwitch.SetLocalizedValue(
                    ToolTip.TipProperty,
                    "Setup.Java.Unavailable");
                return;
            }

            item.LabTitle.TextDecorations = isEnabled ? null : TextDecorations.Strikethrough;
            btnEnableSwitch.SvgIcon = isEnabled ? "lucide/circle-minus" : "lucide/circle-check";
            btnEnableSwitch.SetLocalizedValue(
                ToolTip.TipProperty,
                isEnabled ? "Setup.Java.Disable" : "Setup.Java.Enable");
        }
    }

    /// <summary>
    /// Downloads a runtime. Android hosts its own feed, so it answers through
    /// <see cref="IJavaRuntimeProvider" />; desktop keeps using the launcher's downloader,
    /// which already falls back to a mirror when the official source fails or stalls.
    /// </summary>
    private async Task DownloadJavaAsync()
    {
        var provider = ApplicationRuntime.GetService<IJavaRuntimeProvider>();
        if (provider is { IsAvailable: true } && provider.Options.Count > 0)
        {
            var choice = await DialogService.Instance.ShowAsync(new SelectDialogRequest
            {
                Title = Lang.Text("Setup.Java.Add.Download"),
                Options = provider.Options.Select(text => new DialogOption { Text = text }).ToList(),
                MultiSelect = true
            });
            if (choice.IsCanceled || choice.SelectedIndices is not { Count: > 0 } selected) return;
            await DownloadProviderRuntimesAsync(provider, selected);
            return;
        }

        var loader = JavaRuntime.GetJavaDownloadLoader();
        loader.Start(null, true);
        Loading.LoaderTaskbarAdd(loader);
        try
        {
            loader.WaitForExit();
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, Lang.Text("Setup.Java.AddFailed"), LauncherLogLevel.Hint,
                userSummary: Lang.Text("Setup.Java.AddFailed"));
            HintService.Show(Hints.Error(Lang.Text("Setup.Java.AddFailed")));
            return;
        }
        HintService.Show(Hints.Success(Lang.Text("Setup.Java.Added")));
        _loader.Start(true, true);
    }

    /// <summary>
    /// Imports a runtime the player already has: an archive gets unpacked first, and a
    /// platform that can only handle archives is expected to reject executables here.
    /// </summary>
    private async Task ImportJavaAsync()
    {
        string path;
        try
        {
            path = await SystemDialogs.SelectFileAsync(
                Lang.Text("Setup.Java.SelectFile.Filter", JavaExecutableLayout.JavaExecutableName),
                Lang.Text("Setup.Java.Add.Import"));
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, Lang.Text("Setup.Java.AddFailed"), LauncherLogLevel.Hint,
                userSummary: Lang.Text("Setup.Java.AddFailed"));
            return;
        }
        if (string.IsNullOrEmpty(path)) return;

        var provider = ApplicationRuntime.GetService<IJavaRuntimeProvider>();
        if (IsRuntimeArchive(path) && provider is { IsAvailable: true })
        {
            await RunRuntimeTaskAsync(
                Lang.Text("Setup.Java.Task.Import"),
                _ => provider.ImportArchiveAsync(path, CancellationToken.None));
            return;
        }

        await AddAndReportAsync(path);
    }

    private static bool IsRuntimeArchive(string path) =>
        path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".tar.xz", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Downloads one or more provider runtimes through the shared loader taskbar. Each
    /// selected JDK is a separate step; the taskbar cancel button aborts the loader, whose
    /// token is passed into the provider download so HTTP and unzip stop as well.
    /// </summary>
    private async Task DownloadProviderRuntimesAsync(
        IJavaRuntimeProvider provider,
        IReadOnlyList<int> selected)
    {
        var installed = new List<string>();
        var combos = new List<Loading.LoaderCombo<object>>();
        foreach (var option in selected)
        {
            var title = Lang.Text("Setup.Java.Task.Download") + " · " + provider.Options[option];
            var task = new Loading.LoaderTask<int, int>(
                title,
                loader =>
                {
                    loader.DisplayNameFactory = () => provider.Options[option];
                    var home = provider.InstallAsync(
                            option,
                            (stage, value) =>
                            {
                                _ = stage;
                                // IsAborted compares Task.CurrentId and is only valid on
                                // the loader's own worker thread; progress arrives from
                                // async download continuations, where it would always be
                                // true and every update would be ignored.
                                loader.Progress = Math.Clamp(value, 0d, 1d);
                            },
                            loader.AbortedToken)
                        .GetAwaiter().GetResult();
                    lock (installed) installed.Add(home);
                    loader.Progress = 1d;
                })
            {
                ProgressWeight = 1d
            };
            var combo = new Loading.LoaderCombo<object>(title, [task])
            {
                RemainingFiles = 1
            };
            combos.Add(combo);
            Loading.LoaderTaskbarAdd(combo);
        }

        BtnAdd.IsEnabled = false;
        try
        {
            // Each selected JDK is its own top-level taskbar loader, so they download
            // in parallel instead of one LoaderCombo running its children sequentially.
            await Task.WhenAll(combos.Select(combo => combo.WaitForExitAsync()));
            foreach (var combo in combos)
                combo.RemainingFiles = 0;

            foreach (var home in installed)
            {
                var javaExe = JavaExecutableLayout.GetJavaExePath(home);
                if (provider.CreateEntry(javaExe) is { } entry)
                {
                    // Android cannot execute the downloaded java binary as a child
                    // process, so its provider supplies the parsed entry directly.
                    JavaRuntime.Javas.AddOrUpdate(entry);
                    HintService.Show(Hints.Success(Lang.Text("Setup.Java.Added")));
                }
                else
                {
                    await AddAndReportAsync(javaExe);
                }
            }
            _loader.Start(true, true);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ThreadInterruptedException)
        {
            HintService.Show(Hints.Info(Lang.Text("Common.Status.Cancelled")));
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, Lang.Text("Setup.Java.AddFailed"), LauncherLogLevel.Hint,
                userSummary: Lang.Text("Setup.Java.AddFailed"));
            HintService.Show(Hints.Error(Lang.Text("Setup.Java.AddFailed")));
        }
        finally
        {
            foreach (var combo in combos)
                combo.RemainingFiles = 0;
            BtnAdd.IsEnabled = true;
        }
    }

    private async Task RunRuntimeTaskAsync(string title, Func<Action<string, double>, Task<string>> work)
    {
        BtnAdd.IsEnabled = false;
        try
        {
            HintService.Show(Hints.Info(title));
            var javaHome = await work((stage, value) => { _ = stage; _ = value; });
            await AddAndReportAsync(JavaExecutableLayout.GetJavaExePath(javaHome));
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, Lang.Text("Setup.Java.AddFailed"), LauncherLogLevel.Hint,
                userSummary: Lang.Text("Setup.Java.AddFailed"));
            HintService.Show(Hints.Error(Lang.Text("Setup.Java.AddFailed")));
        }
        finally
        {
            BtnAdd.IsEnabled = true;
        }
    }

    private async Task DeleteJavaAsync(JavaEntry entry)
    {
        var result = await DialogService.Instance.ShowAsync(
            new TextDialogRequest
            {
                Title = Lang.Text("Setup.Java.Delete.Title"),
                Content = Lang.Text("Setup.Java.Delete.Message",
                    PageSetupJavaViewModel.BuildTitle(entry)),
                Buttons = DialogButtons.From(
                    DialogButton.Create(Lang.Text("Common.Action.Delete")),
                    DialogButton.Create(Lang.Text("Common.Action.Cancel"))),
                IsWarn = true
            });
        if (result.Button != 1) return;

        try
        {
            if (GetManagedRuntimeRoot(entry.Installation.JavaFolder) is { } root)
                await Task.Run(() => Directory.Delete(root, true));

            JavaRuntime.Javas.Remove(entry);
            if (string.Equals(Config.Launch.SelectedJava, entry.Installation.JavaExePath,
                    StringComparison.OrdinalIgnoreCase)
                || Config.Launch.SelectedJava.Contains(entry.Installation.JavaExePath,
                    StringComparison.OrdinalIgnoreCase))
                Config.Launch.SelectedJava = "";

            HintService.Show(Hints.Success(Lang.Text("Setup.Java.Deleted")));
            _loader.Start(true, true);
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, Lang.Text("Setup.Java.DeleteFailed"), LauncherLogLevel.Hint,
                userSummary: Lang.Text("Setup.Java.DeleteFailed"));
            HintService.Show(Hints.Error(Lang.Text("Setup.Java.DeleteFailed")));
        }
    }

    private static string? GetManagedRuntimeRoot(string javaFolder)
    {
        var home = Directory.GetParent(javaFolder)?.FullName;
        if (home is null) return null;

        // Android installer drops a marker at the version root; for Java 8 the actual
        // runtime home is one level below it.
        foreach (var candidate in new[] { home, Directory.GetParent(home)?.FullName })
        {
            if (candidate is not null
                && File.Exists(Path.Combine(candidate, ".wmcl-sha256")))
                return candidate;
        }

        var managedRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            ".minecraft", "runtime");
        return home.StartsWith(managedRoot + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase)
            ? home
            : null;
    }

    private async Task AddAndReportAsync(string javaExePath)
    {
        if (!File.Exists(javaExePath))
        {
            HintService.Show(Hints.Error(Lang.Text("Setup.Java.AddFailed")));
            return;
        }
        if (JavaRuntime.Javas.Exist(javaExePath))
        {
            HintService.Show(Hints.Info(Lang.Text("Setup.Java.AlreadyExists")));
            return;
        }
        if (await ViewModel.AddJavaAsync(javaExePath))
        {
            HintService.Show(Hints.Success(Lang.Text("Setup.Java.Added")));
            _loader.Start(true, true);
        }
        else
        {
            HintService.Show(Hints.Error(Lang.Text("Setup.Java.AddFailed")));
        }
    }

    private async Task AddJavaAsync()
    {
        BtnAdd.IsEnabled = false;
        try
        {
            var path = await SystemDialogs.SelectFileAsync(
                Lang.Text(
                    "Setup.Java.SelectFile.Filter",
                    JavaExecutableLayout.JavaExecutableName),
                Lang.Text("Setup.Java.SelectFile.Title"));
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            if (JavaRuntime.Javas.Exist(path))
            {
                HintService.Show(Hints.Info(Lang.Text("Setup.Java.AlreadyExists")));
                return;
            }

            if (await ViewModel.AddJavaAsync(path))
            {
                HintService.Show(Hints.Success(Lang.Text("Setup.Java.Added")));
                _loader.Start(true, true);
            }
            else
            {
                HintService.Show(Hints.Error(Lang.Text("Setup.Java.AddFailed")));
            }
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(
                ex,
                Lang.Text("Setup.Java.AddFailed"),
                LauncherLogLevel.Hint,
                userSummary: Lang.Text("Setup.Java.AddFailed"));
        }
        finally
        {
            BtnAdd.IsEnabled = true;
        }
    }
}