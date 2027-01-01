using Godot;

namespace Sertz.Godot.Ui;

/// <summary>
/// 안드로이드·터치스크린 전용 멀티터치 가상 패드.
/// - 좌측 하단: 8방향 가상 스틱 (move_left/right/up/down)
/// - 우측 하단: 공격(J), 대시/저스트 회피(Space), Q/E/R/F 4스킬, V 버서커 각성
/// - PC(비터치 환경)에서는 자동으로 숨겨져 HUD를 깔끔하게 유지한다.
/// </summary>
public partial class VirtualTouchControls : Control
{
    public static bool MobileRendering { get; } = OS.HasFeature("mobile") || OS.HasFeature("android") ||
        OS.HasFeature("ios") || OS.GetCmdlineUserArgs().Contains("--simulate-mobile");
    public static bool Enabled => MobileRendering;

    private readonly record struct TouchActionButton(
        string ActionName,
        string Label,
        Vector2 OffsetFromBottomRight,
        float Radius,
        Color AccentColor
    );

    private static readonly TouchActionButton[] ActionButtons =
    [
        new("attack", "공격", new(-136, -117), 68, new Color("ff737c")),
        new("dash", "회피", new(-278, -82), 54, new Color("59d3fa")),
        new("skill_1", "열상", new(-326, -210), 46, new Color("fa5865")),
        new("skill_2", "낙인", new(-246, -302), 46, new Color("5ad2ff")),
        new("skill_3", "기폭", new(-132, -326), 46, new Color("b67bff")),
        new("skill_4", "일섬", new(-62, -230), 46, new Color("ffd166")),
        new("awaken", "각성", new(-408, -78), 47, new Color("ff9b65")),
    ];

    private int _stickTouchIndex = -1;
    private Vector2 _stickOrigin = new(135f, 585f);
    private Vector2 _stickCurrent = new(135f, 585f);
    private const float StickMaxRadius = 82f;
    private Vector2 _bottomRight;
    private readonly Texture2D?[] _art = [ItemArt.Icon("weapon"), ItemArt.Icon("resonant_mirror_step"),
        null, null, null, null, ItemArt.Icon("resonant_berserker_heart")];
    private const float StickDeadzone = 14f;

    private readonly Dictionary<int, string> _activeButtonTouches = new();
    private readonly Dictionary<string, (string Hint, bool Ready, string? Label)> _states = new();

    public void SetSkillArt(int slot, Texture2D art)
    {
        _art[slot + 2] = art;
        QueueRedraw();
    }

    // The pad displays the same resource checks as the desktop hotbar. Don't
    // disable the touch target: a cooldown can end inside the input buffer.
    public void SetActionHint(string action, string hint, bool ready, string? label = null)
    {
        if (_states.TryGetValue(action, out var old) && old == (hint, ready, label)) return;
        _states[action] = (hint, ready, label);
        QueueRedraw();
    }

    public override void _Ready()
    {
        Visible = Enabled;
        // Android also sends mouse clicks for touches on menus and on the stick.
        if (MobileRendering)
            foreach (var click in InputMap.ActionGetEvents("attack").OfType<InputEventMouseButton>())
                InputMap.ActionEraseEvent("attack", click);
        MouseFilter = MouseFilterEnum.Ignore;
        UpdateStickOrigin();
        Resized += UpdateStickOrigin;
    }

    public override void _ExitTree()
    {
        ReleaseTouches();
    }

    public override void _Notification(int what)
    {
        if ((what == NotificationPaused || what == NotificationApplicationFocusOut || what == NotificationVisibilityChanged && !IsVisibleInTree())
            && _activeButtonTouches is not null)
            ReleaseTouches();
    }

    private void ReleaseTouches()
    {
        if (_stickTouchIndex < 0 && _activeButtonTouches.Count == 0) return;
        _stickTouchIndex = -1;
        _stickCurrent = _stickOrigin;
        ReleaseMovementActions();
        foreach (string action in _activeButtonTouches.Values.Distinct())
        {
            Input.ActionRelease(action);
        }
        _activeButtonTouches.Clear();
        QueueRedraw();
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsVisibleInTree() || GetTree().Paused) return;

