using Godot;
using Sertz.Core.Narrative;

namespace Sertz.Godot.Ui;

/// <summary>
/// Live2D Cubism SDK (GDCubism GDExtension) 런타임 브리지.
/// - `addons/gd_cubism`이 설치되고 `res://assets/live2d/{id}/{id}.model3.json`이 존재하면
///   `ClassDB`를 통해 `GDCubismUserModel`을 동적 인스턴스화하여 SubViewport로 렌더링한다.
/// - 애드온이나 `.moc3` 모델이 아직 없을 때도 컴파일/런타임 오류 없이 `false`를 반환하여
///   `CastPortrait`의 2.5D Live2D풍 셰이더 연출로 자동 폴백한다.
/// </summary>
internal sealed class GDCubismBridge
{
    private const string CubismModelClass = "GDCubismUserModel";
    private const string CubismBreathClass = "GDCubismEffectBreath";
    private const string CubismEyeBlinkClass = "GDCubismEffectEyeBlink";
    private const string CubismTargetPointClass = "GDCubismEffectTargetPoint";

    private const int PriorityIdle = 1;
    private const int PriorityNormal = 2;
    private const int PriorityForce = 3;

    private SubViewport? _viewport;
    private GodotObject? _model;
    private GodotObject? _targetPoint;
    private Sprite2D? _display;
    private readonly Dictionary<string, GodotObject> _params = new(StringComparer.Ordinal);
    private string _loadedModelPath = "";

    public bool IsActive => _model is not null && _display is not null && GodotObject.IsInstanceValid(_model);
    public Sprite2D? DisplaySprite => _display;

    /// <summary>
    /// 현재 Godot 런타임에 GDCubism GDExtension(Live2D Cubism Core)이 로드되어 있는지 확인한다.
    /// </summary>
    public static bool IsSdkAvailable() => ClassDB.ClassExists(CubismModelClass);

    /// <summary>
    /// 지정한 캐릭터의 `.model3.json`이 존재하고 GDCubism이 설치되어 있으면 Live2D 모델을 마운트한다.
    /// </summary>
    public bool TryMount(Node host, Live2DCharacterProfile profile)
    {
        if (!IsSdkAvailable() || !ResourceLoader.Exists(profile.ModelPath))
        {
            Unmount();
            return false;
        }

        if (IsActive && _loadedModelPath == profile.ModelPath)
        {
            return true;
        }

        Unmount();

        var instantiated = ClassDB.Instantiate(CubismModelClass);
        var modelObj = instantiated.AsGodotObject();
        if (modelObj is not Node modelNode)
        {
            return false;
        }

        _viewport = new SubViewport
        {
            Name = "Live2DViewport",
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Size = new Vector2I(900, 880),
            Disable3D = true,
            HandleInputLocally = false,
        };

        // GDCubismUserModel 표준 프로퍼티 설정 (auto_scale / assets / physics_evaluate)
        modelNode.Set("assets", profile.ModelPath);
        modelNode.Set("auto_scale", 1); // FULL_FIT
        modelNode.Set("physics_evaluate", true);
        modelNode.Set("pose_update", true);

        // 내장 이펙트 노드가 있으면 함께 부착하여 Live2D SDK 기본 호흡/깜빡임/시선 추적 활용
        TryAttachEffect(modelNode, CubismBreathClass);
        TryAttachEffect(modelNode, CubismEyeBlinkClass);
        _targetPoint = TryAttachEffect(modelNode, CubismTargetPointClass);

        _viewport.AddChild(modelNode);
        host.AddChild(_viewport);

        _display = new Sprite2D
        {
            Name = "Live2DDisplay",
            Centered = false,
            Texture = _viewport.GetTexture(),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        host.AddChild(_display);

        _model = modelObj;
        _loadedModelPath = profile.ModelPath;
        CacheParameters();
        TriggerReaction(Live2DReaction.Idle);
        return true;
    }

    /// <summary>
    /// 통합 Live2D 파라미터 상태를 GDCubism 모델에 실시간 반영한다.
    /// </summary>
    public void ApplyParameters(in Live2DParameters p)
    {
        if (!IsActive || _model is null) return;

        // 시선 추적 이펙트가 있으면 우선 목표 좌표를 넘기고, 파라미터도 직접 동기화한다.
        if (_targetPoint is not null && GodotObject.IsInstanceValid(_targetPoint))
        {
            _targetPoint.Call("set_target", new Vector2(p.EyeBallX, -p.EyeBallY));
        }

        SetParam("ParamAngleX", p.AngleX);
        SetParam("ParamAngleY", p.AngleY);
        SetParam("ParamAngleZ", p.AngleZ);
        SetParam("ParamBodyAngleX", p.BodyAngleX);
        SetParam("ParamEyeBallX", p.EyeBallX);
        SetParam("ParamEyeBallY", p.EyeBallY);
        SetParam("ParamEyeLOpen", p.EyeOpen);
        SetParam("ParamEyeROpen", p.EyeOpen);
        SetParam("ParamMouthOpenY", p.MouthOpen);
        SetParam("ParamBreath", p.Breath);
        SetParam("ParamHairFront", p.HairSway);
        SetParam("ParamHairSide", p.HairSway);
        SetParam("ParamHairBack", p.HairSway * 0.85f);
    }

    /// <summary>
    /// Live2D Cubism 모션 그룹(`.motion3.json`)과 표정(`.exp3.json`)을 재생한다.
    /// </summary>
    public void TriggerReaction(Live2DReaction reaction)
    {
        if (!IsActive || _model is null) return;

        string group = Live2DCharacterProfile.MotionGroupFor(reaction);
        int priority = reaction switch
        {
            Live2DReaction.Idle => PriorityIdle,
            Live2DReaction.Awaken or Live2DReaction.Tap => PriorityForce,
            _ => PriorityNormal,
        };

        if (_model.HasMethod("start_motion"))
        {
            _model.Call("start_motion", group, 0, priority);
        }

        if (_model.HasMethod("start_expression"))
        {
            _model.Call("start_expression", Live2DCharacterProfile.ExpressionIdFor(reaction));
        }
    }

    public void Unmount()
    {
        _params.Clear();
        _targetPoint = null;
        _model = null;
        _loadedModelPath = "";

        if (_display is not null && GodotObject.IsInstanceValid(_display))
        {
            _display.QueueFree();
        }
        _display = null;

        if (_viewport is not null && GodotObject.IsInstanceValid(_viewport))
        {
            _viewport.QueueFree();
        }
        _viewport = null;
    }

    private static GodotObject? TryAttachEffect(Node modelNode, string className)
    {
        if (!ClassDB.ClassExists(className)) return null;
        var obj = ClassDB.Instantiate(className).AsGodotObject();
        if (obj is Node effectNode)
        {
            modelNode.AddChild(effectNode);
            return obj;
        }
        return null;
    }

    private void CacheParameters()
    {
        _params.Clear();
        if (_model is null || !_model.HasMethod("get_parameters")) return;

        var raw = _model.Call("get_parameters").AsGodotArray();
        foreach (var item in raw)
        {
            var paramObj = item.AsGodotObject();
            if (paramObj is null) continue;
            string id = paramObj.Get("id").AsString();
            if (!string.IsNullOrEmpty(id))
            {
                _params[id] = paramObj;
            }
        }
    }

    private void SetParam(string id, float value)
    {
        if (_params.TryGetValue(id, out var paramObj) && GodotObject.IsInstanceValid(paramObj))
        {
            paramObj.Set("value", value);
        }
    }
}
