using Android.Content;
using Android.Graphics;
using Android.Views;
using System.Text.Json;

namespace PCL.Android;

internal sealed class ControlOverlay : View
{
    public Action<int, bool>? KeyEvent;
    public Action<int, int, int, bool>? MouseEvent;
    public Action<int, int, int, int>? PointerEvent;
    public Action<int>? ScrollEvent;
    public Action? ImportRequested;
    public Action? InputRequested;
    public Action<string>? TextEvent;
    public Action<int, int>? GameDown;
    public Action<int, int>? GameMove;
    public Action<int, int, bool>? GameTouch;
    public Action<int, int>? GameUp;

    private readonly List<ControlButtonDef> _buttonDefs = [];
    private readonly List<ControlDirectionDef> _directionDefs = [];
    private readonly List<RectF> _buttonRects = [];
    private readonly List<RectF> _directionRects = [];
    private readonly Dictionary<int, PointerState> _pointers = [];
    private readonly HashSet<int> _downKeys = [];
    private readonly HashSet<int> _downMouseButtons = [];
    private int _pointerX;
    private int _pointerY;
    private int _gamePointerId = -1;
    private int _gameDownX;
    private int _gameDownY;
    private bool _gameMoved;
    private int _importPointer = -1;
    private RectF? _importRect;
    private readonly Dictionary<int, HashSet<int>> _toggled = [];
    private readonly Dictionary<int, long> _lastClickAt = [];
    private readonly Dictionary<string, bool> _visibleGroups = [];
    private readonly Dictionary<int, long> _lastCenterTap = [];
    private ControlDirectionDef? _forwardLock;
    private bool _sneakHeld;
    private int _sneakKeycode = 42;
    private readonly Dictionary<string, ButtonStyle> _buttonStyles = [];
    private readonly Dictionary<string, DirectionStyle> _directionStyles = [];

    private sealed class PointerState
    {
        public int Control = -1;      // button index
        public int Direction = -1;    // direction index
        public bool Follow;
        public bool Moved;
        public bool LongPressFired;
        public bool CanForwardLock;
        public bool CenterTap;
        public bool FollowMoved;
        public RectF? OriginalRect;
        public long DownTime;
        public float DownX;
        public float DownY;
        public Action? LongPressTimer;
        public Action? AutoClickTimer;
    }

    public ControlOverlay(Context context) : base(context)
    {
        SetBackgroundColor(Color.Transparent);
        Focusable = false;
        FocusableInTouchMode = false;
        Clickable = false;
        LoadLayout();
    }

    public void ReloadLayout() => LoadLayout();

    public void ReleaseAll()
    {
        foreach (var state in _pointers.Values.ToArray())
        {
            if (state.LongPressTimer is { } longPressTimer) RemoveCallbacks(longPressTimer);
            if (state.AutoClickTimer is { } autoClickTimer) RemoveCallbacks(autoClickTimer);
            ReleaseControl(state);
        }
        _pointers.Clear();
        ReleaseForwardLock();
        if (_sneakHeld) SendFclKey(_sneakKeycode, false);
        _sneakHeld = false;
        _lastCenterTap.Clear();
        _lastClickAt.Clear();
        foreach (var code in _downKeys.ToArray()) KeyEvent?.Invoke(code, false);
        _downKeys.Clear();
        foreach (var button in _downMouseButtons.ToArray())
            MouseEvent?.Invoke(button, _pointerX, _pointerY, false);
        _downMouseButtons.Clear();
        foreach (var held in _toggled.Values)
            foreach (var key in held)
                SendFclKey(key, false);
        _toggled.Clear();
        _gamePointerId = -1;
        Invalidate();
    }

    public void SendFclKey(int code, bool pressed)
    {
        if (code is >= 1000 and <= 1002)
        {
            // FCL pseudo codes: 1000 left, 1001 middle, 1002 right.
            // GLFW button numbers: left 0, right 1, middle 2.
            var button = code == 1000 ? 0 : code == 1001 ? 2 : 1;
            if (pressed) _downMouseButtons.Add(button);
            else _downMouseButtons.Remove(button);
            MouseEvent?.Invoke(button, _pointerX, _pointerY, pressed);
            return;
        }
        if (code is 1003 or 1004)
        {
            if (pressed) ScrollEvent?.Invoke(code == 1003 ? 1 : -1);
            return;
        }
        if (pressed)
        {
            if (!_downKeys.Add(code)) return;
        }
        else if (!_downKeys.Remove(code))
        {
            return;
        }
        KeyEvent?.Invoke(code, pressed);
    }

    private void MovePointer(int x, int y)
    {
        var dx = x - _pointerX;
        var dy = y - _pointerY;
        _pointerX = x;
        _pointerY = y;
        PointerEvent?.Invoke(x, y, dx, dy);
        Invalidate();
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        if (w <= 0 || h <= 0) return;
        _pointerX = w / 2;
        _pointerY = h / 2;
        LayoutControls(w, h);
        Invalidate();
    }

