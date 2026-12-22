using Godot;
using Sertz.Core.Narrative;
using Sertz.Godot.Ui;

namespace Sertz.Godot.Autoload;

/// <summary>
/// 전역 포스트 프로세싱 Autoload.
/// - Desktop (EXE): WorldEnvironment HDR Glow/Bloom + ACES 톤매핑 + 색보정 + 비네트 + 리액션 엣지 펄스.
/// - Mobile (APK): GLES3 호환·발열 안전 저부하 프리셋(글로우/색수차 OFF, 경량 비네트).
/// </summary>
public partial class PostProcessingRig : Node
{
    private const string ScreenShaderPath = "res://assets/shaders/post_process_screen.gdshader";

    public static PostProcessingRig? Instance { get; private set; }
    public PostProcessingProfile ActiveProfile { get; private set; } = PostProcessingProfile.Desktop;

    private WorldEnvironment? _worldEnv;
    private ShaderMaterial? _screenMat;
    private float _pulse;
    private Color _pulseColor = new("e2bcff");

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Ready()
    {
        ActiveProfile = PostProcessingProfile.For(VirtualTouchControls.Enabled);
        SetupEnvironment(ActiveProfile);
        SetupScreenOverlay(ActiveProfile);

        if (AccessibilitySettings.Instance is { } acc)
        {
            acc.SettingsChanged += ApplyAccessibility;
        }
        ApplyAccessibility();
    }

    public override void _ExitTree()
    {
        if (AccessibilitySettings.Instance is { } acc)
        {
            acc.SettingsChanged -= ApplyAccessibility;
        }
    }

    public override void _Process(double delta)
    {
        if (_screenMat is null || _pulse <= 0f) return;
        _pulse = Mathf.MoveToward(_pulse, 0f, (float)delta * 2.1f);
        SyncPulseUniforms();
    }

    /// <summary>
    /// 각성·시너지·피격 시 화면 가장자리 포스트 프로세싱 펄스를 재생한다.
    /// </summary>
    public void TriggerPulse(float intensity, Color tint)
    {
        float flashScale = (float)(AccessibilitySettings.Instance?.FlashIntensityScale ?? 1.0);
        if (flashScale <= 0f) return;

        _pulseColor = tint;
        _pulse = Mathf.Max(_pulse, Mathf.Clamp(intensity * flashScale, 0f, 1f));
        SyncPulseUniforms();
    }

    private void SetupEnvironment(PostProcessingProfile profile)
    {
        // Headless dummy renderer skips GPU tonemapping/glow safely while preserving node tree.
        if (!profile.GlowEnabled && !profile.TonemapAces && !profile.AdjustmentsEnabled) return;

        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Canvas,
            GlowEnabled = profile.GlowEnabled,
            GlowIntensity = profile.GlowIntensity,
            GlowStrength = profile.GlowStrength,
            GlowBloom = profile.GlowBloom,
            GlowHdrThreshold = profile.GlowHdrThreshold,
            GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Softlight,
            TonemapMode = profile.TonemapAces
                ? global::Godot.Environment.ToneMapper.Aces
                : global::Godot.Environment.ToneMapper.Linear,
            TonemapExposure = profile.TonemapExposure,
            AdjustmentEnabled = profile.AdjustmentsEnabled,
            AdjustmentContrast = profile.Contrast,
            AdjustmentSaturation = profile.Saturation,
        };

        _worldEnv = new WorldEnvironment
        {
            Name = "PostProcessWorldEnvironment",
            Environment = env,
        };
        AddChild(_worldEnv);
    }

    private void SetupScreenOverlay(PostProcessingProfile profile)
    {
        if (!ResourceLoader.Exists(ScreenShaderPath)) return;
        var shader = GD.Load<Shader>(ScreenShaderPath);
        if (shader is null) return;

        _screenMat = new ShaderMaterial { Shader = shader };
        _screenMat.SetShaderParameter("vignette_strength", profile.VignetteStrength);
        _screenMat.SetShaderParameter("vignette_softness", profile.VignetteSoftness);
        _screenMat.SetShaderParameter("pulse_strength", 0f);
        _screenMat.SetShaderParameter("ca_intensity", 0f);

        var layer = new CanvasLayer
        {
            Name = "PostProcessOverlayLayer",
            Layer = 5,
        };
        var overlay = new ColorRect
        {
            Name = "PostProcessVignette",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = _screenMat,
            Color = Colors.White,
        };
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(overlay);
        AddChild(layer);
    }

    private void ApplyAccessibility()
    {
        float flashScale = (float)(AccessibilitySettings.Instance?.FlashIntensityScale ?? 1.0);
        if (_worldEnv?.Environment is { } env && ActiveProfile.GlowEnabled)
        {
            env.GlowEnabled = flashScale > 0.05f;
            env.GlowIntensity = ActiveProfile.GlowIntensity * Mathf.Clamp(flashScale, 0f, 1f);
        }
        SyncPulseUniforms();
    }

    private void SyncPulseUniforms()
    {
        if (_screenMat is null) return;
        _screenMat.SetShaderParameter("pulse_strength", _pulse);
        _screenMat.SetShaderParameter("pulse_color", _pulseColor);
        float ca = ActiveProfile.ChromaticAberrationEnabled ? _pulse * 0.85f : 0f;
        _screenMat.SetShaderParameter("ca_intensity", ca);
    }
}
