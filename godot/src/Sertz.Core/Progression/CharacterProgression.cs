using Sertz.Core.World;

namespace Sertz.Core.Progression;

public sealed record JournalProgress(int Spared, List<string> Stars, List<string> Flowers);

public readonly record struct EffectiveCombatStats(
    int MaxHp,
    int MaxMp,
    int Attack,
    int Defense,
    double CritRate,
    double SpeedMultiplier,
    double BossDamageMultiplier,
    double SkillMultiplier,
    double CooldownMultiplier,
    string ClassName,
    string ClassTitle,
    IReadOnlyList<string> SkillNames
);

public sealed record StageQuestStatus(
    StageQuestDefinition Definition,
    int CurrentCount,
    int TargetCount,
    bool IsCompleted
);

/// <summary>
/// main 웹 게임의 5계열 35직업 전직, 경험치/레벨, 확정 장비·물약, 구역 퀘스트 추적을
/// Godot .NET 순수 C# 코어로 이식한 상태 관리자.
/// - 자동사냥·가챠·광고·스타포스 실패 확률을 배제한다.
/// - 보스 소환수는 일반 사냥 의뢰 카운트에 포함하지 않는다 (SYSTEMS.md 준수).
/// </summary>
public sealed class CharacterProgression
{
    public static readonly string[] BaseFamilies = ["warrior", "ranger", "mage", "thief", "pirate"];

    public string ClassKey { get; private set; } = "warrior";
    public int Level { get; private set; } = 1;
    public long Exp { get; private set; }
    public int Gold { get; private set; } = 120;
    public int HpPotions { get; private set; } = 3;
    public int MpPotions { get; private set; } = 3;

    public string EquippedWeaponKey { get; private set; } = "";
    public string EquippedArmorKey { get; private set; } = "";
    public string EquippedAccessoryKey { get; private set; } = "";
    public HashSet<string> OwnedEquipmentKeys { get; } = new(StringComparer.Ordinal);