    private void LayoutControls(int screenWidth, int screenHeight)
    {
        if (screenWidth <= 0 || screenHeight <= 0) return;
        var density = Resources?.DisplayMetrics?.Density ?? 1;
        _buttonRects.Clear();
        foreach (var definition in _buttonDefs)
            _buttonRects.Add(IsGroupVisible(definition.GroupId)
                ? ResolveRect(definition.BaseInfo, screenWidth, screenHeight, density, false)
                : new RectF());
        _directionRects.Clear();
        foreach (var definition in _directionDefs)
            _directionRects.Add(IsGroupVisible(definition.GroupId)
                ? ResolveRect(definition.BaseInfo, screenWidth, screenHeight, density, true)
                : new RectF());
    }

    private bool IsGroupVisible(string groupId) =>
        string.IsNullOrEmpty(groupId) || !_visibleGroups.TryGetValue(groupId, out var visible) || visible;

    private static RectF ResolveRect(BaseInfo info, int screenWidth, int screenHeight, float density, bool square)
    {
        var width = info.SizeType == "ABSOLUTE"
            ? (int)(info.AbsoluteWidth * density)
            : (int)((info.PercentageWidthReference == "SCREEN_HEIGHT" ? screenHeight : screenWidth)
                    * info.PercentageWidth / 1000f);
        var height = square
            ? width
            : info.SizeType == "ABSOLUTE"
                ? (int)(info.AbsoluteHeight * density)
                : (int)((info.PercentageHeightReference == "SCREEN_HEIGHT" ? screenHeight : screenWidth)
                        * info.PercentageHeight / 1000f);
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        var left = (int)((screenWidth - width) * info.XPosition / 1000f);
        var top = (int)((screenHeight - height) * info.YPosition / 1000f);
        return new RectF(left, top, left + width, top + height);
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        for (var i = 0; i < _buttonRects.Count; i++)
            if (!_buttonRects[i].IsEmpty)
                DrawButton(canvas, _buttonRects[i], _buttonDefs[i], IsButtonPressed(i));
        for (var i = 0; i < _directionRects.Count; i++)
            if (!_directionRects[i].IsEmpty)
                DrawDirection(canvas, _directionRects[i], _directionDefs[i], DirectionKnob(i));

        var paint = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(180, 255, 255, 255) };
        canvas.DrawCircle(_pointerX, _pointerY, 7, paint);
    }

    private bool IsButtonPressed(int index) =>
        _pointers.Values.Any(state => state.Control == index);

    private PointF DirectionKnob(int index)
    {
        foreach (var state in _pointers.Values)
        {
            if (state.Direction != index) continue;
            var rect = _directionRects[index];
            var radius = Math.Min(rect.Width(), rect.Height()) * 0.26f;
            var dx = state.Follow ? state.DownX - rect.CenterX() : 0;
            var dy = state.Follow ? state.DownY - rect.CenterY() : 0;
            var length = MathF.Sqrt(dx * dx + dy * dy);
            var limit = Math.Min(rect.Width(), rect.Height()) * 0.62f;
            if (length > limit && length > 0)
            {
                dx *= limit / length;
                dy *= limit / length;
            }
            return new PointF(rect.CenterX() + dx, rect.CenterY() + dy);
        }
        return new PointF(_directionRects[index].CenterX(), _directionRects[index].CenterY());
    }

    private void DrawButton(Canvas canvas, RectF rect, ControlButtonDef definition, bool pressed)
    {
        var style = definition.Style;
        var density = Resources?.DisplayMetrics?.Density ?? 1;
        var radius = Math.Max(0, Math.Min(pressed ? style.CornerRadiusPressed : style.CornerRadius,
            rect.Height() / 2f));
        var fill = new Paint(PaintFlags.AntiAlias)
        {
            Color = ToColor(pressed ? style.FillColorPressed : style.FillColor)
        };
        canvas.DrawRoundRect(rect, radius, radius, fill);
        var strokeWidth = Math.Max(0, pressed ? style.StrokeWidthPressed : style.StrokeWidth);
        if (strokeWidth > 0)
        {
            var stroke = new Paint(PaintFlags.AntiAlias)
            {
                Color = ToColor(pressed ? style.StrokeColorPressed : style.StrokeColor),
                StrokeWidth = strokeWidth * density * 0.35f
            };
            stroke.SetStyle(Paint.Style.Stroke);
            canvas.DrawRoundRect(rect, radius, radius, stroke);
        }
        var textSize = Math.Min(
            Math.Min(rect.Width(), rect.Height()) * 0.6f,
            Math.Max(6f, (pressed ? style.TextSizePressed : style.TextSize) * density * 1.2f));
        var text = new Paint(PaintFlags.AntiAlias)
        {
            Color = ToColor(pressed ? style.TextColorPressed : style.TextColor),
            TextSize = textSize,
            TextAlign = Paint.Align.Center
        };
        var baseline = rect.CenterY() - (text.Descent() + text.Ascent()) / 2f;
        canvas.DrawText(definition.Text, rect.CenterX(), baseline, text);
    }

    private static Color ToColor(int argb) => Color.Argb(
        (argb >> 24) & 0xFF, (argb >> 16) & 0xFF, (argb >> 8) & 0xFF, argb & 0xFF);

    private static void DrawDirection(Canvas canvas, RectF rect, ControlDirectionDef definition, PointF knob)
    {
        var centerX = rect.CenterX();
        var centerY = rect.CenterY();
        var radius = Math.Min(rect.Width(), rect.Height()) / 2f - 2;
        var style = definition.Style;
        var background = new Paint(PaintFlags.AntiAlias) { Color = ToColor(style.BgFillColor) };
        canvas.DrawCircle(centerX, centerY, radius, background);
        var stroke = new Paint(PaintFlags.AntiAlias)
        {
            Color = ToColor(style.BgStrokeColor),
            StrokeWidth = Math.Max(1f, style.BgStrokeWidth * 0.18f)
        };
        stroke.SetStyle(Paint.Style.Stroke);
        canvas.DrawCircle(centerX, centerY, radius, stroke);

        var rockerRadius = Math.Max(8f, radius * Math.Clamp(style.RockerSize / 1000f, 0.18f, 0.55f));
        canvas.DrawCircle(knob.X, knob.Y, rockerRadius, new Paint(PaintFlags.AntiAlias) { Color = ToColor(style.RockerFillColor) });
        var rockerStroke = new Paint(PaintFlags.AntiAlias)
        {
            Color = ToColor(style.RockerStrokeColor),
            StrokeWidth = Math.Max(1f, style.RockerStrokeWidth * 0.18f)
        };
        rockerStroke.SetStyle(Paint.Style.Stroke);
        canvas.DrawCircle(knob.X, knob.Y, rockerRadius, rockerStroke);

        var arrow = new Paint(PaintFlags.AntiAlias)
        {
            Color = Color.Argb(210, 245, 248, 252),
            TextSize = radius * 0.28f,
            TextAlign = Paint.Align.Center
        };
        canvas.DrawText("▲", centerX, centerY - radius * 0.52f, arrow);
        canvas.DrawText("▼", centerX, centerY + radius * 0.62f, arrow);
        canvas.DrawText("◀", centerX - radius * 0.58f, centerY + arrow.TextSize * 0.35f, arrow);
        canvas.DrawText("▶", centerX + radius * 0.58f, centerY + arrow.TextSize * 0.35f, arrow);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null) return false;
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
            case MotionEventActions.PointerDown:
                OnPointerDown(e);
                return true;
            case MotionEventActions.Move:
                OnPointerMove(e);
                return true;
            case MotionEventActions.Up:
            case MotionEventActions.PointerUp:
                OnPointerUp(e);
                return true;
            case MotionEventActions.Cancel:
                ReleaseAll();
                return true;
        }
        return true;
    }

    private void OnPointerDown(MotionEvent e)
    {
        var index = e.ActionIndex;
        var pointerId = e.GetPointerId(index);
        var x = e.GetX(index);
        var y = e.GetY(index);
        for (var i = _buttonRects.Count - 1; i >= 0; i--)
        {
            if (_buttonRects[i].IsEmpty || !_buttonRects[i].Contains(x, y)) continue;
            _pointerX = (int)x;
            _pointerY = (int)y;
            var state = new PointerState
            {
                Control = i,
                Follow = _buttonDefs[i].PointerFollow,
                DownX = x,
                DownY = y,
                DownTime = global::Android.OS.SystemClock.ElapsedRealtime()
            };
            _pointers[pointerId] = state;
            var definition = _buttonDefs[i];
            SendEvent(definition.Press, true);
            ApplyActions(definition.Press);
            if (definition.LongPress.Keys.Count > 0)
            {
                state.LongPressTimer = () =>
                {
                    if (!_pointers.TryGetValue(pointerId, out var current) || !ReferenceEquals(current, state) || state.Moved)
                        return;
                    state.LongPressFired = true;
                    SendEvent(definition.LongPress, true);
                    ApplyActions(definition.LongPress);
                };
                PostDelayed(state.LongPressTimer, 400);
            }
            if (definition.Press.AutoClick)
            {
                state.AutoClickTimer = () =>
                {
                    if (!_pointers.TryGetValue(pointerId, out var current) || !ReferenceEquals(current, state))
                        return;
                    SendEvent(definition.Press, false);
                    SendEvent(definition.Press, true);
                    PostDelayed(state.AutoClickTimer, 20);
                };
                PostDelayed(state.AutoClickTimer, 20);
            }
            if (state.Follow) MovePointer((int)x, (int)y);
            Invalidate();
            return;
        }
        for (var i = _directionRects.Count - 1; i >= 0; i--)
        {
            if (_directionRects[i].IsEmpty || !_directionRects[i].Contains(x, y)) continue;
            ReleaseForwardLock();
            var state = new PointerState
            {
                Direction = i,
                Follow = true,
                DownX = x,
                DownY = y,
                DownTime = global::Android.OS.SystemClock.ElapsedRealtime()
            };
            _pointers[pointerId] = state;
            var rect = _directionRects[i];
            var definition = _directionDefs[i];
            var distance = Math.Abs(x - rect.CenterX()) + Math.Abs(y - rect.CenterY());
            var insideKnob = distance < Math.Min(rect.Width(), rect.Height()) * 0.28f;
            state.CenterTap = definition.Sneak && insideKnob &&
                              definition.FollowOption != "FIXED";
            if (state.CenterTap) HandleCenterTap(i);
            else if (definition.FollowOption == "FOLLOW")
            {
                state.OriginalRect = rect;
                state.FollowMoved = true;
                var shiftX = x - rect.CenterX();
                var shiftY = y - rect.CenterY();
                _directionRects[i] = new RectF(rect.Left + shiftX, rect.Top + shiftY,
                    rect.Right + shiftX, rect.Bottom + shiftY);
            }
            UpdateDirection(state, x, y);
            Invalidate();
            return;
        }
        if (_gamePointerId < 0)
        {
            _gamePointerId = pointerId;
            _gameDownX = (int)x;
            _gameDownY = (int)y;
            _gameMoved = false;
            GameDown?.Invoke((int)x, (int)y);
        }
    }

    private void OnPointerMove(MotionEvent e)
    {
        for (var index = 0; index < e.PointerCount; index++)
        {
            var pointerId = e.GetPointerId(index);
            var x = e.GetX(index);
            var y = e.GetY(index);
            if (_pointers.TryGetValue(pointerId, out var state))
            {
                if (state.Control >= 0)
                {
                    if (Math.Abs(x - state.DownX) + Math.Abs(y - state.DownY) > 12)
                    {
                        state.Moved = true;
                        if (state.LongPressTimer is { } longPressTimer)
                        {
                            RemoveCallbacks(longPressTimer);
                            state.LongPressTimer = null;
                        }
                    }
                    if (state.Follow) MovePointer((int)x, (int)y);
                }
                else if (state.Direction >= 0)
                {
                    state.DownX = x;
                    state.DownY = y;
                    UpdateDirection(state, x, y);
                }
                continue;
            }
            if (pointerId == _gamePointerId)
            {
                if (Math.Abs(x - _gameDownX) + Math.Abs(y - _gameDownY) > 12) _gameMoved = true;
                GameMove?.Invoke((int)x, (int)y);
            }
        }
    }

    private void OnPointerUp(MotionEvent e)
    {
        var index = e.ActionIndex;
        var pointerId = e.GetPointerId(index);
        var x = e.GetX(index);
        var y = e.GetY(index);
        if (_pointers.Remove(pointerId, out var state))
        {
            if (state.LongPressTimer is { } longPressTimer) RemoveCallbacks(longPressTimer);
            if (state.AutoClickTimer is { } autoClickTimer) RemoveCallbacks(autoClickTimer);
            if (state.Control >= 0 && state.LongPressFired)
                SendEvent(_buttonDefs[state.Control].LongPress, false);
            ReleaseControl(state);
            if (state.Control >= 0 && !state.Moved && !state.LongPressFired &&
                global::Android.OS.SystemClock.ElapsedRealtime() - state.DownTime < 400)
                HandleClick(state.Control);
            Invalidate();
            return;
        }
        if (pointerId == _gamePointerId)
        {
            if (!_gameMoved)
            {
                var tapX = (int)x;
                var tapY = (int)y;
                GameTouch?.Invoke(tapX, tapY, true);
                PostDelayed(() => GameTouch?.Invoke(tapX, tapY, false), 33);
            }
            else
            {
                GameUp?.Invoke((int)x, (int)y);
            }
            _gamePointerId = -1;
        }
    }

    private void HandleClick(int index)
    {
        var definition = _buttonDefs[index];
        var now = global::Android.OS.SystemClock.ElapsedRealtime();
        if (_lastClickAt.TryGetValue(index, out var last) && now - last <= 400)
        {
            _lastClickAt.Remove(index);
            ApplyActions(definition.DoubleClick);
            ExecuteActions(definition.DoubleClick);
            if (definition.DoubleClick.Keys.Count > 0)
            {
                foreach (var key in definition.DoubleClick.Keys)
                {
                    SendFclKey(key, true);
                    SendFclKey(key, false);
                }
            }
            return;
        }
        _lastClickAt[index] = now;
        var click = definition.Click;
        ApplyActions(click);
        ExecuteActions(click);
        if (click.Keys.Count == 0) return;
        // Mouse buttons are already held by Press/Release. Never run the click
        // action for them: AutoKeep would press the button a second time and
        // leave it held forever.
        if (click.Keys.Any(key => key is >= 1000 and <= 1002)) return;
        if (click.AutoKeep)
        {
            if (_toggled.Remove(index, out var held))
            {
                foreach (var key in held) SendFclKey(key, false);
            }
            else
            {
                var set = new HashSet<int>();
                foreach (var key in click.Keys)
                {
                    set.Add(key);
                    SendFclKey(key, true);
                }
                _toggled[index] = set;
            }
            return;
        }
        foreach (var key in click.Keys)
        {
            SendFclKey(key, true);
            SendFclKey(key, false);
        }
    }

    private void ApplyActions(EventDef definition)
    {
        foreach (var binding in definition.BindGroups)
        {
            var groupId = binding;
            var mode = "";
            var separator = binding.IndexOf(':');
            if (separator >= 0)
            {
                groupId = binding[..separator];
                mode = binding[(separator + 1)..];
            }
            if (!_visibleGroups.TryGetValue(groupId, out var visible)) continue;
            _visibleGroups[groupId] = mode switch
            {
                "show" => true,
                "hide" => false,
                _ => !visible
            };
            LayoutControls(Width, Height);
            Invalidate();
        }
    }

    private void ReleaseControl(PointerState state)
    {
        if (state.Control >= 0)
        {
            SendEvent(_buttonDefs[state.Control].Press, false);
        }
        else if (state.Direction >= 0)
        {
            RestoreFollowRect(state);
            var definition = _directionDefs[state.Direction];
            if (state.CanForwardLock && !state.CenterTap)
            {
                _forwardLock = definition;
                foreach (var key in definition.Up) SendFclKey(key, true);
            }
            else
            {
                UpdateDirectionKeys(state, new HashSet<int>());
            }
        }
    }

    private void RestoreFollowRect(PointerState state)
    {
        if (!state.FollowMoved || state.OriginalRect is not { } original || state.Direction < 0) return;
        _directionRects[state.Direction] = original;
        state.FollowMoved = false;
        state.OriginalRect = null;
    }

    private void ReleaseForwardLock()
    {
        if (_forwardLock is not { } definition) return;
        foreach (var key in definition.Up) SendFclKey(key, false);
        var index = _directionDefs.IndexOf(definition);
        if (index >= 0) _directionKeys.Remove(index);
        _forwardLock = null;
    }

    private void HandleCenterTap(int index)
    {
        var now = global::Android.OS.SystemClock.ElapsedRealtime();
        if (_lastCenterTap.TryGetValue(index, out var last) && now - last < 350)
        {
            _lastCenterTap.Remove(index);
            _sneakHeld = !_sneakHeld;
            _sneakKeycode = _directionDefs[index].SneakKeycode;
            SendFclKey(_sneakKeycode, _sneakHeld);
        }
        else
        {
            _lastCenterTap[index] = now;
        }
    }

    private void UpdateDirection(PointerState state, float x, float y)
    {
        var definition = _directionDefs[state.Direction];
        var rect = _directionRects[state.Direction];
        var next = new HashSet<int>();
        if (definition.Style.StyleType == "BUTTON")
        {
            var thirdWidth = Math.Max(1f, rect.Width() / 3f);
            var thirdHeight = Math.Max(1f, rect.Height() / 3f);
            var localX = x - rect.Left;
            var localY = y - rect.Top;
            var column = localX < thirdWidth ? 0 : localX > thirdWidth * 2 ? 2 : 1;
            var row = localY < thirdHeight ? 0 : localY > thirdHeight * 2 ? 2 : 1;
            if (row == 0) foreach (var key in definition.Up) next.Add(key);
            if (row == 2) foreach (var key in definition.Down) next.Add(key);
            if (column == 0) foreach (var key in definition.Left) next.Add(key);
            if (column == 2) foreach (var key in definition.Right) next.Add(key);
            state.CanForwardLock = false;
            UpdateDirectionKeys(state, next);
            Invalidate();
            return;
        }

        var dx = x - rect.CenterX();
        var dy = y - rect.CenterY();
        var radius = Math.Max(1f, Math.Min(rect.Width(), rect.Height()) / 2f);
        var deadZone = radius * Math.Max(0.08f, definition.DeadZone / 100f);
        if (dy < -deadZone) foreach (var key in definition.Up) next.Add(key);
        if (dy > deadZone) foreach (var key in definition.Down) next.Add(key);
        if (dx < -deadZone) foreach (var key in definition.Left) next.Add(key);
        if (dx > deadZone) foreach (var key in definition.Right) next.Add(key);
        var ratio = Math.Min(1f, (float)Math.Sqrt(dx * dx + dy * dy) / radius);
        state.CanForwardLock = definition.CanLock && dy < -deadZone && ratio >= definition.LockThreshold / 100f;
        UpdateDirectionKeys(state, next);
        Invalidate();
    }

    private readonly Dictionary<int, HashSet<int>> _directionKeys = [];

    private void UpdateDirectionKeys(PointerState state, HashSet<int> next)
    {
        if (!_directionKeys.TryGetValue(state.Direction, out var current))
        {
            current = [];
            _directionKeys[state.Direction] = current;
        }
        foreach (var key in current.ToArray())
        {
            if (!next.Contains(key))
            {
                current.Remove(key);
                SendFclKey(key, false);
            }
        }
        foreach (var key in next)
        {
            if (current.Add(key)) SendFclKey(key, true);
        }
    }

    private void SendEvent(EventDef definition, bool pressed)
    {
        if (pressed) ExecuteActions(definition);
        foreach (var key in definition.Keys) SendFclKey(key, pressed);
    }

    private void ExecuteActions(EventDef definition)
    {
        if (definition.OpenMenu)
        {
            SendFclKey(1, true);
            SendFclKey(1, false);
        }
        if (!string.IsNullOrEmpty(definition.OutputText))
            TextEvent?.Invoke(definition.OutputText);
        if (definition.Input || definition.QuickInput)
            InputRequested?.Invoke();
        if (definition.SwitchTouchMode || definition.SwitchMouseMode)
            global::Android.Util.Log.Warn("WMCL.CONTROLS", "unsupported FCL action: switch touch/mouse mode");
    }

    private void LoadLayout()
    {
        _buttonDefs.Clear();
        _directionDefs.Clear();
        _buttonRects.Clear();
        _directionRects.Clear();
        _visibleGroups.Clear();
        _buttonStyles.Clear();
        _directionStyles.Clear();
        try
        {
            string? json = null;
            if (Context is not null)
            {
                // Prefer the active layout picked in PCL settings. It lives in the
                // app-specific external data directory shared by both processes.
                var external = Context.GetExternalFilesDir(null)?.AbsolutePath;
                if (external is not null)
                {
                    var active = System.IO.Path.Combine(external, "pcl", "data", "Controls", "active.json");
                    if (System.IO.File.Exists(active)) json = System.IO.File.ReadAllText(active);
                }
                var custom = System.IO.Path.Combine(Context.FilesDir!.AbsolutePath, "controls", "current.json");
                if (json is null && System.IO.File.Exists(custom))
                    json = System.IO.File.ReadAllText(custom);
            }
            if (json is null)
            {
                using var stream = Context?.Assets?.Open("controls/default.json");
                if (stream is null) return;
                using var reader = new System.IO.StreamReader(stream);
                json = reader.ReadToEnd();
            }
            ApplyLayoutJson(json);
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Error("WMCL.CONTROLS", exception.ToString());
        }
    }

    public void ApplyLayoutJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("buttonStyles", out var styles))
                foreach (var style in styles.EnumerateArray())
                {
                    var parsed = ButtonStyle.Parse(style);
                    _buttonStyles[parsed.Name] = parsed;
                }
            if (document.RootElement.TryGetProperty("directionStyles", out var directionStyles))
                foreach (var style in directionStyles.EnumerateArray())
                {
                    var parsed = DirectionStyle.Parse(style);
                    _directionStyles[parsed.Name] = parsed;
                }
            if (!document.RootElement.TryGetProperty("viewGroups", out var groups)) return;
            foreach (var group in groups.EnumerateArray())
            {
                var groupId = group.TryGetProperty("id", out var idElement)
                    ? idElement.GetString() ?? ""
                    : Guid.NewGuid().ToString("N");
                var visible = !group.TryGetProperty("visibility", out var visibility) ||
                              !string.Equals(visibility.GetString(), "INVISIBLE", StringComparison.OrdinalIgnoreCase);
                _visibleGroups[groupId] = visible;
                if (!group.TryGetProperty("viewData", out var data)) continue;
                if (data.TryGetProperty("buttonList", out var buttons))
                    foreach (var button in buttons.EnumerateArray())
                    {
                        var def = ControlButtonDef.Parse(button, _buttonStyles);
                        if (def is null) continue;
                        def.GroupId = groupId;
                        _buttonDefs.Add(def);
                    }
                if (data.TryGetProperty("directionList", out var directions))
                    foreach (var direction in directions.EnumerateArray())
                    {
                        var def = ControlDirectionDef.Parse(direction, _directionStyles);
                        if (def is null) continue;
                        def.GroupId = groupId;
                        _directionDefs.Add(def);
                    }
            }
            LayoutControls(Width, Height);
            Invalidate();
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Error("WMCL.CONTROLS", "layout parse failed: " + exception);
        }
    }

}

