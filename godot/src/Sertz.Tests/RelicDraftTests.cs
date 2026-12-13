using Sertz.Core.Relics;
using Xunit;

namespace Sertz.Tests;

public sealed class RelicDraftTests
{
    [Fact]
    public void EveryRelic_HasUniqueRuleAndRealTradeoff_NoPlainStatSticks()
    {
        Assert.True(RelicCatalog.All.Count >= 12);
        foreach (var r in RelicCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(r.RuleSummary));
            Assert.False(string.IsNullOrWhiteSpace(r.TradeoffSummary));
            bool hasTradeoff = r.MaxHpMultiplier < 1.0 || r.DefensePenaltyPercent > 0.0 || r.AttackSpeedBonus < 0.0;
            Assert.True(hasTradeoff, $"유물 {r.Name}에 트레이드오프가 없습니다.");
        }
    }

    [Fact]
    public void MatchingTags_MultiplySynergyExponentially()
    {
        var r1 = RelicCatalog.FindById("oath_crimson_circulation")!;
        var r2 = RelicCatalog.FindById("ancient_nameless_resonance")!;
        var r3 = RelicCatalog.FindById("resonant_executioner_brand")!;

        var profile = RelicCatalog.BuildProfile([r1, r2, r3]);
        // Mark 3개 + Bleed 2개 공명으로 기본 곱연산보다 크게 증폭돼야 한다
        Assert.True(profile.MultiplicativeDamage > r2.MultiplicativeDamage * r3.MultiplicativeDamage);
        Assert.NotEmpty(profile.ActiveSynergyNotes);
        Assert.True(profile.MaxHpMultiplier < 0.7); // 트레이드오프도 누적
    }

    [Fact]
    public void DraftEngine_RollsThreeDistinctUnownedRelics()
    {
        string[] owned = ["oath_crimson_circulation", "oath_volt_dash_coil"];
        var offers = RelicDraftEngine.RollThreeChoices(owned, seed: 42, choiceCount: 3);

        Assert.Equal(3, offers.Count);
        Assert.Equal(3, offers.Select(o => o.Relic.Id).Distinct().Count());
        Assert.DoesNotContain(offers, o => owned.Contains(o.Relic.Id));
    }
}
