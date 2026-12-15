using System.Text.Json;
using System.Text.Json.Serialization;
using Sertz.Core.Narrative;

namespace Sertz.Core.World;

public sealed record StoryVillageMeta(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("subtitle")] string Subtitle,
    [property: JsonPropertyName("after")] string After,
    [property: JsonPropertyName("before")] string Before
);

public sealed record VillageNpcDefinition(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("lines")] List<PrologueLine> Lines
);

public sealed record StageQuestDefinition(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("desc")] string Desc,
    [property: JsonPropertyName("targetLabel")] string TargetLabel,
    [property: JsonPropertyName("rawNeed")] int RawNeed,
    [property: JsonPropertyName("actionNeed")] int ActionNeed,
    [property: JsonPropertyName("rewardGold")] int RewardGold,
    [property: JsonPropertyName("rewardExp")] int RewardExp,
    [property: JsonPropertyName("lines")] List<PrologueLine> Lines
);

public sealed record StageDefinition(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("subtitle")] string Subtitle,
    [property: JsonPropertyName("region")] string Region,
    [property: JsonPropertyName("chapterKey")] string ChapterKey,
    [property: JsonPropertyName("chapterNumber")] int ChapterNumber,
    [property: JsonPropertyName("subIndex")] int SubIndex,
    [property: JsonPropertyName("isVillage")] bool IsVillage,
    [property: JsonPropertyName("isBoss")] bool IsBoss,
    [property: JsonPropertyName("bossKey")] string BossKey,
    [property: JsonPropertyName("next")] string Next,
    [property: JsonPropertyName("prev")] string Prev,
    [property: JsonPropertyName("returnVillage")] string ReturnVillage,
    [property: JsonPropertyName("terrain")] string Terrain,
    [property: JsonPropertyName("bgColor")] string BgColor,
    [property: JsonPropertyName("entranceLevel")] int EntranceLevel,
    [property: JsonPropertyName("enemyRoles")] List<string> EnemyRoles,
    [property: JsonPropertyName("introLines")] List<PrologueLine> IntroLines,
    [property: JsonPropertyName("bossIntroLines")] List<PrologueLine> BossIntroLines,
    [property: JsonPropertyName("villageNpcs")] List<VillageNpcDefinition> VillageNpcs,
    [property: JsonPropertyName("quests")] List<StageQuestDefinition> Quests
);

public sealed record ClassDefinition(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("tier")] int Tier,
    [property: JsonPropertyName("parent")] string Parent,
    [property: JsonPropertyName("family")] string Family,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("color")] string Color,
    [property: JsonPropertyName("desc")] string Desc,
    [property: JsonPropertyName("reqLevel")] int ReqLevel,
    [property: JsonPropertyName("totalAtkPct")] int TotalAtkPct,
    [property: JsonPropertyName("totalCritAdd")] int TotalCritAdd,
    [property: JsonPropertyName("totalDefAdd")] int TotalDefAdd,
    [property: JsonPropertyName("totalHpAdd")] int TotalHpAdd,
    [property: JsonPropertyName("totalMpAdd")] int TotalMpAdd,
    [property: JsonPropertyName("totalSpeedPct")] int TotalSpeedPct,
    [property: JsonPropertyName("totalBossDmgPct")] int TotalBossDmgPct,
    [property: JsonPropertyName("cdMult")] double CdMult,
    [property: JsonPropertyName("skillMult")] double SkillMult,
    [property: JsonPropertyName("skills")] List<string> Skills
);

public sealed record BossDefinition(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("hp")] int Hp,
    [property: JsonPropertyName("atk")] int Atk,
    [property: JsonPropertyName("speed")] int Speed,
    [property: JsonPropertyName("exp")] int Exp,
    [property: JsonPropertyName("gold")] int Gold,
    [property: JsonPropertyName("spriteKey")] string SpriteKey,
    [property: JsonPropertyName("portraitKey")] string PortraitKey,
    [property: JsonPropertyName("repelOnly")] bool RepelOnly,
    [property: JsonPropertyName("signature")] string Signature,
    [property: JsonPropertyName("p1Patterns")] List<string> P1Patterns,
    [property: JsonPropertyName("p2Patterns")] List<string> P2Patterns,
    [property: JsonPropertyName("p3Patterns")] List<string> P3Patterns,
    [property: JsonPropertyName("introLines")] List<PrologueLine> IntroLines
);

public sealed record EquipmentDefinition(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("tier")] string Tier,
    [property: JsonPropertyName("reqLevel")] int ReqLevel,
    [property: JsonPropertyName("price")] int Price,
    [property: JsonPropertyName("atk")] int Atk,
    [property: JsonPropertyName("def")] int Def,
    [property: JsonPropertyName("hp")] int Hp,
    [property: JsonPropertyName("crit")] int Crit
);

public sealed record ConsumableDefinition(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("price")] int Price,
    [property: JsonPropertyName("healHp")] int HealHp,
    [property: JsonPropertyName("healMp")] int HealMp
);

public sealed record TrainingRegionDefinition(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("recommendedLevel")] int RecommendedLevel,
    [property: JsonPropertyName("terrain")] string Terrain,
    [property: JsonPropertyName("bossKey")] string? BossKey,
    [property: JsonPropertyName("enemyRoles")] List<string> EnemyRoles
);