internal sealed class BaseInfo
{
    public string VisibilityType = "ALWAYS";
    public int XPosition;
    public int YPosition;
    public string SizeType = "PERCENTAGE";
    public int AbsoluteWidth = 50;
    public int AbsoluteHeight = 50;
    public string PercentageWidthReference = "SCREEN_WIDTH";
    public int PercentageWidth = 50;
    public string PercentageHeightReference = "SCREEN_WIDTH";
    public int PercentageHeight = 50;

    public static BaseInfo Parse(JsonElement element)
    {
        var info = new BaseInfo();
        if (element.TryGetProperty("visibilityType", out var visibility)) info.VisibilityType = visibility.GetString() ?? "ALWAYS";
        if (element.TryGetProperty("xPosition", out var x)) info.XPosition = x.GetInt32();
        if (element.TryGetProperty("yPosition", out var y)) info.YPosition = y.GetInt32();
        if (element.TryGetProperty("sizeType", out var sizeType)) info.SizeType = sizeType.GetString() ?? "PERCENTAGE";
        if (element.TryGetProperty("absoluteWidth", out var aw)) info.AbsoluteWidth = aw.GetInt32();
        if (element.TryGetProperty("absoluteHeight", out var ah)) info.AbsoluteHeight = ah.GetInt32();
        if (element.TryGetProperty("percentageWidth", out var pw))
        {
            if (pw.TryGetProperty("reference", out var reference)) info.PercentageWidthReference = reference.GetString() ?? "SCREEN_WIDTH";
            if (pw.TryGetProperty("size", out var size)) info.PercentageWidth = size.GetInt32();
        }
        if (element.TryGetProperty("percentageHeight", out var ph))
        {
            if (ph.TryGetProperty("reference", out var reference)) info.PercentageHeightReference = reference.GetString() ?? "SCREEN_WIDTH";
            if (ph.TryGetProperty("size", out var size)) info.PercentageHeight = size.GetInt32();
        }
        return info;
    }
}

