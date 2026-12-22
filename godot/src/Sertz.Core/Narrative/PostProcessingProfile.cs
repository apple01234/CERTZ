namespace Sertz.Core.Narrative;

public enum PostProcessingQuality
{
    Off = 0,
    Low = 1,
    High = 2,
}

/// <summary>
/// 플랫폼별 실제 SCREEN_TEXTURE 포스트 프로세싱 프리셋.
/// - High (Windows EXE 기본): 9-tap 소프트니 블룸 + ACES 필름 톤매핑 + 색보정 + 비네트 + 방사형 RGB 색수차 펄스.
/// - Low (Android APK 기본): 단일 텍스처 패치(1-fetch) ALU 톤매핑·색보정·경량 비네트(블룸/색수차 OFF로 발열·대역폭 최소화).
/// - Off: 후처리 레이어 비활성화.
/// </summary>
public sealed record PostProcessingProfile(
    PostProcessingQuality Quality,
    bool Enabled,
    bool BloomEnabled,
    float BloomIntensity,
    float BloomThreshold,
    float BloomRadius,
    float TonemapBlend,
    float Exposure,
    float Contrast,
    float Saturation,
    float Warmth,
    float VignetteStrength,
    float VignetteSoftness,
    bool ChromaticAberrationEnabled,
    float MaxPulseChromaticOffset)
{
    public static readonly PostProcessingProfile Off = new(
        Quality: PostProcessingQuality.Off,
        Enabled: false,
        BloomEnabled: false,
        BloomIntensity: 0.0f,
        BloomThreshold: 1.0f,
        BloomRadius: 1.0f,
        TonemapBlend: 0.0f,
        Exposure: 1.0f,
        Contrast: 1.0f,
        Saturation: 1.0f,
        Warmth: 0.0f,
        VignetteStrength: 0.0f,
        VignetteSoftness: 0.6f,
        ChromaticAberrationEnabled: false,
        MaxPulseChromaticOffset: 0.0f);

    public static readonly PostProcessingProfile Low = new(
        Quality: PostProcessingQuality.Low,
        Enabled: true,
        BloomEnabled: false,
        BloomIntensity: 0.0f,
        BloomThreshold: 0.90f,
        BloomRadius: 1.0f,
        TonemapBlend: 0.32f,
        Exposure: 1.02f,
        Contrast: 1.03f,
        Saturation: 1.04f,
        Warmth: 0.015f,
        VignetteStrength: 0.14f,
        VignetteSoftness: 0.62f,
        ChromaticAberrationEnabled: false,
        MaxPulseChromaticOffset: 0.0f);

    public static readonly PostProcessingProfile High = new(
        Quality: PostProcessingQuality.High,
        Enabled: true,
        BloomEnabled: true,
        BloomIntensity: 0.38f,
        BloomThreshold: 0.76f,
        BloomRadius: 2.6f,
        TonemapBlend: 0.62f,
        Exposure: 1.04f,
        Contrast: 1.06f,
        Saturation: 1.08f,
        Warmth: 0.03f,
        VignetteStrength: 0.24f,
        VignetteSoftness: 0.56f,
        ChromaticAberrationEnabled: true,
        MaxPulseChromaticOffset: 0.0055f);

    public static PostProcessingProfile DefaultFor(bool isMobile) => isMobile ? Low : High;

    public static PostProcessingProfile ForQuality(PostProcessingQuality quality) => quality switch
    {
        PostProcessingQuality.Off => Off,
        PostProcessingQuality.Low => Low,
        _ => High,
    };

    public static string LabelFor(PostProcessingQuality quality) => quality switch
    {
        PostProcessingQuality.Off => "끄기",
        PostProcessingQuality.Low => "낮음 (저부하)",
        _ => "높음 (풀 후처리)",
    };
}
