namespace Sertz.Core.Progression;

using Sertz.Core.Ai;
using Sertz.Core.World;

public sealed record WorldTierSpec(
    int Index,
    string Name,
    double HpMultiplier,
    double DamageMultiplier,
    double RewardMultiplier
);

public sealed record TowerFloorPlan(
    int Floor,
    bool IsBossFloor,
    int RecommendedLevel,
    IReadOnlyList<EnemyArchetype> Enemies,
    string? BossKey,
    int ExpReward,
    int GoldReward
);

public sealed record ChallengeProgress(int Tier, int Floor, int BestFloor, int RushIndex, int BestRush, int Accessory);

/// <summary>
/// Phase 4 엔드게임 도전 엔진:
/// - 4단계 월드 티어(일반 / 하드 / 카오스 / 익스트림) 리스크-보상 배율
/// - 무한의 서약 탑 (1~100층, 5층마다 정본 보스 출현 + 매 층 클리어 시 발라트로 유물 드래프트)
/// - 14보스 러시 (정본 보스 순차 연전)
/// </summary>
public sealed class EndgameChallengeEngine
{
    public static readonly IReadOnlyList<WorldTierSpec> Tiers =
    [
        new(0, "일반", 1.0, 1.0, 1.0),
        new(1, "하드", 1.8, 1.35, 1.8),
        new(2, "카오스", 3.2, 1.85, 3.2),
        new(3, "익스트림", 5.5, 2.50, 5.5),
    ];

    public int WorldTierIndex { get; private set; }
    public int TowerFloor { get; private set; } = 1;
    public int TowerBestFloor { get; private set; }
    public int BossRushIndex { get; private set; }
    public int BossRushBest { get; private set; }
    public int Accessory { get; set; } = 1;

    public ChallengeProgress Snapshot() => new(WorldTierIndex, TowerFloor, TowerBestFloor, BossRushIndex, BossRushBest, Accessory);

    public void Restore(ChallengeProgress? progress, int bossCount)
    {
        WorldTierIndex = Math.Clamp(progress?.Tier ?? 0, 0, Tiers.Count - 1);
        TowerBestFloor = Math.Clamp(progress?.BestFloor ?? 0, 0, 100);
        TowerFloor = Math.Clamp(progress?.Floor ?? 1, 1, Math.Min(100, TowerBestFloor + 1));
        BossRushBest = Math.Clamp(progress?.BestRush ?? 0, 0, bossCount);
        BossRushIndex = Math.Clamp(progress?.RushIndex ?? 0, 0, Math.Max(0, Math.Min(BossRushBest, bossCount - 1)));
        Accessory = progress?.Accessory ?? 1;
    }

    public WorldTierSpec CurrentTier => Tiers[Math.Clamp(WorldTierIndex, 0, Tiers.Count - 1)];

    public WorldTierSpec CycleWorldTier()
    {
        WorldTierIndex = (WorldTierIndex + 1) % Tiers.Count;
        return CurrentTier;
    }

    public TowerFloorPlan BuildTowerFloor(WorldCatalog? catalog, int? floorOverride = null)
    {
        int fl = Math.Clamp(floorOverride ?? TowerFloor, 1, 100);
        bool isBoss = fl % 5 == 0;
        int recLv = 3 + fl * 2;
        var tier = CurrentTier;

        var enemies = new List<EnemyArchetype>();
        string? bossKey = null;
        if (isBoss && catalog is not null && catalog.Document.Bosses.Count > 0)
        {
            var bossList = catalog.Document.Bosses;
            bossKey = bossList[(fl / 5 - 1) % bossList.Count].Key;
            enemies.Add(EnemyArchetype.Dokkaebi);
            enemies.Add(EnemyArchetype.CursedWarden);
        }
        else
        {
            int count = Math.Min(6, 3 + fl / 15);
            EnemyArchetype[] pool = [EnemyArchetype.Thought, EnemyArchetype.Dokkaebi, EnemyArchetype.CursedWarden];
            for (int i = 0; i < count; i++)
                enemies.Add(pool[(fl + i) % pool.Length]);
        }

        int exp = (int)Math.Round((85 + fl * 24) * tier.RewardMultiplier);
        int gold = (int)Math.Round((95 + fl * 28) * tier.RewardMultiplier);
        return new TowerFloorPlan(fl, isBoss, recLv, enemies, bossKey, exp, gold);
    }

    public int CompleteTowerFloor()
    {
        TowerBestFloor = Math.Max(TowerBestFloor, TowerFloor);
        TowerFloor = TowerFloor == 100 ? 1 : TowerFloor + 1;
        return TowerFloor;
    }

    public BossDefinition? GetCurrentBossRushTarget(WorldCatalog? catalog)
    {
        if (catalog is null || catalog.Document.Bosses.Count == 0) return null;
        var list = catalog.Document.Bosses;
        return list[Math.Clamp(BossRushIndex, 0, list.Count - 1)];
    }

    public bool CompleteBossRushStage(WorldCatalog? catalog)
    {
        int total = catalog?.Document.Bosses.Count ?? 14;
        BossRushBest = Math.Max(BossRushBest, BossRushIndex + 1);
        if (BossRushIndex + 1 >= total)
        {
            BossRushIndex = 0;
            return true; // Full 14-Boss Gauntlet Cleared!
        }
        BossRushIndex++;
        return false;
    }
}