internal sealed class ButtonStyle
{
    public string Name = "Default";
    public int TextColor = -1;
    public int TextColorPressed = -1;
    public float TextSize = 12;
    public float TextSizePressed = 12;
    public int StrokeColor = -12303292;
    public int StrokeColorPressed = -12303292;
    public float StrokeWidth = 8;
    public float StrokeWidthPressed = 8;
    public float CornerRadius = 100;
    public float CornerRadiusPressed = 100;
    public int FillColor = 0;
    public int FillColorPressed = -3355444;

    public static ButtonStyle Default { get; } = new();

    public static ButtonStyle Parse(JsonElement element)
    {
        var style = new ButtonStyle();
        if (element.TryGetProperty("name", out var name)) style.Name = name.GetString() ?? "Default";
        style.TextColor = ReadColor(element, "textColor", style.TextColor);
        style.TextColorPressed = ReadColor(element, "textColorPressed", style.TextColor);
        style.TextSize = ReadFloat(element, "textSize", style.TextSize);
        style.TextSizePressed = ReadFloat(element, "textSizePressed", style.TextSize);
        style.StrokeColor = ReadColor(element, "strokeColor", style.StrokeColor);
        style.StrokeColorPressed = ReadColor(element, "strokeColorPressed", style.StrokeColor);
        style.StrokeWidth = ReadFloat(element, "strokeWidth", style.StrokeWidth);
        style.StrokeWidthPressed = ReadFloat(element, "strokeWidthPressed", style.StrokeWidth);
        style.CornerRadius = ReadFloat(element, "cornerRadius", style.CornerRadius);
        style.CornerRadiusPressed = ReadFloat(element, "cornerRadiusPressed", style.CornerRadius);
        style.FillColor = ReadColor(element, "fillColor", style.FillColor);
        style.FillColorPressed = ReadColor(element, "fillColorPressed", style.FillColor);
        return style;
    }

