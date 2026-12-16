namespace Sertz.Core.Relics;

/// <summary>
/// 보관한 유물도 다시 제안하지 않는다. 공명은 장착한 유물만 결정한다.
/// </summary>
public sealed class RelicLoadout
{
    public const int Capacity = 3;
    private readonly HashSet<string> _unlocked = new(StringComparer.Ordinal);
    private readonly List<RelicDefinition> _equipped = [];
    public IReadOnlySet<string> UnlockedIds => _unlocked;
    public IReadOnlyList<RelicDefinition> Equipped => _equipped;
    public bool HasRoom => _equipped.Count < Capacity;

    public void Restore(IEnumerable<string> unlocked, IEnumerable<string>? equipped)
    {
        _unlocked.Clear();
        _unlocked.UnionWith(unlocked);
        _equipped.Clear();
        // 기존 초과 장착은 유지한다. 장착 목록이 없던 저장만 예전처럼 첫 6종을 복구한다.
        foreach (string id in (equipped ?? _unlocked.Take(6)).Distinct())
        {
            if (RelicCatalog.FindById(id) is not { } relic) continue;
            _unlocked.Add(id);
            _equipped.Add(relic);
        }
    }

    public bool Claim(RelicDefinition relic, bool equip)
    {
        if (!_unlocked.Add(relic.Id)) return false;
        if (equip && HasRoom) _equipped.Add(relic);
        return true;
    }

    public bool Toggle(RelicDefinition relic)
    {
        if (!_unlocked.Contains(relic.Id)) return false;
        if (_equipped.Remove(relic)) return true;
        if (!HasRoom) return false;
        _equipped.Add(relic);
        return true;
    }
}

public sealed record RelicDraftOffer(
    RelicDefinition Relic,
    bool MatchesCurrentSynergy,
    IReadOnlyList<RelicTag> MatchedTags
);

public static class RelicDraftEngine
{
    public static IReadOnlyList<RelicDraftOffer> RollThreeChoices(
        IEnumerable<string> ownedRelicIds,
        int seed,
        int choiceCount = 3,
        IReadOnlyList<RelicDefinition>? equipped = null,
        bool starter = false)
    {
        var ownedSet = ownedRelicIds.ToHashSet(StringComparer.Ordinal);
        if (starter && ownedSet.Count == 0)
        {
            string[] ids = ["oath_serrated_ancient_edge", "oath_starlight_pendant_echo", "oath_frost_finisher_seal"];
            return ids.Take(choiceCount).Select(id => new RelicDraftOffer(RelicCatalog.FindById(id)!, false, [])).ToList();
        }
        var active = equipped ?? RelicCatalog.All.Where(r => ownedSet.Contains(r.Id)).ToList();
        var activeTags = active.SelectMany(r => r.Tags).ToHashSet();

        var pool = RelicCatalog.All
            .Where(r => !ownedSet.Contains(r.Id))
            .ToList();

        int target = Math.Min(Math.Max(1, choiceCount), pool.Count);
        var rng = new Random(seed);
        var picks = new List<RelicDraftOffer>(target);

        for (int i = 0; i < target; i++)
        {
            var weights = pool.Select(r =>
            {
                int matched = r.Tags.Count(t => activeTags.Contains(t));
                int rarityBase = r.Rarity switch
                {
                    RelicRarity.Oath => 40,
                    RelicRarity.Resonant => 30,
                    RelicRarity.Ancient => 18,
                    _ => 20,
                };
                return rarityBase + matched * 28;
            }).ToList();

            int totalWeight = weights.Sum();
            int roll = rng.Next(totalWeight);
            int chosenIndex = 0;
            int acc = 0;
            for (int j = 0; j < pool.Count; j++)
            {
                acc += weights[j];
                if (roll < acc)
                {
                    chosenIndex = j;
                    break;
                }
            }

            var chosen = pool[chosenIndex];
            pool.RemoveAt(chosenIndex);
            var matchedTags = chosen.Tags.Where(t => activeTags.Contains(t)).ToList();
            picks.Add(new RelicDraftOffer(chosen, matchedTags.Count > 0, matchedTags));
        }

        return picks;
    }
}
