using Sertz.Core.Narrative;
using Xunit;

namespace Sertz.Tests;

public sealed class PostProcessingProfileTests
{
    [Fact]
    public void DesktopDefault_UsesHighQualityWithBloomAcesAndChromaticPulse()
    {
        var p = PostProcessingProfile.DefaultFor(isMobile: false);

        Assert.Equal(PostProcessingQuality.High, p.Quality);
        Assert.True(p.Enabled);
        Assert.True(p.BloomEnabled);
        Assert.True(p.BloomIntensity > 0f && p.BloomRadius > 1f);
        Assert.True(p.TonemapBlend > 0.5f);
        Assert.True(p.ChromaticAberrationEnabled);
        Assert.True(p.MaxPulseChromaticOffset > 0f);
    }

    [Fact]
    public void MobileDefault_UsesLowQualitySingleFetchPreset()
    {
        var p = PostProcessingProfile.DefaultFor(isMobile: true);

        Assert.Equal(PostProcessingQuality.Low, p.Quality);
        Assert.True(p.Enabled);
        Assert.False(p.BloomEnabled);
        Assert.Equal(0f, p.BloomIntensity);
        Assert.False(p.ChromaticAberrationEnabled);
        Assert.Equal(0f, p.MaxPulseChromaticOffset);
        Assert.True(p.TonemapBlend > 0f);
        Assert.True(p.VignetteStrength > 0f && p.VignetteStrength < PostProcessingProfile.High.VignetteStrength);
    }

    [Fact]
    public void OffQuality_DisablesPostProcessingCompletely()
    {
        var p = PostProcessingProfile.ForQuality(PostProcessingQuality.Off);

        Assert.False(p.Enabled);
        Assert.False(p.BloomEnabled);
        Assert.Equal(0f, p.VignetteStrength);
        Assert.Equal("끄기", PostProcessingProfile.LabelFor(PostProcessingQuality.Off));
    }
}