    private static int ReadColor(JsonElement element, string name, int fallback) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt32(out var color) ? color : fallback;

    private static float ReadFloat(JsonElement element, string name, float fallback) =>
        element.TryGetProperty(name, out var value) && value.TryGetDouble(out var number) ? (float)number : fallback;
}

internal sealed class DirectionStyle
{
    public string Name = "Default";
    public string StyleType = "ROCKER";
    public float RockerSize = 400;
    public float BgCornerRadius = 500;
    public float BgStrokeWidth = 20;
    public int BgStrokeColor = -12303292;
    public int BgFillColor = -2013265920;
    public float RockerCornerRadius = 500;
    public float RockerStrokeWidth = 10;
    public int RockerStrokeColor = -12303292;
    public int RockerFillColor = -7829368;

    public static DirectionStyle Default { get; } = new();

    public static DirectionStyle Parse(JsonElement element)
    {
        var style = new DirectionStyle();
        if (element.TryGetProperty("name", out var name)) style.Name = name.GetString() ?? "Default";
        if (element.TryGetProperty("styleType", out var type)) style.StyleType = type.GetString() ?? "ROCKER";
        if (element.TryGetProperty("rockerStyle", out var rocker))
        {
            style.RockerSize = ReadFloat(rocker, "rockerSize", style.RockerSize);
            style.BgCornerRadius = ReadFloat(rocker, "bgCornerRadius", style.BgCornerRadius);
            style.BgStrokeWidth = ReadFloat(rocker, "bgStrokeWidth", style.BgStrokeWidth);
            style.BgStrokeColor = ReadInt(rocker, "bgStrokeColor", style.BgStrokeColor);
            style.BgFillColor = ReadInt(rocker, "bgFillColor", style.BgFillColor);
            style.RockerCornerRadius = ReadFloat(rocker, "rockerCornerRadius", style.RockerCornerRadius);
            style.RockerStrokeWidth = ReadFloat(rocker, "rockerStrokeWidth", style.RockerStrokeWidth);
            style.RockerStrokeColor = ReadInt(rocker, "rockerStrokeColor", style.RockerStrokeColor);
            style.RockerFillColor = ReadInt(rocker, "rockerFillColor", style.RockerFillColor);
        }
        return style;
    }

