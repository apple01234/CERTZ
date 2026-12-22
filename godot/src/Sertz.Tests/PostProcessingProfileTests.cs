using Sertz.Core.Narrative;
using Xunit;

namespace Sertz.Tests;

public sealed class PostProcessingProfileTests
{
    [Fact]
    public void DesktopProfile_EnablesGlowAcesAdjustmentsAndChromaticPulse()
    {
        var p = PostProcessingProfile.For(isMobile: false);

        Assert.Equal(RuntimePlatformKind.Desktop, p.Kind);
        Assert.True(p.GlowEnabled);
        Assert.True(p.GlowIntensity > 0f && p.GlowBloom > 0f);
        Assert.True(p.TonemapAces);
        Assert.True(p.AdjustmentsEnabled);
        Assert.True(p.ChromaticAberrationEnabled);
        Assert.True(p.VignetteStrength > PostProcessingProfile.Mobile.VignetteStrength);
    }

    [Fact]
    public void MobileProfile_UsesLowOverheadSafePreset()
    {
        var p = PostProcessingProfile.For(isMobile: true);

        Assert.Equal(RuntimePlatformKind.Mobile, p.Kind);
        Assert.False(p.GlowEnabled);
        Assert.False(p.TonemapAces);
        Assert.False(p.AdjustmentsEnabled);
        Assert.False(p.ChromaticAberrationEnabled);
        Assert.Equal(0f, p.MaxPulseChromaticOffset);
        Assert.True(p.VignetteStrength > 0f);
    }
}
