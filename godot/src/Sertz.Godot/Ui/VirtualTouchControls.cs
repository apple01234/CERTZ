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
    public static bool Enabled { get; } = MobileRendering || DisplayServer.IsTouchscreenAvailable();

    private readonly record struct TouchActionButton(
        string ActionName,
        string Label,
        Vector2 OffsetFromBottomRight,
        float Radius,
        Color AccentColor
    );

    private static readonly TouchActionButton[] ActionButtons =
    [
        new("attack", "공격", new Vector2(-110, -110), 46f, new Color(0.95f, 0.36f, 0.38f, 0.72f)),
        new("dash", "회피", new Vector2(-218, -86), 38f, new Color(0.35f, 0.78f, 0.98f, 0.72f)),
        new("skill_1", "열상", new Vector2(-242, -184), 38f, new Color(0.88f, 0.32f, 0.42f, 0.85f)),
        new("skill_2", "낙인", new Vector2(-180, -258), 38f, new Color(0.9f, 0.54f, 0.14f, 0.85f)),
        new("skill_3", "기폭", new Vector2(-84, -250), 38f, new Color(0.60f, 0.35f, 0.90f, 0.85f)),
        new("skill_4", "일섬", new Vector2(-46, -172), 34f, new Color(0.90f, 0.66f, 0.18f, 0.85f)),
        new("awaken", "각성", new Vector2(-112, -338), 38f, new Color(0.9f, 0.18f, 0.29f, 0.85f)),
    ];

    private int _stickTouchIndex = -1;
    private Vector2 _stickOrigin = new(135f, 585f);
    private Vector2 _stickCurrent = new(135f, 585f);
    private const float StickMaxRadius = 64f;
    private const float StickDeadzone = 14f;

    private readonly Dictionary<int, string> _activeButtonTouches = new();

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
        DrawCircle(_stickOrigin, StickMaxRadius, new Color("101429aa"));
        DrawArc(_stickOrigin, StickMaxRadius, 0f, Mathf.Tau, 48, new Color("efcb89d0"), 2.5f);
        for (int i = 0; i < 4; i++)
        {
            var axis = Vector2.Up.Rotated(i * Mathf.Pi / 2);
            DrawPolyline([_stickOrigin + axis * 43 - axis.Orthogonal() * 7, _stickOrigin + axis * 50,
                _stickOrigin + axis * 43 + axis.Orthogonal() * 7], new Color("fff0bf"), 3);
        }
        Vector2 knobPos = _stickTouchIndex >= 0 ? _stickCurrent : _stickOrigin;
        DrawCircle(knobPos, 26f, new Color(0.88f, 0.92f, 1.0f, 0.65f));

        // 우측 액션 버튼
        var font = GetThemeDefaultFont();
        var br = GetViewportRect().Size;
        foreach (var btn in ActionButtons)
        {
            Vector2 center = br + btn.OffsetFromBottomRight;
            bool pressed = _activeButtonTouches.ContainsValue(btn.ActionName);
            var accent = new Color(btn.AccentColor.Lightened(.25f), 1f);
            DrawCircle(center, btn.Radius, new Color("101429e6").Lerp(accent, pressed ? .6f : .17f));
            DrawArc(center, btn.Radius, 0f, Mathf.Tau, 48, new Color("141222"), 5f);
            DrawArc(center, btn.Radius, 0f, Mathf.Tau, 48, pressed ? Colors.White : accent, 2.5f);
            DrawArc(center, btn.Radius - 5, 0f, Mathf.Tau, 48, new Color(accent, .52f), 1f);

            if (font is not null)
            {
                DrawString(
                    font,
                    center + new Vector2(-btn.Radius * 0.72f, 7f),
                    btn.Label,
                    HorizontalAlignment.Center,
                    btn.Radius * 1.44f,
                    19,
                    Colors.White
                );
            }
        }
    }

    private void UpdateStickOrigin()
    {
        var size = GetViewportRect().Size;
        _stickOrigin = new Vector2(135f, Math.Max(200f, size.Y - 155f));
        if (_stickTouchIndex < 0)
        {
            _stickCurrent = _stickOrigin;
        }
        QueueRedraw();
    }

    private void HandleScreenTouch(InputEventScreenTouch touch)
    {
        var size = GetViewportRect().Size;
        Vector2 pos = touch.Position;

        if (touch.Pressed && !touch.Canceled)
        {
            // 우측 액션 버튼 우선 판정
            foreach (var btn in ActionButtons)
            {
                Vector2 center = size + btn.OffsetFromBottomRight;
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