    private static float ReadFloat(JsonElement element, string name, float fallback) =>
        element.TryGetProperty(name, out var value) && value.TryGetDouble(out var number) ? (float)number : fallback;

    private static int ReadInt(JsonElement element, string name, int fallback) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : fallback;
}

internal sealed class EventDef
{
    public bool AutoKeep;
    public bool AutoClick;
    public bool Input;
    public bool OpenMenu;
    public bool SwitchTouchMode;
    public bool SwitchMouseMode;
    public bool QuickInput;
    public string OutputText = "";
    public List<int> Keys = [];
    public List<string> BindGroups = [];

    public static EventDef Parse(JsonElement element)
    {
        var definition = new EventDef();
        if (element.TryGetProperty("autoKeep", out var autoKeep)) definition.AutoKeep = autoKeep.GetBoolean();
        if (element.TryGetProperty("autoClick", out var autoClick)) definition.AutoClick = autoClick.GetBoolean();
        if (element.TryGetProperty("input", out var input)) definition.Input = input.GetBoolean();
        if (element.TryGetProperty("openMenu", out var openMenu)) definition.OpenMenu = openMenu.GetBoolean();
        if (element.TryGetProperty("switchTouchMode", out var switchTouch)) definition.SwitchTouchMode = switchTouch.GetBoolean();
        if (element.TryGetProperty("switchMouseMode", out var switchMouse)) definition.SwitchMouseMode = switchMouse.GetBoolean();
        if (element.TryGetProperty("quickInput", out var quickInput)) definition.QuickInput = quickInput.GetBoolean();
        if (element.TryGetProperty("outputText", out var outputText)) definition.OutputText = outputText.GetString() ?? "";
        if (element.TryGetProperty("outputKeycodes", out var keys))
            foreach (var key in keys.EnumerateArray()) definition.Keys.Add(key.GetInt32());
        if (element.TryGetProperty("bindViewGroup", out var bindGroups))
            foreach (var group in bindGroups.EnumerateArray())
            {
                var value = group.GetString();
                if (!string.IsNullOrWhiteSpace(value)) definition.BindGroups.Add(value);
            }
        return definition;
    }
}

