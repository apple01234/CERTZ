using Sertz.Core.Combat;
using Xunit;

namespace Sertz.Tests;

public sealed class DamageAndDefenseTests
{
    [Fact]
    public void AdditiveBuffLayer_CapsAtTwoPointZero()
    {
        var input = new DamageInput(
            AtkTotal: 100,
            SkillMultiplier: 1.0,
            IsSkill: true,
            RageMultiplier: 2.5,       // +1.5
            ResonanceBonus: 1.0,       // +1.0
            RelicAdditiveBonus: 1.5    // +1.5 → 총 4.0이지만 상한 2.0으로 절단
        );

        double mult = DamageModel.ComputeMultiplier(in input);
        // SkillBasePower(1.25) * (1 + BuffSumCap(2.0)) = 3.75
        Assert.Equal(3.75, mult, precision: 5);
    }

    [Fact]
    public void DefenseMitigation_CapsAt75PercentAndGuaranteesMinOne()
    {
        var heavyBoss = new DefenderStats(FlatDefense: 10, DefensePercent: 0.99);
        int mitigated = DamageModel.MitigateEnemyDamage(110, in heavyBoss, out double effPct);
        Assert.Equal(0.75, effPct, precision: 5);
        Assert.Equal(25, mitigated);

        int floorHit = DamageModel.MitigateEnemyDamage(5, new DefenderStats(FlatDefense: 999, DefensePercent: 0.75), out _);
        Assert.Equal(1, floorHit);
    }

    [Fact]
    public void CounterWindowAndCrit_AmplifyFinalDamage()
    {
        var normal = DamageModel.Resolve(
            new DamageInput(AtkTotal: 50, SkillMultiplier: 1.5, IsSkill: false),
            new DefenderStats()
        );
        var counterCrit = DamageModel.Resolve(
            new DamageInput(AtkTotal: 50, SkillMultiplier: 1.5, IsSkill: false, IsCritical: true, CriticalDamageMultiplier: 1.8, IsCounterWindow: true),
            new DefenderStats()
        );

        Assert.True(counterCrit.FinalDamage > normal.FinalDamage * 2);
        Assert.True(counterCrit.HitCounterWindow);
    }
}
