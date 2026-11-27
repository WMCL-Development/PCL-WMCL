using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using PCL.UI.Controls;
using PCL.Views;
using System.Collections.ObjectModel;

namespace PCL.Views.Pages.Setup;

public partial class PageSetupControls : MyPageRight
{
    private readonly ObservableCollection<ControlLayoutItem> _items = [];
    private ControlLayoutItem? _selected;
    private bool _infoCardReady;
    private int _infoAnimationVersion;

    public PageSetupControls()
    {
        InitializeComponent();
        LayoutList.ItemsSource = _items;
        BtnImport.Click += OnImportClick;
        BtnCreate.Click += OnCreateClick;
        BtnCopy.Click += OnCopyClick;
        BtnDelete.Click += OnDeleteClick;
        BtnSaveInfo.Click += OnSaveInfoClick;
        BtnEdit.Click += OnEditClick;
        LayoutList.AddHandler(InputElement.PointerPressedEvent, OnLayoutItemPointerPressed,
            RoutingStrategies.Tunnel, true);
        LayoutList.AddHandler(InputElement.PointerReleasedEvent, OnLayoutItemPointerReleased,
            RoutingStrategies.Tunnel, true);
        Reload();
        _infoCardReady = true;
    }

    private void Reload(string? selectName = null)
    {
        _items.Clear();
        foreach (var item in ControlLayoutStore.LoadAll()) _items.Add(item);
        _selected = _items.FirstOrDefault(item => item.Name == selectName) ?? _items.FirstOrDefault();
        LayoutList.SelectedItem = _selected;
        LoadInfo();
    }

    private readonly Dictionary<Control, int> _scaleVersions = [];

    private void OnLayoutItemPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>();
        if (item is not null) AnimateScale(item, 0.97, 90);
    }

    private void OnLayoutItemPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>();
        if (item is not null) AnimateScale(item, 1d, 150);
    }

    private async void AnimateScale(Control control, double target, int duration)
    {
        if (!control.IsAttachedToVisualTree()) return;
        _scaleVersions.TryGetValue(control, out var version);
        version++;
        _scaleVersions[control] = version;
        var start = (control.RenderTransform as ScaleTransform)?.ScaleX ?? 1d;
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < duration)
            {
                if (_scaleVersions[control] != version) return;
                var progress = Math.Clamp(watch.ElapsedMilliseconds / (double)duration, 0d, 1d);
                var eased = 1d - Math.Pow(1d - progress, 3d);
                var scale = start + (target - start) * eased;
                control.RenderTransform = new ScaleTransform(scale, scale);
                await Task.Delay(16);
            }
            if (_scaleVersions[control] == version)
                control.RenderTransform = new ScaleTransform(target, target);
        }
        catch
        {
            // The row may be recycled while the pointer is down.
        }
    }

    private void OnLayoutSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        _selected = LayoutList.SelectedItem as ControlLayoutItem;
        // Hide the card synchronously before swapping its content, otherwise the
        // new content can render for one frame before the entry animation starts.
        if (_infoCardReady) AnimateInfoCard();
        LoadInfo();
    }

    private async void AnimateInfoCard()
    {
        if (!InfoCard.IsAttachedToVisualTree()) return;
        var version = ++_infoAnimationVersion;
        InfoCard.RenderTransform = new TranslateTransform(0, -16);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 600)
        {
            if (version != _infoAnimationVersion) return;
            var elapsed = watch.ElapsedMilliseconds;
            double offset;
            if (elapsed < 250)
            {
                var progress = elapsed / 250d;
                var eased = 1d - Math.Pow(1d - progress, 3d);
                offset = -16d + 5d * eased;
            }
            else
            {
                var progress = Math.Clamp((elapsed - 250d) / 350d, 0d, 1d);
                var eased = PclBackEase(progress);
                offset = -11d + 11d * eased;
            }
            InfoCard.RenderTransform = new TranslateTransform(0, offset);
            await Task.Delay(16);
        }
        if (version != _infoAnimationVersion) return;
        InfoCard.RenderTransform = null;
    }

    private static double PclBackEase(double progress)
    {
        const double c1 = 1.70158d;
        const double c3 = c1 + 1d;
        var p = progress - 1d;
        return 1d + c3 * p * p * p + c1 * p * p;
    }

    private void LoadInfo()
    {
        BtnEdit.IsEnabled = _selected is not null;
        BtnCopy.IsEnabled = _selected is not null;
        BtnDelete.IsEnabled = _selected is not null;
        BtnSaveInfo.IsEnabled = _selected is not null;
        TxtName.Text = _selected?.Name ?? "";
        TxtVersion.Text = _selected?.Version ?? "";
        TxtAuthor.Text = _selected?.Author ?? "";
        TxtDescription.Text = _selected?.Description ?? "";
        if (_selected is not null) ControlLayoutStore.SetActive(_selected);
    }

    private void ApplyInfo()
    {
        if (_selected is null) return;
        _selected.Name = TxtName.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(_selected.Name)) _selected.Name = "Layout";
        _selected.Version = TxtVersion.Text?.Trim() ?? "1.0";
        _selected.Author = TxtAuthor.Text?.Trim() ?? "";
        _selected.Description = TxtDescription.Text?.Trim() ?? "";
        ControlLayoutStore.Save(_selected);
    }

    private void OnSaveInfoClick(object? sender, RoutedEventArgs e)
    {
        ApplyInfo();
        var name = _selected?.Name;
        Reload(name);
    }

    private void OnCreateClick(object? sender, RoutedEventArgs e)
    {
        var source = _selected ?? ControlLayoutStore.LoadAll().FirstOrDefault();
        if (source is null) return;
        var name = "新布局";
        var index = 2;
        while (_items.Any(item => item.Name == name)) name = "新布局 " + index++;
        var created = ControlLayoutStore.CreateFrom(source, name);
        Reload(created.Name);
    }

    private void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var baseName = ControlLayoutStore.BaseName(_selected.Name);
        var source = _items.FirstOrDefault(item => item.Name == baseName) ?? _selected;
        var index = 1;
        while (_items.Any(item => item.Name == $"{baseName} ({index})")) index++;
        var copy = ControlLayoutStore.CreateFrom(source, $"{baseName} ({index})");
        Reload(copy.Name);
    }

    private void OnDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        try
        {
            var index = _items.IndexOf(_selected);
            var previous = index > 0 ? _items[index - 1].Name : null;
            if (System.IO.File.Exists(_selected.FilePath)) System.IO.File.Delete(_selected.FilePath);
            _selected = null;
            Reload(previous);
        }
        catch (Exception exception)
        {
        }
    }

    private async void OnImportClick(object? sender, RoutedEventArgs e)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "导入 FCL 布局",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
        });
        var file = files.FirstOrDefault();
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            var item = ControlLayoutStore.Import(await reader.ReadToEndAsync(), file.Name);
            Reload(item.Name);
        }
        catch (Exception exception)
        {
        }
    }

    private async void OnEditClick(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        ApplyInfo();
        try
        {
            var editor = new ControlsEditorView(_selected.Json.ToJsonString());
            editor.SaveRequested += root =>
            {
                _selected.Json = root;
                ControlLayoutStore.SetActive(_selected);
            };
            var window = new Window
            {
                Title = "控制布局编辑器",
                Width = 1100,
                Height = 720,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = editor
            };
            editor.CloseRequested += window.Close;
            if (TopLevel.GetTopLevel(this) is Window owner)
                await window.ShowDialog(owner);
            else
                window.Show();
        }
        catch (Exception exception)
        {
        }
    }
}