internal sealed class ControlButtonDef
{
    public string Text = "";
    public string GroupId = "";
    public BaseInfo BaseInfo = new();
    public ButtonStyle Style = ButtonStyle.Default;
    public bool PointerFollow;
    public EventDef Press = new();
    public EventDef Click = new();
    public EventDef LongPress = new();
    public EventDef DoubleClick = new();

    public static ControlButtonDef? Parse(JsonElement element, IReadOnlyDictionary<string, ButtonStyle>? styles = null)
    {
        if (!element.TryGetProperty("baseInfo", out var baseInfo)) return null;
        var definition = new ControlButtonDef
        {
            BaseInfo = BaseInfo.Parse(baseInfo),
            Text = element.TryGetProperty("text", out var text) ? text.GetString() ?? "" : ""
        };
        if (element.TryGetProperty("style", out var styleElement))
        {
            if (styleElement.ValueKind == JsonValueKind.String &&
                styles is not null &&
                styles.TryGetValue(styleElement.GetString() ?? "", out var named))
            {
                definition.Style = named;
            }
            else if (styleElement.ValueKind == JsonValueKind.Object)
            {
                definition.Style = ButtonStyle.Parse(styleElement);
            }
        }
        else if (styles is not null && styles.TryGetValue("Default", out var defaultStyle))
        {
            definition.Style = defaultStyle;
        }
        if (element.TryGetProperty("event", out var evt))
        {
            if (evt.TryGetProperty("pointerFollow", out var pointerFollow)) definition.PointerFollow = pointerFollow.GetBoolean();
            if (evt.TryGetProperty("pressEvent", out var press)) definition.Press = EventDef.Parse(press);
            if (evt.TryGetProperty("clickEvent", out var click)) definition.Click = EventDef.Parse(click);
            if (evt.TryGetProperty("longPressEvent", out var longPress)) definition.LongPress = EventDef.Parse(longPress);
            if (evt.TryGetProperty("doubleClickEvent", out var doubleClick)) definition.DoubleClick = EventDef.Parse(doubleClick);
        }
        return definition;
    }
}

