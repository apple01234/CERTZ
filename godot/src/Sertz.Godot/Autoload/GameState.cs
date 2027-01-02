using Godot;
using Sertz.Core.Narrative;
using Sertz.Core.Progression;
using Sertz.Core.Relics;
using Sertz.Core.Save;
using Sertz.Core.World;

namespace Sertz.Godot.Autoload;

// A local battle costume only. Dialogue, progression and network identity still use the story cast.
internal sealed record BattleLook(string Id, string Name, string Color)
{
    public static readonly BattleLook[] Choices = [
        new("lilac", "라일락", "e2bcff"), new("vellica", "벨리카", "84e7ff"),
        new("lucy", "루시", "c1ffb2"), new("scarlet", "스칼렛", "ff99ab"), new("haru", "하루", "92d4ff")
    ];
    public static BattleLook? Find(string id) => Array.Find(Choices, look => look.Id == id);
    public Texture2D Face => GD.Load<Texture2D>($"res://assets/illustrations/{Id}-face.webp");
}

public enum GameRunMode
{
    StoryCampaign,
    TrainingArena,
}

/// <summary>
/// SERTZ Godot 리메이크 통합 게임 상태 Autoload.
/// - 정본 WorldData.json(116구역·35직업·14보스·장비)과 Prologue.json(13스텝·선택지)을 로드한다.
/// - 캠페인 진행(CharacterProgression)과 런 유물 빌드(RelicBuildProfile)를 SaveManager와 동기화한다.
/// - 자동사냥·일일숙제·가챠·광고·스타포스 상태를 일절 두지 않는다.
/// </summary>
public partial class GameState : Node
{
    internal BattleLook Look { get; set; } = BattleLook.Choices[0];
    public static GameState? Instance { get; private set; }

    [Signal]
    public delegate void RelicProfileUpdatedEventHandler();

    [Signal]
    public delegate void SynergyTriggeredEventHandler(string displayName, string subtitle, int bonusDamage);

    [Signal]
    public delegate void WaveChangedEventHandler(int waveNumber, string waveTitle);

    [Signal]
    public delegate void ProgressionUpdatedEventHandler();

    public WorldCatalog? Catalog { get; private set; }
    public PrologueDocument? Prologue { get; private set; }
    public CharacterProgression Progression { get; } = new();
    public EndgameChallengeEngine Challenges { get; } = new();
    public int SparedCount { get; set; }
    public HashSet<string> DiscoveredStars { get; } = [];
    public HashSet<string> HeardFlowers { get; } = [];

    private void RestoreJournal(JournalProgress? journal)
    {
        SparedCount = Math.Max(0, journal?.Spared ?? 0);
        DiscoveredStars.Clear();
        HeardFlowers.Clear();
        DiscoveredStars.UnionWith(journal?.Stars ?? []);
        HeardFlowers.UnionWith(journal?.Flowers ?? []);
    }
    public InventoryPluginBridge InventoryPlugin { get; } = new();
    public GameRunMode RunMode { get; set; } = GameRunMode.StoryCampaign;

    public int RunSeed { get; private set; } = 20261213;
    public int CurrentWave { get; private set; } = 1;
    private readonly RelicLoadout _relics = new();
    public IReadOnlyList<RelicDefinition> EquippedRelics => _relics.Equipped;
    public IReadOnlySet<string> UnlockedRelicIds => _relics.UnlockedIds;
    public RelicBuildProfile BuildProfile { get; private set; } = RelicCatalog.BuildProfile([]);

    public override void _EnterTree()
    {
        Instance = this;
        LoadCanonicalData();
    }

    public override void _Ready()
    {
        if (Ui.VirtualTouchControls.Enabled) GetWindow().ContentScaleFactor = 1.5f;
        InventoryPlugin.Initialize(Catalog);
        SyncFromSave();
    }

