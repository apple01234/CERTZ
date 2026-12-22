namespace Sertz.Core.Narrative;

/// <summary>
/// 플랫폼별 포스트 프로세싱 프리셋.
/// - Desktop (EXE): 풀 글로우/블룸(HDR) + ACES 톤매핑 + 색보정 + 비네트 + 각성/피격 색수차 펄스.
/// - Mobile (APK): GLES3 발열·호환성 안전을 위한 저부하 프리셋(글로우/색수차 OFF, 경량 비네트·약한 톤매핑).
/// </summary>
public sealed record PostProcessingProfile(
    RuntimePlatformKind Kind,
    bool GlowEnabled,
    float GlowIntensity,
    float GlowStrength,
    float GlowBloom,
    float GlowHdrThreshold,
    bool TonemapAces,
    float TonemapExposure,
    bool AdjustmentsEnabled,
    float Contrast,
    float Saturation,
    float VignetteStrength,
    float VignetteSoftness,
    bool ChromaticAberrationEnabled,
    float MaxPulseChromaticOffset)
{
    public static readonly PostProcessingProfile Desktop = new(
        Kind: RuntimePlatformKind.Desktop,
        GlowEnabled: true,
        GlowIntensity: 0.42f,
        GlowStrength: 0.85f,
        GlowBloom: 0.14f,
        GlowHdrThreshold: 1.05f,
        TonemapAces: true,
        TonemapExposure: 1.02f,
        AdjustmentsEnabled: true,
        Contrast: 1.06f,
        Saturation: 1.08f,
        VignetteStrength: 0.28f,
        VignetteSoftness: 0.52f,
        ChromaticAberrationEnabled: true,
        MaxPulseChromaticOffset: 0.0045f);

    public static readonly PostProcessingProfile Mobile = new(
        Kind: RuntimePlatformKind.Mobile,
        GlowEnabled: false,
        GlowIntensity: 0.0f,
        GlowStrength: 0.0f,
        GlowBloom: 0.0f,
        GlowHdrThreshold: 1.5f,
        TonemapAces: false,
        TonemapExposure: 1.0f,
        AdjustmentsEnabled: false,
        Contrast: 1.0f,
        Saturation: 1.02f,
        VignetteStrength: 0.16f,
        VignetteSoftness: 0.58f,
        ChromaticAberrationEnabled: false,
        MaxPulseChromaticOffset: 0.0f);

    public static PostProcessingProfile For(bool isMobile) => isMobile ? Mobile : Desktop;
}