internal sealed class ControlDirectionDef
{
    public string GroupId = "";
    public BaseInfo BaseInfo = new();
    public DirectionStyle Style = DirectionStyle.Default;
    public List<int> Up = [];
    public List<int> Down = [];
    public List<int> Left = [];
    public List<int> Right = [];
    public int DeadZone = 0;
    public bool CanLock;
    public int LockThreshold = 30;
    public string FollowOption = "CENTER_FOLLOW";
    public bool Sneak = true;
    public int SneakKeycode = 42;

    public static ControlDirectionDef? Parse(JsonElement element, IReadOnlyDictionary<string, DirectionStyle>? styles = null)
    {
        if (!element.TryGetProperty("baseInfo", out var baseInfo)) return null;
        var definition = new ControlDirectionDef { BaseInfo = BaseInfo.Parse(baseInfo) };
        if (element.TryGetProperty("style", out var styleElement))
        {
            if (styleElement.ValueKind == JsonValueKind.String &&
                styles is not null &&
                styles.TryGetValue(styleElement.GetString() ?? "", out var named))
                definition.Style = named;
            else if (styleElement.ValueKind == JsonValueKind.Object)
                definition.Style = DirectionStyle.Parse(styleElement);
        }
        else if (styles is not null && styles.TryGetValue("Default", out var defaultStyle))
            definition.Style = defaultStyle;
        if (!element.TryGetProperty("event", out var evt)) return definition;
        ReadKeycodes(evt, "upKeycode", definition.Up);
        ReadKeycodes(evt, "downKeycode", definition.Down);
        ReadKeycodes(evt, "leftKeycode", definition.Left);
        ReadKeycodes(evt, "rightKeycode", definition.Right);
        if (evt.TryGetProperty("deadZone", out var deadZone) && deadZone.TryGetInt32(out var deadZoneValue))
            definition.DeadZone = deadZoneValue;
        if (evt.TryGetProperty("followOption", out var followOption))
            definition.FollowOption = followOption.GetString() ?? "CENTER_FOLLOW";
        if (evt.TryGetProperty("canLock", out var canLock)) definition.CanLock = canLock.GetBoolean();
        if (evt.TryGetProperty("lockThreshold", out var lockThreshold) && lockThreshold.TryGetInt32(out var thresholdValue))
            definition.LockThreshold = thresholdValue;
        if (evt.TryGetProperty("sneak", out var sneak)) definition.Sneak = sneak.GetBoolean();
        if (evt.TryGetProperty("sneakKeycode", out var sneakKey) && sneakKey.TryGetInt32(out var sneakValue))
            definition.SneakKeycode = sneakValue;
        return definition;
    }

    private static void ReadKeycodes(JsonElement element, string name, List<int> target)
    {
        if (element.TryGetProperty(name, out var values))
            foreach (var value in values.EnumerateArray()) target.Add(value.GetInt32());
    }
}
