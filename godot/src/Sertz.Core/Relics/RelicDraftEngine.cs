namespace Sertz.Core.Relics;

/// <summary>
/// 직관적 3지선다 유물 빌드 카드 드래프트 엔진.
/// - 중복 제안 없음, 이미 장착한 유물 제외.
/// - 현재 보유 유물의 태그와 겹치는 후보에 시너지 가중치를 주어 빌드 발견 재미를 높인다.
/// </summary>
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
        int choiceCount = 3)
    {
        var ownedSet = ownedRelicIds.ToHashSet(StringComparer.Ordinal);
        var ownedTags = RelicCatalog.All
            .Where(r => ownedSet.Contains(r.Id))
            .SelectMany(r => r.Tags)
            .ToHashSet();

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
                int matched = r.Tags.Count(t => ownedTags.Contains(t));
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
            var matchedTags = chosen.Tags.Where(t => ownedTags.Contains(t)).ToList();
            picks.Add(new RelicDraftOffer(chosen, matchedTags.Count > 0, matchedTags));
        }

        return picks;
    }
}