public sealed record WorldDocument(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("sourceCommitRef")] string SourceCommitRef,
    [property: JsonPropertyName("questExpMultiplier")] double QuestExpMultiplier,
    [property: JsonPropertyName("fifthJobLevel")] int FifthJobLevel,
    [property: JsonPropertyName("storyVillages")] List<StoryVillageMeta> StoryVillages,
    [property: JsonPropertyName("expToNext")] List<long> ExpToNext,
    [property: JsonPropertyName("stages")] List<StageDefinition> Stages,
    [property: JsonPropertyName("classes")] List<ClassDefinition> Classes,
    [property: JsonPropertyName("bosses")] List<BossDefinition> Bosses,
    [property: JsonPropertyName("equipment")] List<EquipmentDefinition> Equipment,
    [property: JsonPropertyName("consumables")] List<ConsumableDefinition> Consumables,
    [property: JsonPropertyName("trainingRegions")] List<TrainingRegionDefinition> TrainingRegions
);

/// <summary>
/// main 웹 게임에서 추출한 정본 WorldData.json 카탈로그.
/// </summary>
public sealed class WorldCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly Dictionary<string, StageDefinition> _stagesById;
    private readonly Dictionary<string, ClassDefinition> _classesByKey;
    private readonly Dictionary<string, BossDefinition> _bossesByKey;
    private readonly Dictionary<string, EquipmentDefinition> _equipmentByKey;
    private readonly Dictionary<string, ConsumableDefinition> _consumablesByKey;

    public WorldDocument Document { get; }

    public WorldCatalog(WorldDocument document)
    {
        Document = document;
        _stagesById = document.Stages.ToDictionary(s => s.Id, StringComparer.Ordinal);
        _classesByKey = document.Classes.ToDictionary(c => c.Key, StringComparer.Ordinal);
        _bossesByKey = document.Bosses.ToDictionary(b => b.Key, StringComparer.Ordinal);
        _equipmentByKey = document.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
        _consumablesByKey = document.Consumables.ToDictionary(c => c.Key, StringComparer.Ordinal);
    }

    public static WorldCatalog LoadFromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<WorldDocument>(json, JsonOptions)
            ?? throw new InvalidOperationException("WorldData.json 역직렬화에 실패했습니다.");
        // 웹판은 각 행성의 끝에서 별도 메뉴를 열지만 이 판에서는 같은 차원문으로 이어진다.
        foreach (var (from, to) in new[] { ("lilacworld15x4", "dlcstargatev"), ("dlcstargate10", "dlcprisma1"),
                     ("dlcprisma10", "dlcreverse1"), ("dlcreverse10", "dlcneocity1") })
        {
            int a = doc.Stages.FindIndex(s => s.Id == from), b = doc.Stages.FindIndex(s => s.Id == to);
            if (a < 0 || b < 0) continue;
            if (string.IsNullOrEmpty(doc.Stages[a].Next)) doc.Stages[a] = doc.Stages[a] with { Next = to };
            if (string.IsNullOrEmpty(doc.Stages[b].Prev)) doc.Stages[b] = doc.Stages[b] with { Prev = from };
        }
        return new WorldCatalog(doc);
    }

    public StageDefinition? FindStage(string id) =>
        _stagesById.TryGetValue(id, out var st) ? st : null;

    public ClassDefinition? FindClass(string key) =>
        _classesByKey.TryGetValue(key, out var cls) ? cls : null;

    public BossDefinition? FindBoss(string key) =>
        _bossesByKey.TryGetValue(key, out var boss) ? boss : null;

    public EquipmentDefinition? FindEquipment(string key) =>
        _equipmentByKey.TryGetValue(key, out var eq) ? eq : null;

    public ConsumableDefinition? FindConsumable(string key) =>
        _consumablesByKey.TryGetValue(key, out var con) ? con : null;

    public long ExpRequiredForLevel(int level)
    {
        if (Document.ExpToNext.Count == 0) return Math.Max(50L, level * 60L);
        int idx = Math.Clamp(level - 1, 0, Document.ExpToNext.Count - 1);
        return Math.Max(20L, Document.ExpToNext[idx]);
    }

    public IEnumerable<string> AllAuditTexts()
    {
        foreach (var s in Document.Stages)
        {
            yield return s.Name;
            yield return s.Subtitle;
            foreach (var l in s.IntroLines) { yield return l.Speaker; yield return l.Text; }
            foreach (var l in s.BossIntroLines) { yield return l.Speaker; yield return l.Text; }
            foreach (var npc in s.VillageNpcs)
            {
                yield return npc.Name;
                foreach (var l in npc.Lines) { yield return l.Speaker; yield return l.Text; }
            }
            foreach (var q in s.Quests) { yield return q.Title; yield return q.Desc; yield return q.TargetLabel; }
        }
        foreach (var c in Document.Classes)
        {
            yield return c.Name;
            yield return c.Title;
            yield return c.Desc;
            foreach (var sk in c.Skills) yield return sk;
        }
        foreach (var b in Document.Bosses)
        {
            yield return b.Name;
            foreach (var l in b.IntroLines) { yield return l.Speaker; yield return l.Text; }
        }
        foreach (var e in Document.Equipment) yield return e.Name;
        foreach (var con in Document.Consumables) yield return con.Name;
    }
}
