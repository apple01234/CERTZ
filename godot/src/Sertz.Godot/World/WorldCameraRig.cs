using Godot;

namespace Sertz.Godot.World;

/// <summary>
/// PhantomCamera2D + PhantomCameraHost 기반 시네마틱 2D 카메라 리그.
/// - 평상시: PlayerCam(부드러운 감쇠 추적 + 픽셀 스냅)
/// - 보스전: BossCam(GROUP 모드로 하루+보스 동시 프레이밍 + 자동 줌)
/// - 대화/컷씬: DialogueCam(화자·하루 근접 줌인)
/// - CameraShake2D의 트라우마 흔들림(AccessibilitySettings 반영)은 Offset 레이어에서 그대로 유지한다.
/// </summary>
public partial class WorldCameraRig : Node
{
    private const string HostScriptPath = "res://addons/phantom_camera/scripts/phantom_camera_host/phantom_camera_host.gd";
    private const string Pcam2DScriptPath = "res://addons/phantom_camera/scripts/phantom_camera/phantom_camera_2d.gd";
    private const string TweenResourcePath = "res://addons/phantom_camera/scripts/resources/tween_resource.gd";

    private CameraShake2D? _camera;
    private Node2D? _player;
    private Node? _host;
    private Node2D? _playerCam;
    private Node2D? _bossCam;
    private Node2D? _dialogueCam;
    private float _fieldScale;

    public bool IsActive => _host is not null && _playerCam is not null;

    public void Attach(CameraShake2D camera, Node2D player)
    {
        _camera = camera;
        _player = player;

        var hostScript = ResourceLoader.Load<GDScript>(HostScriptPath);
        var pcamScript = ResourceLoader.Load<GDScript>(Pcam2DScriptPath);
        var tweenScript = ResourceLoader.Load<GDScript>(TweenResourcePath);
        if (hostScript is null || pcamScript is null) return;

        // Keep the field framing independent of the desktop HUD's native pixel grid.
        _fieldScale = 1.5f / camera.GetWindow().ContentScaleFactor;
        camera.Zoom *= _fieldScale;
        camera.GetNodeOrNull<Node>("/root/PhantomCameraManager")?.Set("screen_size", (Vector2I)camera.GetViewportRect().Size);

        // PhantomCameraHost drives Camera2D.GlobalPosition smoothly; disable built-in smoothing to avoid double lag.
        camera.PositionSmoothingEnabled = false;
        camera.TopLevel = true;
        camera.GlobalPosition = player.GlobalPosition;

        _host = hostScript.New().AsGodotObject() as Node;
        if (_host is null) return;
        _host.Name = "PhantomCameraHost";
        camera.AddChild(_host);

        _playerCam = CreatePcam(pcamScript, tweenScript, "PlayerCam", priority: 10, followMode: 2, zoom: new Vector2(1.15f, 1.15f), damping: 0.14f, tweenDuration: 0.4f, tweenOnLoad: false);
        _playerCam.Set("follow_target", player);

        _bossCam = CreatePcam(pcamScript, tweenScript, "BossCam", priority: 0, followMode: 3, zoom: new Vector2(1.02f, 1.02f), damping: 0.18f, tweenDuration: 0.55f, tweenOnLoad: false);
        _bossCam.Call("set_auto_zoom", true);
        _bossCam.Call("set_auto_zoom_min", 0.86f * _fieldScale);
        _bossCam.Call("set_auto_zoom_max", 1.12f * _fieldScale);
        _bossCam.Call("set_auto_zoom_margin", new Vector4(130f, 105f, 130f, 105f));

        _dialogueCam = CreatePcam(pcamScript, tweenScript, "DialogueCam", priority: 0, followMode: 2, zoom: new Vector2(1.28f, 1.28f), damping: 0.12f, tweenDuration: 0.35f, tweenOnLoad: false);
        _dialogueCam.Set("follow_target", player);
    }

    private Node2D CreatePcam(
        GDScript pcamScript,
        GDScript? tweenScript,
        string name,
        int priority,
        int followMode,
        Vector2 zoom,
        float damping,
        float tweenDuration,
        bool tweenOnLoad)
    {
        var pcam = (Node2D)pcamScript.New().AsGodotObject()!;
        pcam.Name = name;
        pcam.Set("follow_mode", followMode);
        pcam.Set("zoom", zoom * _fieldScale);
        pcam.Set("follow_damping", true);
        pcam.Set("follow_damping_value", new Vector2(damping, damping));
        pcam.Set("snap_to_pixel", true);
        pcam.Set("tween_on_load", tweenOnLoad);

        if (tweenScript is not null && tweenScript.New().AsGodotObject() is Resource tweenRes)
        {
            tweenRes.Set("duration", tweenDuration);
            tweenRes.Set("transition", 7); // CUBIC
            tweenRes.Set("ease", 2);       // EASE_IN_OUT
            pcam.Set("tween_resource", tweenRes);
        }

        SetPriorityIfChanged(pcam, priority);
        AddChild(pcam);
        return pcam;
    }

    public void SetLimits(int left, int top, int right, int bottom)
    {
        ApplyLimits(_playerCam, left, top, right, bottom);
        ApplyLimits(_bossCam, left, top, right, bottom);
        ApplyLimits(_dialogueCam, left, top, right, bottom);

        if (_camera is not null && _player is not null)
        {
            _camera.LimitLeft = left;
            _camera.LimitTop = top;
            _camera.LimitRight = right;
            _camera.LimitBottom = bottom;
            _camera.GlobalPosition = _player.GlobalPosition;
            _camera.ForceUpdateScroll();
        }
        _playerCam?.Call("teleport_position");
        _dialogueCam?.Call("teleport_position");
    }

    public void ResetLimits() => SetLimits(-10000000, -10000000, 10000000, 10000000);

    public void SetBossFocus(Node2D? boss)
    {
        if (_bossCam is null || _player is null) return;
        if (boss is not null && GodotObject.IsInstanceValid(boss))
        {
            var targets = new global::Godot.Collections.Array<Node2D> { _player, boss };
            _bossCam.Call("set_follow_targets", targets);
            _bossCam.Call("teleport_position");
            SetPriorityIfChanged(_bossCam, 20);
        }
        else
        {
            _bossCam.Call("set_follow_targets", new global::Godot.Collections.Array<Node2D>());
            SetPriorityIfChanged(_bossCam, 0);
        }
    }

    public void SetDialogueFocus(bool active, Node2D? target = null)
    {
        if (_dialogueCam is null || _player is null) return;
        if (active)
        {
            _dialogueCam.Set("follow_target", target ?? _player);
            SetPriorityIfChanged(_dialogueCam, 30);
        }
        else
        {
            SetPriorityIfChanged(_dialogueCam, 0);
        }
    }

    private static void SetPriorityIfChanged(Node2D pcam, int priority)
    {
        if (pcam.Call("get_priority").AsInt32() != priority)
            pcam.Call("set_priority", priority);
    }

    private static void ApplyLimits(Node2D? pcam, int left, int top, int right, int bottom)
    {
        if (pcam is null) return;
        pcam.Call("set_limit_left", left);
        pcam.Call("set_limit_top", top);
        pcam.Call("set_limit_right", right);
        pcam.Call("set_limit_bottom", bottom);
    }
}
