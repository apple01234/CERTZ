using Sertz.Core.Progression;
using Xunit;

namespace Sertz.Tests;

public sealed class EndgameChallengeTests
{
    [Fact]
    public void WorldTier_CyclesThroughAllFourTiers_WithIncreasingRiskAndReward()
    {
        var eng = new EndgameChallengeEngine();
        Assert.Equal("일반", eng.CurrentTier.Name);

        var t1 = eng.CycleWorldTier();
        var t2 = eng.CycleWorldTier();
        var t3 = eng.CycleWorldTier();
        var wrap = eng.CycleWorldTier();

        Assert.Equal("하드", t1.Name);
        Assert.Equal("카오스", t2.Name);
        Assert.Equal("익스트림", t3.Name);
        Assert.Equal("일반", wrap.Name);
        Assert.True(t3.HpMultiplier > t2.HpMultiplier && t2.HpMultiplier > t1.HpMultiplier);
        Assert.True(t3.RewardMultiplier > t1.RewardMultiplier);
    }

    [Fact]
    public void InfiniteTower_ScalesUpTo100Floors_AndMarksEvery5thFloorAsBoss()
    {
        var eng = new EndgameChallengeEngine();
        var f1 = eng.BuildTowerFloor(null, 1);
        var f5 = eng.BuildTowerFloor(null, 5);
        var f50 = eng.BuildTowerFloor(null, 50);

        Assert.False(f1.IsBossFloor);
        Assert.True(f5.IsBossFloor);
        Assert.True(f50.IsBossFloor);
        Assert.True(f50.GoldReward > f5.GoldReward && f5.GoldReward > f1.GoldReward);

        int next = eng.CompleteTowerFloor();
        Assert.Equal(2, next);
        Assert.Equal(1, eng.TowerBestFloor);
    }
}
