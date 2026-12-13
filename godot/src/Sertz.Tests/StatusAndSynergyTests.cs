using Sertz.Core.Combat;
using Xunit;

namespace Sertz.Tests;

public sealed class StatusAndSynergyTests
{
    [Fact]
    public void SevenStatuses_SaturateAtMaxStacksAndRespectCaps()
    {
        Assert.Equal(7, StatusEffects.Definitions.Count);

        IReadOnlyList<ActiveStatus> list = [];
        list = StatusEffects.ApplyStatus(list, StatusKey.Chill, 99);
        list = StatusEffects.ApplyStatus(list, StatusKey.Shock, 99);
        list = StatusEffects.ApplyStatus(list, StatusKey.Mark, 99);
        list = StatusEffects.ApplyStatus(list, StatusKey.Weaken, 99);

        var agg = StatusEffects.Aggregate(list);
        Assert.Equal(3, agg[StatusKey.Chill]);
        Assert.Equal(2, agg[StatusKey.Shock]);
        Assert.Equal(4, agg[StatusKey.Mark]);
        Assert.Equal(4, agg[StatusKey.Weaken]);

        Assert.InRange(StatusEffects.ReceivedDamageMultiplier(list), 1.55, StatusEffects.MaxReceivedMultiplier);
        Assert.Equal(0.24, StatusEffects.CritChanceBonus(list), precision: 5);
        Assert.Equal(0.60, StatusEffects.AttackMultiplierFromStatuses(list), precision: 5);
    }

    [Fact]
    public void BloodBurst_TriggersOnBleedAndMark_AndOptionallyPreservesOneBleed()
    {
        IReadOnlyList<ActiveStatus> list = [];
        list = StatusEffects.ApplyStatus(list, StatusKey.Bleed, 3);
        list = StatusEffects.ApplyStatus(list, StatusKey.Mark, 2);

        var syn = SynergyReactions.TryTrigger(list, new SynergyContext(AttackerAtk: 50, PreserveOneBleedStack: true));
        Assert.NotNull(syn);
        Assert.Equal(SynergyReactionType.BloodBurst, syn!.Type);
        Assert.True(syn.BonusDamage > 100);

        var remaining = StatusEffects.Aggregate(syn.RemainingStatuses);
        Assert.Equal(1, remaining.GetValueOrDefault(StatusKey.Bleed, 0));
        Assert.Equal(0, remaining.GetValueOrDefault(StatusKey.Mark, 0));
    }

    [Fact]
    public void ChainDetonator_And_Overload_TriggerDeterministically()
    {
        IReadOnlyList<ActiveStatus> shockMark = [];
        shockMark = StatusEffects.ApplyStatus(shockMark, StatusKey.Shock, 2);
        shockMark = StatusEffects.ApplyStatus(shockMark, StatusKey.Mark, 1);

        var chain = SynergyReactions.TryTrigger(shockMark, new SynergyContext(AttackerAtk: 50, ExtraChainTargets: 2));
        Assert.NotNull(chain);
        Assert.Equal(SynergyReactionType.ChainDetonator, chain!.Type);
        Assert.Equal(5, chain.ChainTargets);
        Assert.Equal(1, StatusEffects.Aggregate(chain.RemainingStatuses).GetValueOrDefault(StatusKey.Stun, 0));

        IReadOnlyList<ActiveStatus> chillShock = [];
        chillShock = StatusEffects.ApplyStatus(chillShock, StatusKey.Chill, 2);
        chillShock = StatusEffects.ApplyStatus(chillShock, StatusKey.Shock, 1);

        var overload = SynergyReactions.TryTrigger(chillShock, new SynergyContext(AttackerAtk: 50));
        Assert.NotNull(overload);
        Assert.Equal(SynergyReactionType.Overload, overload!.Type);
        Assert.Equal(2, StatusEffects.Aggregate(overload.RemainingStatuses).GetValueOrDefault(StatusKey.Weaken, 0));
    }
}
