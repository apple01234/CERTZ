using Sertz.Core.Narrative;
using Xunit;

namespace Sertz.Tests;

public sealed class PlatformUiProfileTests
{
    [Fact]
    public void DesktopProfile_EnablesPcControlsAndDisplayOptions()
    {
        var p = PlatformUiProfile.For(isMobile: false);

        Assert.Equal(RuntimePlatformKind.Desktop, p.Kind);
        Assert.True(p.ShowDisplayModeToggle);
        Assert.True(p.ShowVsyncToggle);
        Assert.True(p.ShowKeyboardHints);
        Assert.True(p.ShowQuitButton);
        Assert.True(p.EnableMouseGazeTracking);
        Assert.Contains(144, p.FpsPresets);
        Assert.Contains("PC", p.StorageNote);
    }

    [Fact]
    public void MobileProfile_HidesPcOnlyOptionsAndUsesTouchTargets()
    {
        var p = PlatformUiProfile.For(isMobile: true);

        Assert.Equal(RuntimePlatformKind.Mobile, p.Kind);
        Assert.False(p.ShowDisplayModeToggle);
        Assert.False(p.ShowVsyncToggle);
        Assert.False(p.ShowKeyboardHints);
        Assert.False(p.ShowQuitButton);
        Assert.False(p.EnableMouseGazeTracking);
        Assert.True(p.MinTouchButtonHeight >= 52);
        Assert.Equal([0, 30, 60], p.FpsPresets);
        Assert.Contains("기기", p.StorageNote);
    }
}