    public void LoadCanonicalData()
    {
        if (Catalog is null && global::Godot.FileAccess.FileExists("res://Data/WorldData.json"))
        {
            using var f = global::Godot.FileAccess.Open("res://Data/WorldData.json", global::Godot.FileAccess.ModeFlags.Read);
            if (f is not null)
            {
                Catalog = WorldCatalog.LoadFromJson(f.GetAsText());
            }
        }

        if (Prologue is null && global::Godot.FileAccess.FileExists("res://Data/Prologue.json"))
        {
            using var f = global::Godot.FileAccess.Open("res://Data/Prologue.json", global::Godot.FileAccess.ModeFlags.Read);
            if (f is not null)
            {
                Prologue = PrologueLoader.LoadFromJson(f.GetAsText());
            }
        }
    }

    public void SyncFromSave()
    {
        var save = SaveManager.Instance?.CurrentSave;
        if (save is null) return;

        Progression.RestoreFrom(
            save.ClassKey,
            save.Level,
            save.Exp,
            save.Gold,
            save.HpPotions,
            save.MpPotions,
            save.CurrentStageId,
            save.EquippedWeaponKey,
            save.EquippedArmorKey,
            save.EquippedAccessoryKey,
            save.OwnedEquipmentKeys,
            save.VisitedStages,
            save.CompletedQuestKeys,
            save.SeenCutscenes,
            save.DefeatedBossKeys,
            save.StoryChoices,
            save.YoungPrincessCleared,
            save.PrologueCompleted,
            save.QuestProgress
        );

        Challenges.Restore(save.Challenges, Catalog?.Document.Bosses.Count ?? 0);
        RestoreJournal(save.Journal);
        _relics.Restore(save.UnlockedRelicIds, save.EquippedRelicIds);
        BuildProfile = RelicCatalog.BuildProfile(EquippedRelics);
        NotifyProgressionChanged();
    }

    public bool StartNewCampaign()
    {
        if (SaveManager.Instance is not { } manager || Catalog is null || Prologue is null) return false;
        var previous = manager.CurrentSave;
        var fresh = new SertzSavePayload
        {
            CurrentChapterId = Catalog.FindStage(StoryProgressionEngine.LilacStartId)?.ChapterKey ?? "lilac_world",
            RunsCompleted = previous.RunsCompleted,
            BestWaveReached = previous.BestWaveReached,
            ScreenShakeScale = previous.ScreenShakeScale,
            FlashIntensityScale = previous.FlashIntensityScale,
            HitstopEnabled = previous.HitstopEnabled,
            Muted = previous.Muted,
        };
        // Commit first. A failed overwrite leaves both the live campaign and its file untouched.
        if (!manager.Save(fresh, replaceDamaged: true)) return false;
        RunSeed = (int)(Time.GetUnixTimeFromSystem() % int.MaxValue);
        ContinueCampaign();
        return true;
    }

    public void ContinueCampaign()
    {
        RunMode = GameRunMode.StoryCampaign;
        SyncFromSave();
    }

    public void StartNewRun(int? seed = null)
    {
        RunSeed = seed ?? (int)(Time.GetUnixTimeFromSystem() % int.MaxValue);
        CurrentWave = 1;
        _relics.Restore([], []);
        BuildProfile = RelicCatalog.BuildProfile(EquippedRelics);
        NotifyProgressionChanged();
        EmitSignal(SignalName.WaveChanged, CurrentWave, "에델리오나 외곽 — 사념체 습격");
    }

    public void AdvanceWave(int waveNumber, string title)
    {
        CurrentWave = waveNumber;
        EmitSignal(SignalName.WaveChanged, CurrentWave, title);
    }

    public void ClaimRelic(RelicDefinition relic, bool equip)
    {
        if (_relics.Claim(relic, equip)) ApplyRelicChange();
    }

    public bool ToggleRelic(RelicDefinition relic)
    {
        if (!_relics.Toggle(relic)) return false;
        ApplyRelicChange();
        return true;
    }

