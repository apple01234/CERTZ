using Godot;
using Sertz.Core.Narrative;
using Sertz.Godot.Ui;

namespace Sertz.Godot.Autoload;

/// <summary>
/// 전역 2D 스크린 스페이스 포스트 프로세싱 Autoload (`gl_compatibility` 포함 전 렌더러 100% 동작).
/// - Layer 5(월드·조명·파티클·타이틀 위, Layer 10 전투 HUD/대화 텍스트 아래)에 배치되어
///   UI 글자 선명도를 해치지 않으면서 게임 화면 전체에 블룸·ACES 톤매핑·색보정·비네트·색수차를 적용한다.
/// - Windows EXE 기본: High (9-tap 블룸 + ACES + 색보정 + 비네트 + 방사형 RGB 색수차 펄스).
/// - Android APK 기본: Low (단일 SCREEN_TEXTURE 패치 저부하 ALU 톤매핑·색보정·비네트).
/// </summary>
public partial class PostProcessingRig : Node
{
    private const string ScreenShaderPath = "res://assets/shaders/post_process_screen.gdshader";

    public static PostProcessingRig? Instance { get; private set; }
    public PostProcessingProfile ActiveProfile { get; private set; } = PostProcessingProfile.High;

    private CanvasLayer? _layer;
    private ColorRect? _overlay;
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
        ActiveProfile = PostProcessingProfile.DefaultFor(VirtualTouchControls.Enabled);
        SetupScreenOverlay();

        if (AccessibilitySettings.Instance is { } acc)
        {
            acc.SettingsChanged += SyncAllUniforms;
        }
        SyncAllUniforms();
    }

    public override void _ExitTree()
    {
        if (AccessibilitySettings.Instance is { } acc)
        {
            acc.SettingsChanged -= SyncAllUniforms;
        }
    }

    public override void _Process(double delta)
    {
        if (_screenMat is null || !ActiveProfile.Enabled || _pulse <= 0f) return;
        _pulse = Mathf.MoveToward(_pulse, 0f, (float)delta * 2.3f);
        SyncPulseUniforms();
    }

    public void SetQuality(PostProcessingQuality quality)
    {
        ActiveProfile = PostProcessingProfile.ForQuality(quality);
        SyncAllUniforms();
    }

    /// <summary>
    /// 각성·시너지·피격 시 화면 가장자리 포스트 프로세싱 및 방사형 RGB 색수차 펄스를 재생한다.
    /// </summary>
    public void TriggerPulse(float intensity, Color tint)
    {
        if (!ActiveProfile.Enabled) return;
        float flashScale = (float)(AccessibilitySettings.Instance?.FlashIntensityScale ?? 1.0);
        if (flashScale <= 0f) return;

        _pulseColor = tint;
        _pulse = Mathf.Max(_pulse, Mathf.Clamp(intensity * flashScale, 0f, 1f));
        SyncPulseUniforms();
    }

    private void SetupScreenOverlay()
    {
        if (!ResourceLoader.Exists(ScreenShaderPath)) return;
        var shader = GD.Load<Shader>(ScreenShaderPath);
        if (shader is null) return;

        _screenMat = new ShaderMaterial { Shader = shader };
        _layer = new CanvasLayer
        {
            Name = "PostProcessOverlayLayer",
            Layer = 5,
        };
        _overlay = new ColorRect
        {
            Name = "PostProcessScreenRect",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = _screenMat,
            Color = Colors.White,
        };
        _overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _layer.AddChild(_overlay);
        AddChild(_layer);
    }

    private void SyncAllUniforms()
    {
        if (_layer is not null)
        {
            _layer.Visible = ActiveProfile.Enabled;
        }
        float flashScale = (float)(AccessibilitySettings.Instance?.FlashIntensityScale ?? 1.0);
        // Discard a suspended pulse as soon as effects are disabled or flash is reduced.
        _pulse = ActiveProfile.Enabled ? Mathf.Min(_pulse, flashScale) : 0f;
        SyncPulseUniforms();
        if (_screenMat is null || !ActiveProfile.Enabled) return;

        _screenMat.SetShaderParameter("quality_mode", ActiveProfile.Quality == PostProcessingQuality.High ? 1 : 0);
        _screenMat.SetShaderParameter("bloom_intensity", ActiveProfile.BloomEnabled ? ActiveProfile.BloomIntensity * flashScale : 0f);
        _screenMat.SetShaderParameter("bloom_threshold", ActiveProfile.BloomThreshold);
        _screenMat.SetShaderParameter("tonemap_blend", ActiveProfile.TonemapBlend);
        _screenMat.SetShaderParameter("exposure", ActiveProfile.Exposure);
        _screenMat.SetShaderParameter("contrast", ActiveProfile.Contrast);
        _screenMat.SetShaderParameter("saturation", ActiveProfile.Saturation);
        _screenMat.SetShaderParameter("warmth", ActiveProfile.Warmth);
        _screenMat.SetShaderParameter("vignette_strength", ActiveProfile.VignetteStrength);
        _screenMat.SetShaderParameter("vignette_softness", ActiveProfile.VignetteSoftness);
    }

    private void SyncPulseUniforms()
    {
        if (_screenMat is null) return;
        _screenMat.SetShaderParameter("pulse_strength", _pulse);
        _screenMat.SetShaderParameter("pulse_color", _pulseColor);
        float ca = ActiveProfile.ChromaticAberrationEnabled ? _pulse * ActiveProfile.MaxPulseChromaticOffset : 0f;
        _screenMat.SetShaderParameter("ca_offset", ca);
    }
}
