using Sertz.Core.Relics;
using Sertz.Core.Save;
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

    [Fact]
    public void FirstLesson_OffersComboDodgeOrFinisherOnlyWhenCollectionIsEmpty()
    {
        var first = RelicDraftEngine.RollThreeChoices([], 42, starter: true);
        Assert.Collection(first,
            card => Assert.True(card.Relic.BasicComboAppliesBleed),
            card => Assert.True(card.Relic.PerfectDodgeGrantsShield),
            card => Assert.True(card.Relic.ChillOnComboFinisher));
        string owned = first[0].Relic.Id;
        var later = RelicDraftEngine.RollThreeChoices([owned], 42, starter: true);
        Assert.DoesNotContain(later, card => card.Relic.Id == owned);
    }

    [Fact]
    public void StoredRelics_AreExcludedButDoNotContributeSynergy()
    {
        var held = RelicCatalog.FindById("oath_crimson_circulation")!;
        var remaining = RelicCatalog.FindById("oath_serrated_ancient_edge")!;
        var owned = RelicCatalog.All.Select(r => r.Id).Where(id => id != remaining.Id).ToList();
        var stored = Assert.Single(RelicDraftEngine.RollThreeChoices(owned, 9, equipped: []));
        Assert.Equal(remaining, stored.Relic);
        Assert.False(stored.MatchesCurrentSynergy);
        var active = Assert.Single(RelicDraftEngine.RollThreeChoices(owned, 9, equipped: [held]));
        Assert.Equal(RelicTag.Bleed, Assert.Single(active.MatchedTags));
        Assert.Empty(RelicDraftEngine.RollThreeChoices(owned.Append(remaining.Id), 9));
    }

    [Fact]
    public void ThreeSlots_AllowStorageAndSwappingWithoutLosingUnlocks()
    {
        var loadout = new RelicLoadout();
        var items = RelicCatalog.All;
        Assert.False(loadout.Toggle(items[0]));
        Assert.True(loadout.Claim(items[0], equip: false));
        Assert.Empty(loadout.Equipped);
        Assert.False(loadout.Claim(items[0], equip: true));
        foreach (var r in items.Skip(1).Take(4)) Assert.True(loadout.Claim(r, equip: true));
        Assert.Equal(3, loadout.Equipped.Count);
        Assert.False(loadout.Toggle(items[4]));
        Assert.True(loadout.Toggle(items[1]));
        Assert.True(loadout.Toggle(items[4]));
        Assert.Contains(items[4], loadout.Equipped);
        Assert.Equal(5, loadout.UnlockedIds.Count);
        loadout.Restore([], []);
        Assert.Empty(loadout.UnlockedIds);
        Assert.Empty(loadout.Equipped);
    }

    [Fact]
    public void SaveRoundTrip_PreservesLegacyOverfillAndExplicitEmptySlots()
    {
        var ids = RelicCatalog.All.Take(7).Select(r => r.Id).ToList();
        var loadout = new RelicLoadout();
        var save = new SertzSavePayload { UnlockedRelicIds = ids };
        foreach (var equipped in new List<string>?[] { null, ids, [] })
        {
            string json = SertzSaveStore.SerializeWithIntegrity(save with { EquippedRelicIds = equipped });
            var payload = SertzSaveStore.DeserializeAndVerify(json).Payload!;
            loadout.Restore(payload.UnlockedRelicIds, payload.EquippedRelicIds);
            Assert.Equal(equipped ?? ids.Take(6).ToList(), loadout.Equipped.Select(r => r.Id));
            Assert.True(loadout.UnlockedIds.SetEquals(ids));
        }
    }
}
