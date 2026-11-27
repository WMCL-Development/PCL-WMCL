using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using System.Text.Json.Nodes;
using PCL.UI.Controls;

namespace PCL.Views.Pages.Setup;

/// <summary>Full-screen FCL control layout test/editor window.</summary>
public sealed class ControlsEditorView : UserControl
{
    public event Action? CloseRequested;
    public event Action<JsonObject>? SaveRequested;
    public JsonObject Layout => _root;
    private readonly Canvas _canvas;
    private readonly Grid _previewHost;
    private MyCard? _previewCard;
    private MyCard? _editCard;
    private ScrollViewer? _rightScroller;
    private Grid? _body;
    private ComboBox? _groupCombo;
    private readonly List<JsonObject> _groups = [];
    private int _activeGroup = -1;
    private bool _changingGroup;
    private readonly TextBox _textBox;
    private readonly TextBox _keysBox;
    private readonly TextBox _outputTextBox;
    private readonly TextBox _styleBox;
    private readonly TextBox _directionStyleBox;
    private readonly ComboBox _eventCombo;
    private bool _changingEvent;
    private readonly TextBox _upBox;
    private readonly TextBox _downBox;
    private readonly TextBox _leftBox;
    private readonly TextBox _rightBox;
    private readonly TextBox _deadZoneBox;
    private readonly TextBox _lockThresholdBox;
    private readonly TextBox _sneakKeyBox;
    private readonly CheckBox _lockCheck;
    private readonly CheckBox _sneakCheck;
    private readonly ComboBox _followCombo;
    private readonly CheckBox _followBox;
    private readonly TextBlock _status;
    private readonly StackPanel _buttonEditor;
    private readonly StackPanel _directionEditor;
    private readonly List<ControlItem> _items = [];
    private JsonObject _root = new();
    private ControlItem? _selected;
    private ControlItem? _dragging;
    private Point _dragStart;
    private double _dragOriginX;
    private double _dragOriginY;

    public ControlsEditorView(string? json = null)
    {
        Background = new SolidColorBrush(Color.Parse("#DCEBFA"));

        _canvas = new Canvas { Background = Brushes.Transparent, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        _canvas.SizeChanged += (_, _) => LayoutItems();
        _canvas.PointerMoved += CanvasPointerMoved;
        _canvas.PointerReleased += CanvasPointerReleased;
        _status = new TextBlock { Text = "选择控件后可拖动", Foreground = new SolidColorBrush(Color.Parse("#666666")), VerticalAlignment = VerticalAlignment.Center };
        _textBox = new TextBox { Watermark = "显示文字" };
        _keysBox = new TextBox { Watermark = "FCL 键码，例如 17,30,31" };
        _outputTextBox = new TextBox { Watermark = "输出文字（可选）" };
        _styleBox = new TextBox { Watermark = "按钮样式名，例如 Default" };
        _directionStyleBox = new TextBox { Watermark = "方向样式名，例如 Default" };
        _eventCombo = new ComboBox
        {
            ItemsSource = new[] { "按下", "点击", "长按", "双击" },
            SelectedIndex = 0
        };
        _eventCombo.SelectionChanged += (_, _) => OnEventComboChanged();
        _upBox = new TextBox { Watermark = "上 Keycode" };
        _downBox = new TextBox { Watermark = "下 Keycode" };
        _leftBox = new TextBox { Watermark = "左 Keycode" };
        _rightBox = new TextBox { Watermark = "右 Keycode" };
        _deadZoneBox = new TextBox { Watermark = "死区 0-100" };
        _lockThresholdBox = new TextBox { Watermark = "锁定阈值 0-100" };
        _sneakKeyBox = new TextBox { Watermark = "潜行键码" };
        _lockCheck = new CheckBox { Content = "前进锁定" };
        _sneakCheck = new CheckBox { Content = "双击中心潜行" };
        _followCombo = new ComboBox
        {
            ItemsSource = new[] { "中心跟随", "跟随", "固定" },
            SelectedIndex = 0
        };
        _followBox = new CheckBox { Content = "指针跟随" };
        _buttonEditor = new StackPanel { Spacing = 6, Children = { _textBox, _styleBox, _eventCombo, _keysBox, _outputTextBox, _followBox } };
        _directionEditor = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                _upBox, _downBox, _leftBox, _rightBox,
                _directionStyleBox, _followCombo, _deadZoneBox,
                _lockCheck, _lockThresholdBox,
                _sneakCheck, _sneakKeyBox
            }
        };