    private void ApplyRelicChange()
    {
        BuildProfile = RelicCatalog.BuildProfile(EquippedRelics);
        NotifyProgressionChanged();
        SaveCampaignProgress();
    }

    public void NotifySynergy(string displayName, string subtitle, int bonusDamage)
    {
        EmitSignal(SignalName.SynergyTriggered, displayName, subtitle, bonusDamage);
    }

    public void NotifyProgressionChanged()
    {
        InventoryPlugin.Sync(Progression, RelicCatalog.All.Where(r => UnlockedRelicIds.Contains(r.Id)).ToList());
        EmitSignal(SignalName.ProgressionUpdated);
        EmitSignal(SignalName.RelicProfileUpdated);
    }

    public EffectiveCombatStats GetEffectiveCombatStats()
    {
        if (Catalog is not null)
        {
            return Progression.ComputeCombatStats(Catalog);
        }
        return new EffectiveCombatStats(
            MaxHp: 220,
            MaxMp: 100,
            Attack: 42,
            Defense: 5,
            CritRate: 0.15,
            SpeedMultiplier: 1.0,
            BossDamageMultiplier: 1.08,
            SkillMultiplier: 1.0,
            CooldownMultiplier: 1.0,
            ClassName: "전사",
            ClassTitle: "검사",
            SkillNames: ["열상 참격", "화염 낙인", "공명 기폭", "무명 일섬"]
        );
    }

    public bool SaveArenaResult(bool completed)
    {
        if (SaveManager.Instance is not { } manager || RunMode != GameRunMode.TrainingArena) return false;
        var prev = manager.CurrentSave;
        return manager.Save(prev with
        {
            TrainingOnly = !manager.CanContinue,
            RunsCompleted = prev.RunsCompleted + (completed ? 1 : 0),
            BestWaveReached = Math.Max(prev.BestWaveReached, completed ? 4 : CurrentWave),
        });
    }

    public bool SaveCampaignProgress()
    {
        if (SaveManager.Instance is not { CanContinue: true } manager || RunMode != GameRunMode.StoryCampaign) return false;
        var prev = manager.CurrentSave;

        var updated = prev with
        {
            CurrentChapterId = Catalog?.FindStage(Progression.CurrentStageId)?.ChapterKey ?? "lilac_world",
            CurrentStageId = Progression.CurrentStageId,
            ClassKey = Progression.ClassKey,
            Level = Progression.Level,
            Exp = Progression.Exp,
            Gold = Progression.Gold,
            HpPotions = Progression.HpPotions,
            MpPotions = Progression.MpPotions,
            EquippedWeaponKey = Progression.EquippedWeaponKey,
            EquippedArmorKey = Progression.EquippedArmorKey,
            EquippedAccessoryKey = Progression.EquippedAccessoryKey,
            OwnedEquipmentKeys = Progression.OwnedEquipmentKeys.ToList(),
            VisitedStages = Progression.VisitedStages.ToList(),
            CompletedQuestKeys = Progression.CompletedQuestKeys.ToList(),
            QuestProgress = new(Progression.QuestProgress),
            SeenCutscenes = Progression.SeenCutscenes.ToList(),
            DefeatedBossKeys = Progression.DefeatedBossKeys.ToList(),
            StoryChoices = new Dictionary<string, string>(Progression.StoryChoices),
            YoungPrincessCleared = Progression.YoungPrincessCleared,
            PrologueCompleted = Progression.PrologueCompleted,
            BossDioDefeated = prev.BossDioDefeated || Progression.DefeatedBossKeys.Contains("dio"),
            UnlockedRelicIds = UnlockedRelicIds.ToList(),
            EquippedRelicIds = EquippedRelics.Select(r => r.Id).ToList(),
            Challenges = Challenges.Snapshot(),
            Journal = new(SparedCount, [.. DiscoveredStars], [.. HeardFlowers]),
        };

        return manager.Save(updated);
    }
}