        if (@event is InputEventScreenTouch touch)
        {
            HandleScreenTouch(touch);
        }
        else if (@event is InputEventScreenDrag drag)
        {
            HandleScreenDrag(drag);
        }
    }

    public override void _Draw()
    {
        if (!Visible) return;

        // 좌측 가상 조이스틱
        World.PixelDraw.Disc(this, _stickOrigin, StickMaxRadius, new Color("101429aa"));
        World.PixelDraw.Ring(this, _stickOrigin, StickMaxRadius, 3, new Color("efcb89d0"));
        for (int i = 0; i < 4; i++)
        {
            var axis = Vector2.Up.Rotated(i * Mathf.Pi / 2);
            DrawPolyline([_stickOrigin + axis * 43 - axis.Orthogonal() * 7, _stickOrigin + axis * 50,
                _stickOrigin + axis * 43 + axis.Orthogonal() * 7], new Color("fff0bf"), 3);
        }
        Vector2 knobPos = _stickTouchIndex >= 0 ? _stickCurrent : _stickOrigin;
        World.PixelDraw.Disc(this, knobPos, 32, new Color("cbc1fbe6"));
        World.PixelDraw.Ring(this, knobPos, 32, 3, new Color("fff0c8"));

        // 우측 액션 버튼
        var font = GetThemeDefaultFont();
        for (int i = 0; i < ActionButtons.Length; ++i)
        {
            var btn = ActionButtons[i];
            Vector2 center = _bottomRight + btn.OffsetFromBottomRight;
            bool pressed = _activeButtonTouches.ContainsValue(btn.ActionName);
            bool hasHint = _states.TryGetValue(btn.ActionName, out var state) && state.Hint.Length > 0;
            bool ready = !hasHint || state.Ready;
            var accent = ready ? new Color(btn.AccentColor.Lightened(.25f), 1f) : new Color("8487a3");
            World.PixelDraw.Disc(this, center, btn.Radius, new Color("101429e6").Lerp(accent, pressed ? .6f : .17f));
            World.PixelDraw.Ring(this, center, btn.Radius, 9, new Color("141222"));
            World.PixelDraw.Ring(this, center, btn.Radius, 3, pressed ? Colors.White : accent);

            float side = i < 2 ? 48 : 32;
            if (_art[i] is { } art) DrawTextureRect(art, new Rect2(center - new Vector2(side / 2, side / 2 + 11), Vector2.One * side), false,
                ready ? Colors.White : new Color("aaaabe"));
            if (font is not null)
            {
                DrawString(font, center + new Vector2(-btn.Radius, i < 2 ? 33 : 25), state.Label ?? btn.Label,
                    HorizontalAlignment.Center, btn.Radius * 2, i < 2 ? 23 : 19, Colors.White);
                if (hasHint)
                {
                    var at = center - new Vector2(44, btn.Radius + 23);
                    DrawRect(new Rect2(at, new Vector2(88, 25)), new Color("13132af2"));
                    DrawString(font, at + new Vector2(0, 19), state.Hint,
                        HorizontalAlignment.Center, 88, 17, ready ? accent : new Color("ffd7af"));
                }
            }
        }
    }

    private void UpdateStickOrigin()
    {
        var size = GetViewportRect().Size;
        var inset = OathUi.Inset(this);
        _bottomRight = size - inset;
        _stickOrigin = new Vector2(148f + inset.X, Math.Max(200f, _bottomRight.Y - 162f));
        if (_stickTouchIndex < 0)
        {
            _stickCurrent = _stickOrigin;
        }
        QueueRedraw();
    }

    private void HandleScreenTouch(InputEventScreenTouch touch)
    {
        Vector2 pos = touch.Position;

        if (touch.Pressed && !touch.Canceled)
        {
            // 우측 액션 버튼 우선 판정
            foreach (var btn in ActionButtons)
            {
                Vector2 center = _bottomRight + btn.OffsetFromBottomRight;
                if (pos.DistanceTo(center) <= btn.Radius * 1.1f)
                {
                    _activeButtonTouches[touch.Index] = btn.ActionName;
                    Input.ActionPress(btn.ActionName);
                    QueueRedraw();
                    return;
                }
            }

            // 좌측 하단 영역 터치 시 가상 스틱 활성화
            if (_stickTouchIndex < 0 && pos.DistanceTo(_stickOrigin) <= StickMaxRadius * 1.45f)
            {
                _stickTouchIndex = touch.Index;
                UpdateStickPosition(pos);
            }
        }
        else
        {
            if (touch.Index == _stickTouchIndex)
            {
                _stickTouchIndex = -1;
                _stickCurrent = _stickOrigin;
                ReleaseMovementActions();
                QueueRedraw();
                return;
            }

            if (_activeButtonTouches.Remove(touch.Index, out string? action))
            {
                if (!_activeButtonTouches.ContainsValue(action))
                {
                    Input.ActionRelease(action);
                }
                QueueRedraw();
            }
        }
    }

    private void HandleScreenDrag(InputEventScreenDrag drag)
    {
        if (drag.Index == _stickTouchIndex)
        {
            UpdateStickPosition(drag.Position);
        }
    }

    private void UpdateStickPosition(Vector2 touchPos)
    {
        Vector2 delta = touchPos - _stickOrigin;
        float dist = delta.Length();
        if (dist > StickMaxRadius)
        {
            delta = delta.Normalized() * StickMaxRadius;
        }

        _stickCurrent = _stickOrigin + delta;
        ApplyStickAxes(delta);
        QueueRedraw();
    }

    private static void ApplyStickAxes(Vector2 delta)
    {
        SetActionState("move_left", delta.X < -StickDeadzone, Math.Clamp(-delta.X / StickMaxRadius, 0f, 1f));
        SetActionState("move_right", delta.X > StickDeadzone, Math.Clamp(delta.X / StickMaxRadius, 0f, 1f));
        SetActionState("move_up", delta.Y < -StickDeadzone, Math.Clamp(-delta.Y / StickMaxRadius, 0f, 1f));
        SetActionState("move_down", delta.Y > StickDeadzone, Math.Clamp(delta.Y / StickMaxRadius, 0f, 1f));
    }

    private static void SetActionState(string action, bool active, float strength)
    {
        if (active)
        {
            Input.ActionPress(action, strength);
        }
        else if (Input.IsActionPressed(action))
        {
            Input.ActionRelease(action);
        }
    }

    private static void ReleaseMovementActions()
    {
        Input.ActionRelease("move_left");
        Input.ActionRelease("move_right");
        Input.ActionRelease("move_up");
        Input.ActionRelease("move_down");
    }
}