        var apply = new MyButton { Text = "应用修改", MinHeight = 36 };
        apply.Click += (_, _) => ApplySelected();
        var import = new MyButton { Text = "导入布局", MinHeight = 36 };
        import.Click += async (_, _) => await ImportAsync();
        var save = new MyButton { Text = "保存布局", MinHeight = 36 };
        save.Click += async (_, _) => await SaveAsync();
        var back = new Button
        {
            Content = "←",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Brushes.White,
            FontSize = 22,
            Padding = new Thickness(12, 0, 12, 0),
            MinHeight = 44
        };
        back.Click += (_, _) => CloseRequested?.Invoke();
        var title = new TextBlock
        {
            Text = "布局编辑",
            FontSize = 19,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center
        };
        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(8, 0, 16, 0)
        };
        headerGrid.Children.Add(back);
        Grid.SetColumn(title, 1);
        headerGrid.Children.Add(title);
        var header = new Border
        {
            Height = 56,
            Background = new SolidColorBrush(Color.Parse("#1E88E5")),
            Child = headerGrid
        };

        _previewHost = new Grid(); 
        _previewHost.Children.Add(_canvas);
        _previewCard = new MyCard();
        _previewCard.Children.Add(_previewHost);

        var buttonRow = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 4, 0, 8),
            Children = { import, save, apply }
        };
        var editorPanel = new StackPanel { Spacing = 8, Margin = new Thickness(18, 36, 18, 18) };
        editorPanel.Children.Add(buttonRow);

        _groupCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _groupCombo.SelectionChanged += (_, _) =>
        {
            if (_changingGroup || _groupCombo.SelectedIndex < 0) return;
            LoadGroup(_groupCombo.SelectedIndex);
        };
        editorPanel.Children.Add(new TextBlock { Text = "控件组", FontWeight = FontWeight.Bold });
        editorPanel.Children.Add(_groupCombo);

        var addControl = new MyButton { Text = "添加控件", MinHeight = 32 };
        addControl.Click += (_, _) => AddControl();
        var copyControl = new MyButton { Text = "复制控件", MinHeight = 32 };
        copyControl.Click += (_, _) => CopySelectedControl();
        var deleteControl = new MyButton { Text = "删除控件", MinHeight = 32 };
        deleteControl.Click += (_, _) => DeleteSelectedControl();
        editorPanel.Children.Add(new StackPanel { Spacing = 6, Children = { addControl, copyControl, deleteControl } });

        editorPanel.Children.Add(new TextBlock { Text = "选中控件", FontWeight = FontWeight.Bold });
        editorPanel.Children.Add(_buttonEditor);
        editorPanel.Children.Add(_directionEditor);
        editorPanel.Children.Add(_status);
        _editCard = new MyCard { Title = "布局信息" };
        _editCard.Children.Add(editorPanel);

        _rightScroller = new ScrollViewer
        {
            Content = _editCard,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalAlignment = VerticalAlignment.Top
        };

        _body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,16,190"),
            Margin = new Thickness(14, 6, 14, 14)
        };
        _body.Children.Add(_previewCard);
        Grid.SetColumn(_previewCard, 0);
        _body.Children.Add(_rightScroller);
        Grid.SetColumn(_rightScroller, 2);
        _body.SizeChanged += (_, _) => UpdatePreviewSize();

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        root.Children.Add(header);
        Grid.SetRow(_body, 1);
        Grid.SetRow(header, 0);
        root.Children.Add(_body);
        Content = root;
        Loaded += (_, _) => UpdatePreviewSize();

        _buttonEditor.IsVisible = true;
        _directionEditor.IsVisible = false;
        if (json is null) LoadDefault();
        else LoadJson(json);
    }

    private void UpdatePreviewSize(Control host)
    {
        var available = host.Bounds;
        if (available.Width <= 1 || available.Height <= 1) return;
        var top = TopLevel.GetTopLevel(this);
        var screenWidth = top?.ClientSize.Width ?? 0;
        var screenHeight = top?.ClientSize.Height ?? 0;
        if (screenWidth <= 1 || screenHeight <= 1) return;
        var aspect = screenWidth / screenHeight;
        var width = available.Width;
        var height = width / aspect;
        if (height > available.Height)
        {
            height = available.Height;
            width = height * aspect;
        }
        _canvas.Width = Math.Max(20, width);
        _canvas.Height = Math.Max(20, height);
        LayoutItems();
    }

    private void UpdatePreviewSize()
    {
        if (_body is null || _previewCard is null) return;
        var available = _body.Bounds;
        if (available.Width <= 1 || available.Height <= 1) return;
        var top = TopLevel.GetTopLevel(this);
        var screenWidth = top?.ClientSize.Width ?? 0;
        var screenHeight = top?.ClientSize.Height ?? 0;
        if (screenWidth <= 1 || screenHeight <= 1) return;

        // Match the actual landscape game screen; the whole preview card is the phone.
        var landscapeAspect = Math.Max(screenWidth, screenHeight) / Math.Min(screenWidth, screenHeight);
        var maxWidth = Math.Max(100, available.Width - 190 - 16);
        var maxHeight = available.Height;
        var width = maxWidth;
        var height = width / landscapeAspect;
        if (height > maxHeight)
        {
            height = maxHeight;
            width = height * landscapeAspect;
        }
        _previewCard.Width = width;
        _previewCard.Height = height;
        _previewCard.HorizontalAlignment = HorizontalAlignment.Center;
        _previewCard.VerticalAlignment = VerticalAlignment.Center;
        if (_editCard is not null) _editCard.MinHeight = height;
        if (_rightScroller is not null)
        {
            _rightScroller.Height = height;
            _rightScroller.VerticalAlignment = VerticalAlignment.Center;
        }
        LayoutItems();
    }

    private void LoadDefault()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://PCL.Launcher/Assets/controls/default.json"));
            using var reader = new StreamReader(stream);
            LoadJson(reader.ReadToEnd());
        }
        catch (Exception exception)
        {
            _status.Text = "默认布局加载失败：" + exception.Message;
        }
    }

    private void LoadJson(string json)
    {
        _root = JsonNode.Parse(json) as JsonObject ?? new JsonObject();
        _groups.Clear();
        if (_root["viewGroups"] is JsonArray groups)
            foreach (var group in groups.OfType<JsonObject>())
                _groups.Add(group);
        if (_groupCombo is not null)
        {
            var names = _groups.Select((group, index) =>
                group["name"]?.GetValue<string>() ?? group["id"]?.GetValue<string>() ?? $"控件组 {index + 1}").ToList();
            _changingGroup = true;
            _groupCombo.ItemsSource = names;
            _groupCombo.SelectedIndex = _groups.Count > 0 ? 0 : -1;
            _changingGroup = false;
        }
        if (_groups.Count > 0) LoadGroup(0);
        else ClearControls();
    }

    private void ClearControls()
    {
        _items.Clear();
        _canvas.Children.Clear();
        _selected = null;
        _activeGroup = -1;
        _buttonEditor.IsVisible = false;
        _directionEditor.IsVisible = false;
    }

    private void LoadGroup(int index)
    {
        if (index < 0 || index >= _groups.Count) return;
        _activeGroup = index;
        _items.Clear();
        _canvas.Children.Clear();
        _selected = null;
        _buttonEditor.IsVisible = false;
        _directionEditor.IsVisible = false;
        var data = _groups[index]["viewData"] as JsonObject;
        if (data?["buttonList"] is JsonArray buttons)
            foreach (var node in buttons.OfType<JsonObject>())
                AddItem(node, false);
        if (data?["directionList"] is JsonArray directions)
            foreach (var node in directions.OfType<JsonObject>())
                AddItem(node, true);
        LayoutItems();
    }

    private JsonObject? ActiveViewData() =>
        _activeGroup >= 0 && _activeGroup < _groups.Count
            ? _groups[_activeGroup]["viewData"] as JsonObject
            : null;

    private void AddControl()
    {
        var data = ActiveViewData();
        if (data is null) return;
        var buttons = data["buttonList"] as JsonArray;
        if (buttons is null)
        {
            buttons = new JsonArray();
            data["buttonList"] = buttons;
        }
        var node = CreateButtonNode();
        buttons.Add(node);
        LoadGroup(_activeGroup);
    }

    private static JsonObject CreateButtonNode()
    {
        static JsonObject Event() => new()
        {
            ["autoKeep"] = false,
            ["autoClick"] = false,
            ["openMenu"] = false,
            ["switchTouchMode"] = false,
            ["switchMouseMode"] = false,
            ["input"] = false,
            ["quickInput"] = false,
            ["outputText"] = "",
            ["outputKeycodes"] = new JsonArray(57),
            ["bindViewGroup"] = new JsonArray()
        };
        return new JsonObject
        {
            ["id"] = "button-" + Guid.NewGuid().ToString("N"),
            ["text"] = "新按钮",
            ["style"] = "Default",
            ["baseInfo"] = new JsonObject
            {
                ["visibilityType"] = "ALWAYS",
                ["xPosition"] = 500,
                ["yPosition"] = 500,
                ["sizeType"] = "PERCENTAGE",
                ["absoluteWidth"] = 50,
                ["absoluteHeight"] = 50,
                ["percentageWidth"] = new JsonObject { ["reference"] = "SCREEN_HEIGHT", ["size"] = 120 },
                ["percentageHeight"] = new JsonObject { ["reference"] = "SCREEN_HEIGHT", ["size"] = 120 }
            },
            ["event"] = new JsonObject
            {
                ["pointerFollow"] = false,
                ["Movable"] = false,
                ["swipable"] = false,
                ["pressEvent"] = Event(),
                ["longPressEvent"] = Event(),
                ["clickEvent"] = Event(),
                ["doubleClickEvent"] = Event()
            }
        };
    }

    private void CopySelectedControl()
    {
        if (_selected is null) return;
        var data = ActiveViewData();
        if (data is null) return;
        var copy = _selected.Node.DeepClone() as JsonObject;
        if (copy is null) return;
        copy["id"] = (_selected.Direction ? "direction-" : "button-") + Guid.NewGuid().ToString("N");
        if (copy["baseInfo"] is JsonObject baseInfo)
        {
            baseInfo["xPosition"] = Math.Min(950, (baseInfo["xPosition"]?.GetValue<int>() ?? 500) + 30);
            baseInfo["yPosition"] = Math.Min(950, (baseInfo["yPosition"]?.GetValue<int>() ?? 500) + 30);
        }
        var listName = _selected.Direction ? "directionList" : "buttonList";
        var list = data[listName] as JsonArray;
        if (list is null)
        {
            list = new JsonArray();
            data[listName] = list;
        }
        list.Add(copy);
        LoadGroup(_activeGroup);
    }

    private void DeleteSelectedControl()
    {
        if (_selected is null) return;
        var data = ActiveViewData();
        if (data is null) return;
        var listName = _selected.Direction ? "directionList" : "buttonList";
        if (data[listName] is JsonArray list) list.Remove(_selected.Node);
        LoadGroup(_activeGroup);
    }

    private void AddItem(JsonObject node, bool direction)
    {
        var text = node["text"]?.GetValue<string>() ?? (direction ? "方向" : "按钮");
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(235, 232, 240, 248)),
            BorderBrush = new SolidColorBrush(Color.Parse("#506070")),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(direction ? 1000 : 12),
            Child = new TextBlock
            {
                Text = text,
                Foreground = new SolidColorBrush(Color.Parse("#1C2B3A")),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                FontSize = direction ? 12 : 13
            }
        };
        var item = new ControlItem(node, direction, border);
        border.PointerPressed += (_, e) => SelectItem(item, e);
        _items.Add(item);
        _canvas.Children.Add(border);
    }

    private void SelectItem(ControlItem item, PointerPressedEventArgs e)
    {
        _selected = item;
        _dragging = item;
        _dragStart = e.GetPosition(_canvas);
        _dragOriginX = Canvas.GetLeft(item.View);
        _dragOriginY = Canvas.GetTop(item.View);
        e.Pointer.Capture(item.View);
        _status.Text = item.Direction ? "方向键" : item.Text;
        _buttonEditor.IsVisible = !item.Direction;
        _directionEditor.IsVisible = item.Direction;
        if (item.Direction)
        {
            _upBox.Text = KeysOf(item.Node, "upKeycode");
            _downBox.Text = KeysOf(item.Node, "downKeycode");
            _leftBox.Text = KeysOf(item.Node, "leftKeycode");
            _rightBox.Text = KeysOf(item.Node, "rightKeycode");
            _directionStyleBox.Text = item.Node["style"]?.GetValue<string>() ?? "";
            var directionEvent = item.Node["event"];
            _deadZoneBox.Text = (directionEvent?["deadZone"]?.GetValue<int>() ?? 0).ToString();
            _lockCheck.IsChecked = directionEvent?["canLock"]?.GetValue<bool>() == true;
            _lockThresholdBox.Text = (directionEvent?["lockThreshold"]?.GetValue<int>() ?? 30).ToString();
            _sneakCheck.IsChecked = directionEvent?["sneak"]?.GetValue<bool>() != false;
            _sneakKeyBox.Text = (directionEvent?["sneakKeycode"]?.GetValue<int>() ?? 42).ToString();
            _followCombo.SelectedIndex = (directionEvent?["followOption"]?.GetValue<string>()) switch
            {
                "FOLLOW" => 1,
                "FIXED" => 2,
                _ => 0
            };
        }
        else
        {
            _textBox.Text = item.Text;
            _styleBox.Text = item.Node["style"]?.GetValue<string>() ?? "";
            item.EventName = FindPrimaryEvent(item.Node);
            _changingEvent = true;
            _eventCombo.SelectedIndex = EventIndexOf(item.EventName);
            _changingEvent = false;
            LoadEventEditor(item);
            _followBox.IsChecked = item.Node["event"]?["pointerFollow"]?.GetValue<bool>() == true;
        }
    }

    private void OnEventComboChanged()
    {
        if (_changingEvent || _selected is null || _selected.Direction) return;
        _selected.EventName = EventNameOf(_eventCombo.SelectedIndex);
        LoadEventEditor(_selected);
    }

    private void LoadEventEditor(ControlItem item)
    {
        _keysBox.Text = KeysOf(item.Node, item.EventName, "outputKeycodes");
        _outputTextBox.Text = OutputTextOf(item.Node, item.EventName);
        _status.Text = "当前编辑：" + EventLabelOf(item.EventName);
    }

    private static int EventIndexOf(string eventName) => eventName switch
    {
        "clickEvent" => 1,
        "longPressEvent" => 2,
        "doubleClickEvent" => 3,
        _ => 0
    };

    private static string EventNameOf(int index) => index switch
    {
        1 => "clickEvent",
        2 => "longPressEvent",
        3 => "doubleClickEvent",
        _ => "pressEvent"
    };

    private static string EventLabelOf(string eventName) => eventName switch
    {
        "clickEvent" => "点击事件",
        "longPressEvent" => "长按事件",
        "doubleClickEvent" => "双击事件",
        _ => "按下事件"
    };

    private static string OutputTextOf(JsonObject node, string eventName) =>
        node["event"]?[eventName]?["outputText"]?.GetValue<string>() ?? "";

    private static void SetEventText(JsonObject eventNode, string eventName, string? text)
    {
        var target = eventNode[eventName] as JsonObject;
        if (target is null) return;
        target["outputText"] = text ?? "";
    }

    private void CanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragging is null) return;
        var point = e.GetPosition(_canvas);
        var width = _canvas.Bounds.Width > 1 ? _canvas.Bounds.Width : 1;
        var height = _canvas.Bounds.Height > 1 ? _canvas.Bounds.Height : 1;
        var itemWidth = _dragging.View.Bounds.Width;
        var itemHeight = _dragging.View.Bounds.Height;
        var left = Math.Clamp(_dragOriginX + point.X - _dragStart.X, 0, Math.Max(0, width - itemWidth));
        var top = Math.Clamp(_dragOriginY + point.Y - _dragStart.Y, 0, Math.Max(0, height - itemHeight));
        Canvas.SetLeft(_dragging.View, left);
        Canvas.SetTop(_dragging.View, top);
        if (_dragging.Node["baseInfo"] is JsonObject baseInfo)
        {
            baseInfo["xPosition"] = (int)Math.Round(left / Math.Max(1, width - itemWidth) * 1000);
            baseInfo["yPosition"] = (int)Math.Round(top / Math.Max(1, height - itemHeight) * 1000);
        }
    }

    private void CanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = null;
        e.Pointer.Capture(null);
    }

    private void ApplySelected()
    {
        if (_selected is null) return;
        if (_selected.Direction)
        {
            SetDirectionKeys(_selected.Node, "upKeycode", _upBox.Text);
            SetDirectionKeys(_selected.Node, "downKeycode", _downBox.Text);
            SetDirectionKeys(_selected.Node, "leftKeycode", _leftBox.Text);
            SetDirectionKeys(_selected.Node, "rightKeycode", _rightBox.Text);
            var style = _directionStyleBox.Text?.Trim();
            if (!string.IsNullOrEmpty(style)) _selected.Node["style"] = style;
            var directionEvent = _selected.Node["event"] as JsonObject;
            if (directionEvent is not null)
            {
                directionEvent["deadZone"] = ParseInt(_deadZoneBox.Text, 0);
                directionEvent["canLock"] = _lockCheck.IsChecked == true;
                directionEvent["lockThreshold"] = ParseInt(_lockThresholdBox.Text, 30);
                directionEvent["sneak"] = _sneakCheck.IsChecked != false;
                directionEvent["sneakKeycode"] = ParseInt(_sneakKeyBox.Text, 42);
                directionEvent["followOption"] = _followCombo.SelectedIndex switch
                {
                    1 => "FOLLOW",
                    2 => "FIXED",
                    _ => "CENTER_FOLLOW"
                };
            }
        }
        else
        {
            var text = _textBox.Text ?? "";
            _selected.Text = text;
            _selected.Node["text"] = text;
            if (_selected.View.Child is TextBlock block) block.Text = text;
            var style = _styleBox.Text?.Trim();
            if (!string.IsNullOrEmpty(style)) _selected.Node["style"] = style;
            var eventNode = _selected.Node["event"] as JsonObject;
            if (eventNode is null)
            {
                eventNode = new JsonObject();
                _selected.Node["event"] = eventNode;
            }
            _selected.EventName = EventNameOf(_eventCombo.SelectedIndex);
            SetEventKeys(eventNode, _selected.EventName, _keysBox.Text);
            SetEventText(eventNode, _selected.EventName, _outputTextBox.Text);
            eventNode["pointerFollow"] = _followBox.IsChecked == true;
        }
        _status.Text = "已应用到内存，记得保存布局";
    }

    private async Task ImportAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 FCL 布局",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
        });
        var file = files.FirstOrDefault();
        if (file is null) return;
        await using var stream = await file.OpenReadAsync();
        using var reader = new StreamReader(stream);
        LoadJson(await reader.ReadToEndAsync());
        _status.Text = "布局已导入";
    }

    private async Task SaveAsync()
    {
        if (SaveRequested is not null)
        {
            SaveRequested(_root);
            _status.Text = "布局已保存";
            return;
        }
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "保存 FCL 布局",
            SuggestedFileName = "controls.json",
            DefaultExtension = "json",
            FileTypeChoices = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
        });
        if (file is null) return;
        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(_root.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }));
        _status.Text = "布局已保存";
    }

    private void LayoutItems()
    {
        if (_canvas.Bounds.Width <= 1 || _canvas.Bounds.Height <= 1) return;
        var width = _canvas.Bounds.Width;
        var height = _canvas.Bounds.Height;
        foreach (var item in _items)
        {
            var baseInfo = item.Node["baseInfo"] as JsonObject;
            var (w, h) = SizeOf(baseInfo, width, height);
            var x = (int)(baseInfo?["xPosition"]?.GetValue<int>() ?? 500);
            var y = (int)(baseInfo?["yPosition"]?.GetValue<int>() ?? 500);
            item.View.Width = w;
            item.View.Height = h;
            Canvas.SetLeft(item.View, (width - w) * x / 1000);
            Canvas.SetTop(item.View, (height - h) * y / 1000);
        }
    }

    private static (double W, double H) SizeOf(JsonObject? baseInfo, double width, double height)
    {
        if (baseInfo is null) return (100, 100);
        var absolute = baseInfo["sizeType"]?.GetValue<string>() == "ABSOLUTE";
        var pw = baseInfo["percentageWidth"] as JsonObject;
        var ph = baseInfo["percentageHeight"] as JsonObject;
        var w = absolute
            ? baseInfo["absoluteWidth"]?.GetValue<int>() ?? 50
            : (double)(baseInfo["width"]?.GetValue<int>() ?? 120);
        if (!absolute)
        {
            var size = pw?["size"]?.GetValue<int>() ?? 120;
            var reference = pw?["reference"]?.GetValue<string>() ?? "SCREEN_HEIGHT";
            w = (reference == "SCREEN_HEIGHT" ? height : width) * size / 1000;
        }
        var h = w;
        if (baseInfo["direction"] is null && !absolute)
        {
            var size = ph?["size"]?.GetValue<int>() ?? 120;
            var reference = ph?["reference"]?.GetValue<string>() ?? "SCREEN_HEIGHT";
            h = (reference == "SCREEN_HEIGHT" ? height : width) * size / 1000;
        }
        return (Math.Max(20, w), Math.Max(20, h));
    }

    private static string FindPrimaryEvent(JsonObject node)
    {
        var eventNode = node["event"] as JsonObject;
        foreach (var name in new[] { "pressEvent", "clickEvent", "longPressEvent", "doubleClickEvent" })
        {
            var candidate = eventNode?[name] as JsonObject;
            if (candidate is null) continue;
            if (candidate["outputKeycodes"] is JsonArray { Count: > 0 }) return name;
            if (candidate["input"]?.GetValue<bool>() == true) return name;
        }
        return "pressEvent";
    }

    private static string KeysOf(JsonObject node, string eventName, string keyName)
    {
        var keys = node["event"]?[eventName]?[keyName] as JsonArray;
        return keys is null ? "" : string.Join(",", keys.Select(k => k?.GetValue<int>() ?? 0));
    }

    private static string KeysOf(JsonObject node, string keyName)
    {
        var keys = node["event"]?[keyName] as JsonArray;
        return keys is null ? "" : string.Join(",", keys.Select(k => k?.GetValue<int>() ?? 0));
    }

    private static void SetEventKeys(JsonObject node, string eventName, string? text)
    {
        var eventNode = node["event"] as JsonObject;
        if (eventNode is null)
        {
            eventNode = new JsonObject();
            node["event"] = eventNode;
        }
        var target = eventNode[eventName] as JsonObject;
        if (target is null)
        {
            target = new JsonObject();
            eventNode[eventName] = target;
        }
        var list = ParseKeys(text);
        target["outputKeycodes"] = list;
    }

    private static void SetDirectionKeys(JsonObject node, string keyName, string? text)
    {
        var eventNode = node["event"] as JsonObject;
        if (eventNode is null)
        {
            eventNode = new JsonObject();
            node["event"] = eventNode;
        }
        eventNode[keyName] = ParseKeys(text);
    }

    private static int ParseInt(string? text, int fallback) =>
        int.TryParse(text, out var value) ? value : fallback;

    private static JsonArray ParseKeys(string? text)
    {
        var array = new JsonArray();
        foreach (var part in (text ?? "").Split([',', '，', ' '], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part.Trim(), out var key))
                array.Add(key);
        return array;
    }

    private sealed class ControlItem(JsonObject node, bool direction, Border view)
    {
        public JsonObject Node { get; } = node;
        public bool Direction { get; } = direction;
        public Border View { get; } = view;
        public string Text { get; set; } = node["text"]?.GetValue<string>() ?? "";
        public string EventName { get; set; } = "pressEvent";
    }
}