    public string CurrentStageId { get; private set; } = StoryProgressionEngine.LilacStartId;
    public HashSet<string> VisitedStages { get; } = new(StringComparer.Ordinal)
    {
        StoryProgressionEngine.StartVillageId,
        StoryProgressionEngine.LilacStartId,
    };
    public HashSet<string> CompletedQuestKeys { get; } = new(StringComparer.Ordinal);
    public HashSet<string> SeenCutscenes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> DefeatedBossKeys { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> StoryChoices { get; } = new(StringComparer.Ordinal);
    public bool YoungPrincessCleared { get; private set; }
    public bool PrologueCompleted { get; private set; }

    // 구역 내 실시간 퀘스트 카운터: key = "{stageId}:{questId}"
    private readonly Dictionary<string, int> _questProgress = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, int> QuestProgress => _questProgress;

    public static string QuestPairKey(string stageId, string questId) => $"{stageId}:{questId}";

    public void RestoreFrom(
        string classKey,
        int level,
        long exp,
        int gold,
        int hpPotions,
        int mpPotions,
        string currentStageId,
        string weaponKey,
        string armorKey,
        string accessoryKey,
        IEnumerable<string> ownedEquipment,
        IEnumerable<string> visitedStages,
        IEnumerable<string> completedQuests,
        IEnumerable<string> seenCutscenes,
        IEnumerable<string> defeatedBosses,
        IReadOnlyDictionary<string, string> storyChoices,
        bool youngPrincessCleared,
        bool prologueCompleted,
        IReadOnlyDictionary<string, int>? questProgress = null)
    {
        ClassKey = string.IsNullOrWhiteSpace(classKey) ? "warrior" : classKey;
        Level = Math.Max(1, level);
        Exp = Math.Max(0, exp);
        Gold = Math.Max(0, gold);
        HpPotions = Math.Max(0, hpPotions);
        MpPotions = Math.Max(0, mpPotions);
        CurrentStageId = string.IsNullOrWhiteSpace(currentStageId)
            ? StoryProgressionEngine.LilacStartId
            : currentStageId;
        EquippedWeaponKey = weaponKey ?? "";
        EquippedArmorKey = armorKey ?? "";
        EquippedAccessoryKey = accessoryKey ?? "";

        OwnedEquipmentKeys.Clear();
        foreach (var k in ownedEquipment) OwnedEquipmentKeys.Add(k);
        if (!string.IsNullOrEmpty(EquippedWeaponKey)) OwnedEquipmentKeys.Add(EquippedWeaponKey);
        if (!string.IsNullOrEmpty(EquippedArmorKey)) OwnedEquipmentKeys.Add(EquippedArmorKey);
        if (!string.IsNullOrEmpty(EquippedAccessoryKey)) OwnedEquipmentKeys.Add(EquippedAccessoryKey);

        VisitedStages.Clear();
        VisitedStages.Add(StoryProgressionEngine.StartVillageId);
        VisitedStages.Add(StoryProgressionEngine.LilacStartId);
        foreach (var v in visitedStages) VisitedStages.Add(v);
        VisitedStages.Add(CurrentStageId);

        CompletedQuestKeys.Clear();
        foreach (var q in completedQuests) CompletedQuestKeys.Add(q);
        _questProgress.Clear();
        if (questProgress is not null)
            foreach (var (key, count) in questProgress)
                if (count > 0 && !CompletedQuestKeys.Contains(key)) _questProgress[key] = count;

        SeenCutscenes.Clear();
        foreach (var c in seenCutscenes) SeenCutscenes.Add(c);

        DefeatedBossKeys.Clear();
        foreach (var b in defeatedBosses) DefeatedBossKeys.Add(b);

        StoryChoices.Clear();
        foreach (var kv in storyChoices) StoryChoices[kv.Key] = kv.Value;

        YoungPrincessCleared = youngPrincessCleared;
        PrologueCompleted = prologueCompleted;
    }

    public void EnterStage(string stageId)
    {
        CurrentStageId = stageId;
        VisitedStages.Add(stageId);
    }

    public void RecordChoice(string key, string choiceId)
    {
        StoryChoices[key] = choiceId;
    }

    public void MarkPrologueCompleted()
    {
        PrologueCompleted = true;
    }

    public bool MarkCutsceneSeen(string cutsceneId) => SeenCutscenes.Add(cutsceneId);

    // Each kill advances all active hunt/collection goals. Spawn only the largest remaining quota.
    public IReadOnlyList<string> FieldWave(StageDefinition stage)
    {
        var roles = stage.EnemyRoles;
        if (roles.Count == 0) return [];
        int remaining = -1, kills = 0;
        foreach (var quest in stage.Quests)
        {
            if (quest.Type is not ("hunt" or "collect") || quest.Id == "14-hw-sword") continue;
            string key = QuestPairKey(stage.Id, quest.Id);
            int progress = _questProgress.GetValueOrDefault(key);
            kills = Math.Max(kills, progress);
            remaining = Math.Max(remaining, CompletedQuestKeys.Contains(key) ? 0 : Math.Max(1, quest.ActionNeed) - progress);
        }
        if (remaining < 0) return roles;
        int start = kills / roles.Count;
        return Enumerable.Range(0, Math.Min(remaining, roles.Count)).Select(i => roles[(i + start) % roles.Count]).ToArray();
    }

    public long FieldExp(WorldCatalog catalog, StageDefinition stage, int enemiesLeft)
    {
        long basic = 22 + stage.EntranceLevel * 8;
        // Divide the exact outstanding XP across this wave, only at a local level gate.
        if (stage.Id != CurrentStageId) return basic;
        int goal = Level;
        foreach (var quest in stage.Quests)
            if (quest.Type == "level") goal = Math.Max(goal, Math.Min(220, quest.ActionNeed));
        if (goal == Level) return basic;
        long gap = -Exp;
        for (int level = Level; level < goal; level++) gap += catalog.ExpRequiredForLevel(level);
        int count = Math.Max(1, enemiesLeft);
        return Math.Max(basic, (gap + count - 1) / count);
    }

    public int GrantRewards(WorldCatalog catalog, long expGain, int goldGain)
    {
        Gold += Math.Max(0, goldGain);
        Exp += Math.Max(0L, expGain);

        int levelUps = 0;
        while (Level < 220)
        {
            long need = catalog.ExpRequiredForLevel(Level);
            if (Exp < need) break;
            Exp -= need;
            Level++;
            levelUps++;
        }

        EvaluatePassiveQuests(catalog, CurrentStageId);
        return levelUps;
    }

    public IReadOnlyList<ClassDefinition> GetPromotionOptions(WorldCatalog catalog)
    {
        var current = catalog.FindClass(ClassKey);
        if (current is null) return [];

        return catalog.Document.Classes
            .Where(c => c.Parent == current.Key)
            .OrderBy(c => c.Key, StringComparer.Ordinal)
            .ToList();
    }

    public bool CanPromote(WorldCatalog catalog, string targetClassKey)
    {
        var target = catalog.FindClass(targetClassKey);
        if (target is null) return false;
        if (target.Parent != ClassKey) return false;
        return Level >= target.ReqLevel;
    }

    public bool TryPromote(WorldCatalog catalog, string targetClassKey)
    {
        if (!CanPromote(catalog, targetClassKey)) return false;
        ClassKey = targetClassKey;
        return true;
    }

    public bool TrySwitchBaseFamily(WorldCatalog catalog, string familyKey)
    {
        if (!BaseFamilies.Contains(familyKey, StringComparer.Ordinal)) return false;
        var current = catalog.FindClass(ClassKey);
        if (current is not null && current.Tier > 1) return false;
        ClassKey = familyKey;
        return true;
    }

    public bool TryBuyAndEquip(WorldCatalog catalog, string itemKey, out string reason)
    {
        var item = catalog.FindEquipment(itemKey);
        if (item is null)
        {
            reason = "존재하지 않는 장비입니다.";
            return false;
        }
        if (Level < item.ReqLevel)
        {
            reason = $"요구 레벨 {item.ReqLevel} 이상에서 착용할 수 있어요.";
            return false;
        }
        if (!OwnedEquipmentKeys.Contains(itemKey))
        {
            if (Gold < item.Price)
            {
                reason = $"골드가 부족해요 ({item.Price:N0}G 필요).";
                return false;
            }
            Gold -= item.Price;
            OwnedEquipmentKeys.Add(itemKey);
        }

        switch (item.Kind)
        {
            case "weapon": EquippedWeaponKey = itemKey; break;
            case "armor": EquippedArmorKey = itemKey; break;
            case "accessory": EquippedAccessoryKey = itemKey; break;
        }

        reason = $"{item.Name} 장착 완료";
        return true;
    }

    public bool TryBuyPotion(WorldCatalog catalog, string potionKey, out string reason)
    {
        var con = catalog.FindConsumable(potionKey);
        if (con is null)
        {
            reason = "물약 정보를 찾지 못했어요.";
            return false;
        }
        if (Gold < con.Price)
        {
            reason = $"골드가 부족해요 ({con.Price:N0}G 필요).";
            return false;
        }

        Gold -= con.Price;
        if (con.HealHp > 0) HpPotions++;
        else MpPotions++;
        reason = $"{con.Name} 구매 완료";
        return true;
    }

    public bool TryUseHpPotion(out int healAmount)
    {
        if (HpPotions <= 0)
        {
            healAmount = 0;
            return false;
        }
        HpPotions--;
        healAmount = 45 + Level * 6;
        return true;
    }

    public bool TryUseMpPotion(out int recoverAmount)
    {
        if (MpPotions <= 0)
        {
            recoverAmount = 0;
            return false;
        }
        MpPotions--;
        recoverAmount = 40;
        return true;
    }

    public EffectiveCombatStats ComputeCombatStats(WorldCatalog catalog)
    {
        var cls = catalog.FindClass(ClassKey) ?? catalog.FindClass("warrior");
        var weapon = string.IsNullOrEmpty(EquippedWeaponKey) ? null : catalog.FindEquipment(EquippedWeaponKey);
        var armor = string.IsNullOrEmpty(EquippedArmorKey) ? null : catalog.FindEquipment(EquippedArmorKey);
        var acc = string.IsNullOrEmpty(EquippedAccessoryKey) ? null : catalog.FindEquipment(EquippedAccessoryKey);

        int baseHp = 120 + (Level - 1) * 18 + (cls?.TotalHpAdd ?? 0) + (armor?.Hp ?? 0) + (acc?.Hp ?? 0);
        int baseMp = 100 + (cls?.TotalMpAdd ?? 0);
        int rawAtk = 22 + (Level - 1) * 4 + (weapon?.Atk ?? 0) + (acc?.Atk ?? 0);
        int atk = (int)Math.Round(rawAtk * (1.0 + (cls?.TotalAtkPct ?? 0) / 100.0));
        int def = 5 + (Level - 1) / 2 + (cls?.TotalDefAdd ?? 0) + (armor?.Def ?? 0) + (acc?.Def ?? 0);
        double crit = Math.Clamp(0.12 + ((cls?.TotalCritAdd ?? 0) + (acc?.Crit ?? 0)) / 100.0, 0.05, 0.85);
        double speedMul = 1.0 + (cls?.TotalSpeedPct ?? 0) / 100.0;
        double bossMul = 1.0 + (cls?.TotalBossDmgPct ?? 0) / 100.0;

        return new EffectiveCombatStats(
            MaxHp: baseHp,
            MaxMp: baseMp,
            Attack: atk,
            Defense: def,
            CritRate: crit,
            SpeedMultiplier: speedMul,
            BossDamageMultiplier: bossMul,
            SkillMultiplier: cls?.SkillMult ?? 1.0,
            CooldownMultiplier: cls?.CdMult ?? 1.0,
            ClassName: cls?.Name ?? "전사",
            ClassTitle: cls?.Title ?? "검사",
            SkillNames: cls?.Skills ?? ["열상 참격", "화염 낙인", "공명 기폭", "무명 일섬"]
        );
    }

    public const string Prison = "lilacworld1x4";
    public const string TrainingGround = "lilacworld1x2";
    public bool HasSword => CompletedQuestKeys.Contains(QuestPairKey(Prison, "14-hw-sword"));

    public bool CanDrawSword(WorldCatalog catalog) => CurrentStageId == Prison && !HasSword
        && catalog.FindStage(Prison)!.Quests.All(q => q.Type != "level" || Level >= q.ActionNeed);

    public bool DrawSword(WorldCatalog catalog)
    {
        if (!CanDrawSword(catalog)) return false;
        var stage = catalog.FindStage(Prison)!;
        CompleteQuest(catalog, Prison, stage.Quests.Single(q => q.Id == "14-hw-sword"));
        return true;
    }

    /// <summary>
    /// 적 처치 기록. 보스 소환수(isBossSummon == true)는 일반 사냥 의뢰에 집계하지 않는다.
    /// </summary>
    public int RecordEnemyKill(WorldCatalog catalog, string stageId, bool isBossSummon)
    {
        if (isBossSummon) return 0;
        var stage = catalog.FindStage(stageId);
        if (stage is null) return 0;

        int newlyCompleted = 0;
        foreach (var q in stage.Quests)
        {
            if (q.Type is not ("hunt" or "collect") || q.Id == "14-hw-sword") continue;
            string pair = QuestPairKey(stageId, q.Id);
            if (CompletedQuestKeys.Contains(pair)) continue;

            int next = _questProgress.GetValueOrDefault(pair) + 1;
            _questProgress[pair] = next;
            if (next >= Math.Max(1, q.ActionNeed))
            {
                CompleteQuest(catalog, stageId, q);
                newlyCompleted++;
            }
        }
        return newlyCompleted;
    }

    // 적이 없는 조사 구역은 원작의 단일 조사 대상과 상호작용해 완료한다.
    public StageQuestDefinition? PendingInspection(StageDefinition stage) =>
        stage.Id == CurrentStageId && stage.EnemyRoles.Count == 0 && !stage.IsBoss
            ? stage.Quests.FirstOrDefault(q => q.Type == "collect" && !CompletedQuestKeys.Contains(QuestPairKey(stage.Id, q.Id)))
            : null;

    public bool Inspect(WorldCatalog catalog, StageDefinition stage)
    {
        if (PendingInspection(stage) is not { } quest) return false;
        CompleteQuest(catalog, stage.Id, quest);
        return true;
    }

    public int RecordBossDefeat(WorldCatalog catalog, string stageId, string bossKey)
    {
        if (!string.IsNullOrWhiteSpace(bossKey))
        {
            DefeatedBossKeys.Add(bossKey);
        }

        var stage = catalog.FindStage(stageId);
        if (stage is null) return 0;

        int newlyCompleted = 0;
        foreach (var q in stage.Quests)
        {
            if (q.Type != "boss") continue;
            string pair = QuestPairKey(stageId, q.Id);
            if (CompletedQuestKeys.Contains(pair)) continue;
            _questProgress[pair] = Math.Max(1, q.ActionNeed);
            CompleteQuest(catalog, stageId, q);
            newlyCompleted++;
        }
        return newlyCompleted;
    }

    public int RecordDialogueCompleted(WorldCatalog catalog, string stageId)
    {
        var stage = catalog.FindStage(stageId);
        if (stage is null) return 0;

        int newlyCompleted = 0;
        foreach (var q in stage.Quests)
        {
            if (q.Type is not ("talk" or "reach")) continue;
            if (q.Type == "reach" && !AreCombatQuestsCleared(catalog, stageId)) continue;
            string pair = QuestPairKey(stageId, q.Id);
            if (CompletedQuestKeys.Contains(pair)) continue;
            _questProgress[pair] = 1;
            CompleteQuest(catalog, stageId, q);
            newlyCompleted++;
        }
        return newlyCompleted;
    }

    public void EvaluatePassiveQuests(WorldCatalog catalog, string stageId)
    {
        var stage = catalog.FindStage(stageId);
        if (stage is null) return;

        foreach (var q in stage.Quests)
        {
            if (q.Type != "level") continue;
            string pair = QuestPairKey(stageId, q.Id);
            if (CompletedQuestKeys.Contains(pair)) continue;
            if (Level >= q.ActionNeed)
            {
                _questProgress[pair] = q.ActionNeed;
                CompleteQuest(catalog, stageId, q);
            }
        }
    }

    public IReadOnlyList<StageQuestStatus> GetStageQuestStatuses(WorldCatalog catalog, string stageId)
    {
        var stage = catalog.FindStage(stageId);
        if (stage is null) return [];

        EvaluatePassiveQuests(catalog, stageId);
        return stage.Quests.Select(q =>
        {
            string pair = QuestPairKey(stageId, q.Id);
            bool done = CompletedQuestKeys.Contains(pair);
            int target = Math.Max(1, q.ActionNeed);
            int cur = done
                ? target
                : q.Type == "level"
                    ? Math.Min(Level, target)
                    : _questProgress.GetValueOrDefault(pair);
            return new StageQuestStatus(q, cur, target, done);
        }).ToList();
    }

    public bool AreCombatQuestsCleared(WorldCatalog catalog, string stageId)
    {
        var stage = catalog.FindStage(stageId);
        if (stage is null) return true;
        if (stage.IsVillage) return true;

        EvaluatePassiveQuests(catalog, stageId);
        foreach (var q in stage.Quests)
        {
            if (q.Type == "reach") continue;
            if (!CompletedQuestKeys.Contains(QuestPairKey(stageId, q.Id)))
            {
                return false;
            }
        }
        return true;
    }

    private void CompleteQuest(WorldCatalog catalog, string stageId, StageQuestDefinition quest)
    {
        string pair = QuestPairKey(stageId, quest.Id);
        if (!CompletedQuestKeys.Add(pair)) return;
        _questProgress.Remove(pair);

        long expReward = (long)Math.Round(quest.RewardExp * catalog.Document.QuestExpMultiplier);
        Gold += Math.Max(0, quest.RewardGold);
        Exp += Math.Max(0L, expReward);

        while (Level < 220)
        {
            long need = catalog.ExpRequiredForLevel(Level);
            if (Exp < need) break;
            Exp -= need;
            Level++;
        }

        // CANON.md: lilacworld15x4 의뢰 완료 시 youngPrincessCleared 기록
        if (stageId == StoryProgressionEngine.LilacFinalId && AreCombatQuestsCleared(catalog, stageId))
        {
            YoungPrincessCleared = true;
        }
    }

    public bool TryPurchaseSupply(WorldCatalog catalog, int goldCost, long expGain, int potionGain)
    {
        if (goldCost < 0 || Gold < goldCost) return false;
        Gold -= goldCost;
        if (potionGain > 0) HpPotions += potionGain;
        if (expGain > 0) GrantRewards(catalog, expGain, 0);
        return true;
    }
}
