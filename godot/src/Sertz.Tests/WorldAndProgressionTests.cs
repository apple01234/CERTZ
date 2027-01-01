using System.Text.Json;
using Sertz.Core.Ai;
using Sertz.Core.Narrative;
using Sertz.Core.Progression;
using Sertz.Core.Save;
using Sertz.Core.World;
using Xunit;

namespace Sertz.Tests;

public sealed class WorldAndProgressionTests
{
    private static string FindGodotRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "project.godot"))
                && Directory.Exists(Path.Combine(dir.FullName, "Data")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("godot 프로젝트 루트를 찾을 수 없습니다.");
    }

    private static WorldCatalog LoadWorldCatalog()
    {
        string path = Path.Combine(FindGodotRoot(), "Data", "WorldData.json");
        return WorldCatalog.LoadFromJson(File.ReadAllText(path));
    }

    private static PrologueDocument LoadPrologue()
    {
        string path = Path.Combine(FindGodotRoot(), "Data", "Prologue.json");
        return PrologueLoader.LoadFromJson(File.ReadAllText(path));
    }

    [Fact]
    public void Journal_EachRoomHasItsOwnEcho_ChoiceIsThePlayersNotHarus()
    {
        var stages = LoadWorldCatalog().Document.Stages;
        var entries = stages.Select(s => MemoryEchoes.Text(s, null)).ToArray();
        Assert.DoesNotContain("아직 꽃잎이 닫혀 있다.", entries);
        Assert.Equal(116, entries.Distinct().Count());
        var ether = stages.Single(s => s.Id == "lilacworld14x4");
        foreach (var choice in LoadPrologue().Steps.Single(s => s.Id == "opening").Choices)
            Assert.Contains(choice.Label, MemoryEchoes.Text(ether, choice.Id));
    }

    [Fact]
    public void SharedIntro_WaitsForRealInteraction_NeverForKillsOrPartialMatches()
    {
        var catalog = LoadWorldCatalog();
        foreach (string key in new[] { "dlcprisma5", "dlcstargate5", "snorika1", StoryProgressionEngine.FinalStageId })
            Assert.True(StoryProgressionEngine.IntroAtInteraction(catalog.FindStage(key)!));
        foreach (string key in new[] { "dlcprisma7", "dlcneocity6", "dlcprisma10", "lilacworld8x5" })
            Assert.False(StoryProgressionEngine.IntroAtInteraction(catalog.FindStage(key)!));

        var loop = catalog.FindStage("dlcprisma5")!;
        var line = loop.IntroLines[0];
        Assert.False(StoryProgressionEngine.IntroAtInteraction(loop with { IntroLines = [line] }));
        Assert.False(StoryProgressionEngine.IntroAtInteraction(loop with
        {
            IntroLines = [line with { Speaker = "하루" }, .. loop.IntroLines.Skip(1)]
        }));
    }

    [Fact]
    public void Campaign_All116RoomsHaveCompletableObjectivesAndConnectedGates()
    {
        var catalog = LoadWorldCatalog();
        var player = new CharacterProgression();
        var seen = new HashSet<string>();
        var inspections = new List<string>();
        void Walk(string id, string stop)
        {
            while (id != stop)
            {
                Assert.True(seen.Add(id), $"Loop at {id}");
                var stage = catalog.FindStage(id)!;
                player.EnterStage(id);
                string path = Path.Combine(FindGodotRoot(), "assets", "story", id + ".json");
                using var layout = JsonDocument.Parse(File.ReadAllText(path));
                if (!stage.IsVillage)
                {
                    foreach (var quest in stage.Quests.Where(q => q.Type == "talk"))
                        Assert.Contains(layout.RootElement.GetProperty("Npcs").EnumerateArray(),
                            n => n.GetProperty("Kind").GetString() == "talk" && n.GetProperty("QuestId").GetString() == quest.Id);
                }
                if (stage.IsBoss)
                {
                    var boss = catalog.FindBoss(stage.BossKey)!;
                    player.GrantRewards(catalog, boss.Exp, boss.Gold);
                    player.RecordBossDefeat(catalog, id, boss.Key);
                }
                if (player.PendingInspection(stage) != null)
                {
                    inspections.Add(id);
                    Assert.True(player.Inspect(catalog, stage));
                    Assert.False(player.Inspect(catalog, stage));
                }
                player.RecordDialogueCompleted(catalog, id);
                for (int wave = 0; wave < 10 && !player.AreCombatQuestsCleared(catalog, id); wave++)
                {
                    for (int left = player.FieldWave(stage).Count; left > 0; left--)
                    {
                        player.GrantRewards(catalog, player.FieldExp(catalog, stage, left), 0);
                        player.RecordEnemyKill(catalog, id, false);
                    }
                    if (player.CanDrawSword(catalog)) player.DrawSword(catalog);
                }
                Assert.True(player.AreCombatQuestsCleared(catalog, id), $"Unreachable goal in {id}");
                var portal = StoryProgressionEngine.GetForwardPortalPreview(catalog, id, player.YoungPrincessCleared, true);
                if (id == StoryProgressionEngine.FinalStageId)
                {
                    Assert.True(portal.IsLocked);
                    return;
                }
                Assert.False(portal.IsLocked, $"No exit from {id}");
                player.RecordDialogueCompleted(catalog, id);
                id = portal.DestinationId;
            }
        }
        Walk(StoryProgressionEngine.StartVillageId, "");
        Assert.True(player.YoungPrincessCleared);
        Assert.Equal(StoryProgressionEngine.FinalStageId, player.CurrentStageId);
        Assert.Contains(StoryProgressionEngine.BuildWarpGroups(catalog, player.VisitedStages, true).SelectMany(g => g.Stages),
            stage => stage.Id == StoryProgressionEngine.SnorikaStartId);
        Walk(StoryProgressionEngine.SnorikaStartId, "lilacworld4x2");
        Assert.Equal(116, seen.Count);
        Assert.Equal(14, player.DefeatedBossKeys.Count);
        Assert.Equal(["lilacworld6x4", "snorika1"], inspections);
    }

    [Fact]
    public void ChallengeCheckpoints_SurviveReloadAndWrapAfterFullClear()
    {
        var catalog = LoadWorldCatalog();
        var engine = new EndgameChallengeEngine { Accessory = 3 };
        engine.CycleWorldTier();
        var targets = new HashSet<string>();
        for (int i = 1; i <= 100; i++)
        {
            var floor = engine.BuildTowerFloor(catalog);
            Assert.Equal(i, floor.Floor);
            if (i % 5 == 0) Assert.NotNull(catalog.FindBoss(floor.BossKey!));
            engine.CompleteTowerFloor();
            if (i <= 14)
            {
                Assert.True(targets.Add(engine.GetCurrentBossRushTarget(catalog)!.Key));
                Assert.Equal(i == 14, engine.CompleteBossRushStage(catalog));
            }
            var json = SertzSaveStore.SerializeWithIntegrity(new SertzSavePayload { Challenges = engine.Snapshot() });
            var checkpoint = SertzSaveStore.DeserializeAndVerify(json).Payload!.Challenges;
            var restored = new EndgameChallengeEngine();
            restored.Restore(checkpoint, catalog.Document.Bosses.Count);
            Assert.Equal(engine.Snapshot(), restored.Snapshot());
            engine = restored;
        }
        Assert.Equal(new ChallengeProgress(1, 1, 100, 0, 14, 3), engine.Snapshot());
    }

    [Fact]
    public void PrisonSword_RequiresInteractionAfterLevelGate_AndRewardsOnlyOnce()
    {
        var catalog = LoadWorldCatalog();
        var player = new CharacterProgression();
        player.EnterStage(CharacterProgression.Prison);
        Assert.False(player.DrawSword(catalog));
        for (int i = 0; i < 5; i++)
            player.RecordEnemyKill(catalog, player.CurrentStageId, isBossSummon: false);
        player.GrantRewards(catalog, 1000, 0);
        player.RecordEnemyKill(catalog, player.CurrentStageId, isBossSummon: false);
        Assert.False(player.HasSword);
        Assert.False(player.AreCombatQuestsCleared(catalog, player.CurrentStageId));
        Assert.True(player.DrawSword(catalog));
        Assert.True(player.AreCombatQuestsCleared(catalog, player.CurrentStageId));
        var after = (player.Level, player.Exp, player.Gold);
        Assert.False(player.DrawSword(catalog));
        Assert.Equal(after, (player.Level, player.Exp, player.Gold));
    }

    [Fact]
    public void PrisonSword_CannotBeObtainedInAnotherStage()
    {
        var player = new CharacterProgression();
        var catalog = LoadWorldCatalog();
        player.GrantRewards(catalog, 5000, 0);
        Assert.False(player.DrawSword(catalog));
    }

    [Fact]
    public void PrologueMaps_FollowCanonicalChain_WithDistinctWalkableLayouts()
    {
        var catalog = LoadWorldCatalog();
        var layouts = new HashSet<string>();
        var previous = "village";
        foreach (var stage in LoadPrologue().Stages)
        {
            Assert.Equal(stage.Id, catalog.FindStage(previous)!.Next);
            Assert.Equal(previous, catalog.FindStage(stage.Id)!.Prev);
            previous = stage.Id;
            var path = Path.Combine(FindGodotRoot(), "assets", "story", stage.Id + ".json");
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var room = doc.RootElement;
            var open = room.GetProperty("Open");
            Assert.True(layouts.Add(open.GetRawText()));
            Assert.Equal(room.GetProperty("Cols").GetInt32() * room.GetProperty("Rows").GetInt32(), open.GetArrayLength());
            foreach (string key in new[] { "Entry", "Focus", "Exit" })
                Assert.True(open[room.GetProperty(key).GetInt32()].GetBoolean());
            foreach (string layer in new[] { "Ground", "Border" })
                Assert.Equal(open.GetArrayLength() * 16, room.GetProperty(layer).GetArrayLength());
        }
        Assert.Equal(8, layouts.Count);
    }

    [Fact]
    public void WorldData_MatchesCanonicalCountsChainAndAssets()
    {
        string godotRoot = FindGodotRoot();
        var catalog = LoadWorldCatalog();

        Assert.Equal(116, catalog.Document.Stages.Count);
        Assert.Equal(68, catalog.Document.Stages.Count(s => s.Region == "lilacworld"));
        Assert.Equal(41, catalog.Document.Stages.Count(s => s.Region == "grand_planet"));
        Assert.Equal(6, catalog.Document.Stages.Count(s => s.Region == "snorika"));
        Assert.Equal(35, catalog.Document.Classes.Count);
        Assert.Equal(14, catalog.Document.Bosses.Count);

        // CANON.md 핵심 경로 불변식
        Assert.Equal("lilacworld1x1", catalog.FindStage("village")?.Next);
        Assert.Equal("lilacworld3v", catalog.FindStage("lilacworld3x2")?.Next);
        Assert.Equal("lilacworld3x3", catalog.FindStage("lilacworld3v")?.Next);
        Assert.Equal("lilacworld4v", catalog.FindStage("lilacworld4x3")?.Next);
        Assert.Equal("lilacworld9v", catalog.FindStage("lilacworld8x5")?.Next);
        Assert.Equal("dlcstargatev", catalog.FindStage("lilacworld15x4")?.Next);

        // 지형 타일 & 보스 스프라이트 실파일 존재 확인
        foreach (var terrain in catalog.Document.Stages.Select(s => s.Terrain).Distinct())
        {
            string tilePath = Path.Combine(godotRoot, "assets", "tiles", $"terrain_{terrain}.png");
            Assert.True(File.Exists(tilePath), $"누락된 지형 타일: {tilePath}");
        }

        foreach (var boss in catalog.Document.Bosses)
        {
            string spritePath = Path.Combine(godotRoot, "assets", "bosses", $"{boss.SpriteKey}.png");
            Assert.True(File.Exists(spritePath), $"누락된 보스 스프라이트: {spritePath}");
        }
    }

    [Fact]
    public void WorldDataAndPrologue_ContainZeroForbiddenNamesOrMonetizationTerms()
    {
        var catalog = LoadWorldCatalog();
        var prologue = LoadPrologue();

        var allTexts = new List<string>();
        allTexts.AddRange(catalog.AllAuditTexts());
        foreach (var step in prologue.Steps)
        {
            allTexts.Add(step.Title);
            allTexts.Add(step.Desc);
            allTexts.Add(step.Prompt);
            allTexts.AddRange(step.Lines.SelectMany(l => new[] { l.Speaker, l.Text }));
            allTexts.AddRange(step.Choices.Select(c => c.Label));
        }

        var hits = NameAudit.FindForbiddenMatches(allTexts);
        Assert.Empty(hits);
    }

    [Fact]
    public void PrologueDocument_HasOpeningChoiceAndValidPortraits()
    {
        string godotRoot = FindGodotRoot();
        var prologue = LoadPrologue();

        var opening = prologue.Steps.FirstOrDefault(s => s.Id == "opening");
        Assert.NotNull(opening);
        Assert.Equal("haruWho", opening!.ChoiceKey);
        Assert.Equal(3, opening.Choices.Count);

        var lines = PrologueLoader.ToDialogueLines(opening.Lines);
        Assert.NotEmpty(lines);
        foreach (var line in lines)
        {
            string portraitPath = Path.Combine(godotRoot, "assets", "portraits", $"{line.PortraitId}.png");
            Assert.True(File.Exists(portraitPath), $"누락된 초상화: {portraitPath}");
        }
    }

    [Fact]
    public void StoryDialogue_ResolvesEverySpeakerWithoutUsingTheHeroAsFallback()
    {
        var root = Path.Combine(FindGodotRoot(), "assets", "portraits");
        var lines = LoadWorldCatalog().Document.Stages.SelectMany(stage => stage.IntroLines
            .Concat(stage.BossIntroLines)
            .Concat(stage.VillageNpcs.SelectMany(npc => npc.Lines))
            .Concat(stage.Quests.SelectMany(q => q.Lines)))
            .Concat(LoadPrologue().Steps.SelectMany(step => step.Lines));
        foreach (string speaker in lines.Select(l => l.Speaker).Distinct())
        {
            if (PortraitResolver.IsNarration(speaker)) continue;
            string key = PortraitResolver.ResolvePortraitKey(speaker, "");
            Assert.True(File.Exists(Path.Combine(root, key + ".png")), speaker);
        }
        Assert.Equal("recorder", PortraitResolver.ResolvePortraitKey("라일락 연합의 기록자"));
    }

    [Fact]
    public void CastCoversEveryEncounterAndNamedMapActor()
    {
        var root = Path.Combine(FindGodotRoot(), "assets");
        var catalog = LoadWorldCatalog();
        foreach (var boss in catalog.Document.Bosses)
            Assert.True(File.Exists(Path.Combine(root, "cast", $"boss-{boss.Key}.png")), boss.Key);
        foreach (var stage in catalog.Document.Stages)
        {
            using var map = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "story", stage.Id + ".json")));
            if (!map.RootElement.TryGetProperty("Npcs", out var actors)) continue;
            foreach (var actor in actors.EnumerateArray())
            {
                string name = actor.GetProperty("Name").GetString()!;
                string key = PortraitResolver.ResolvePortraitKey(name, Path.GetFileNameWithoutExtension(actor.GetProperty("Sprite").GetString()!));
                Assert.True(File.Exists(Path.Combine(root, "portraits", key + ".png")), name);
                Assert.True(File.Exists(Path.Combine(root, "cast", key + ".png")), name);
            }
        }
        Assert.Equal("snorikaking", PortraitResolver.ResolvePortraitKey("클로체스"));
        Assert.Equal("chess", PortraitResolver.ResolvePortraitKey("체스"));
        Assert.All(CanonLore.OpeningCutscene, line => Assert.Equal(PortraitResolver.ResolvePortraitKey(line.Speaker), line.PortraitId));
    }

    [Fact]
    public void StoryProgression_EnforcesGrandPlanetLockAndVillageOrdering()
    {
        var catalog = LoadWorldCatalog();

        Assert.True(StoryProgressionEngine.CanEnterStage(catalog, "village", false, []));
        Assert.True(StoryProgressionEngine.CanEnterStage(catalog, "lilacworld1x1", false, []));
        Assert.False(StoryProgressionEngine.CanEnterStage(catalog, "dlcstargatev", false, ["village", "lilacworld1x1"]));
        Assert.False(StoryProgressionEngine.CanEnterStage(catalog, "snorika1", false, ["village", "lilacworld1x1"]));

        Assert.True(StoryProgressionEngine.CanEnterStage(catalog, "dlcstargatev", true, []));
        Assert.True(StoryProgressionEngine.CanEnterStage(catalog, "snorika1", true, []));

        var visited = new[] { "village", "lilacworld1x1", "lilacworld3x2", "lilacworld3v", "lilacworld3x3" };
        var groups = StoryProgressionEngine.BuildWarpGroups(catalog, visited, youngPrincessCleared: false);
        var lilacGroup = groups.First(g => g.Title == "라일락 월드");
        Assert.True(lilacGroup.Stages[0].IsVillage, "라일락 월드 이동 부적 목록은 마을을 최상단에 배치해야 합니다.");
        Assert.Equal("lilacworld3v", StoryProgressionEngine.ResolveNearestVillage(catalog, "lilacworld3x3"));
    }

    [Fact]
    public void CharacterProgression_Supports35ClassChainEquipmentAndIgnoresBossSummons()
    {
        var catalog = LoadWorldCatalog();
        var prog = new CharacterProgression();

        // 1차 기본 계열 자유 전환
        Assert.True(prog.TrySwitchBaseFamily(catalog, "mage"));
        Assert.Equal("mage", prog.ClassKey);
        Assert.True(prog.TrySwitchBaseFamily(catalog, "warrior"));

        // 요구 레벨 미달 시 2차 전직 차단
        var tier2Options = prog.GetPromotionOptions(catalog);
        Assert.NotEmpty(tier2Options);
        Assert.False(prog.TryPromote(catalog, tier2Options[0].Key));

        // 레벨 상승 후 2차 전직 성공 + 2차 이후 1차 기본 계열 전환 차단
        prog.GrantRewards(catalog, expGain: 500_000, goldGain: 50_000);
        Assert.True(prog.Level >= tier2Options[0].ReqLevel);
        Assert.True(prog.TryPromote(catalog, tier2Options[0].Key));
        Assert.False(prog.TrySwitchBaseFamily(catalog, "ranger"));

        // 확정형 장비 구매·장착
        var starterWeapon = catalog.Document.Equipment.First(e => e.Kind == "weapon" && e.ReqLevel <= prog.Level);
        Assert.True(prog.TryBuyAndEquip(catalog, starterWeapon.Key, out _));
        Assert.Equal(starterWeapon.Key, prog.EquippedWeaponKey);

        // 보스 소환수는 사냥 의뢰에 집계되지 않음
        var huntStage = catalog.Document.Stages.First(s => s.Quests.Any(q => q.Type == "hunt"));
        prog.EnterStage(huntStage.Id);
        int before = prog.GetStageQuestStatuses(catalog, huntStage.Id).First(q => q.Definition.Type == "hunt").CurrentCount;
        prog.RecordEnemyKill(catalog, huntStage.Id, isBossSummon: true);
        int afterSummon = prog.GetStageQuestStatuses(catalog, huntStage.Id).First(q => q.Definition.Type == "hunt").CurrentCount;
        Assert.Equal(before, afterSummon);

        prog.RecordEnemyKill(catalog, huntStage.Id, isBossSummon: false);
        int afterReal = prog.GetStageQuestStatuses(catalog, huntStage.Id).First(q => q.Definition.Type == "hunt").CurrentCount;
        Assert.Equal(before + 1, afterReal);
    }

    [Fact]
    public void StoryBossAi_EnforcesDioCanonTimingsAndMultiPhaseTransitions()
    {
        var catalog = LoadWorldCatalog();
        var dio = catalog.FindBoss("dio");
        Assert.NotNull(dio);

        var dioAi = new StoryBossAi(dio!);
        Assert.Equal(2, dioAi.MaxSummonCap);

        // 첫 패턴 시작 -> 1페이즈 돌진 경고 1.2초 확인
        var startTick = dioAi.Tick(0.016, hpRatio: 1.0, dxToPlayer: 180, dyToPlayer: 0, isStunned: false);
        Assert.Equal(1, startTick.Phase);
        if (dioAi.ActivePattern == StoryBossPattern.Charge)
        {
            Assert.InRange(dioAi.PatternDuration, 1.19, 1.21);
        }

        // HP 55% 이하 -> 2페이즈 진입
        var p2Tick = dioAi.Tick(0.016, hpRatio: 0.54, dxToPlayer: 180, dyToPlayer: 0, isStunned: false);
        Assert.True(p2Tick.EnteredNewPhase);
        Assert.Equal(2, p2Tick.Phase);

        // 다른 정본 보스(스칼렛)는 60%/30%에서 2·3페이즈 전환
        var scarlet = catalog.FindBoss("scarlet_seal");
        Assert.NotNull(scarlet);
        var scarletAi = new StoryBossAi(scarlet!);
        var sP2 = scarletAi.Tick(0.016, hpRatio: 0.58, dxToPlayer: 150, dyToPlayer: 0, isStunned: false);
        Assert.Equal(2, sP2.Phase);
        var sP3 = scarletAi.Tick(0.016, hpRatio: 0.28, dxToPlayer: 150, dyToPlayer: 0, isStunned: false);
        Assert.Equal(3, sP3.Phase);
    }

    [Fact]
    public void SaveSchema_RoundTripsExtendedCampaignFieldsAndMigratesLegacyWebSave()
    {
        var payload = new SertzSavePayload
        {
            CurrentStageId = "lilacworld4v",
            ClassKey = "berserker",
            Level = 28,
            Exp = 410,
            Gold = 3250,
            HpPotions = 7,
            MpPotions = 4,
            EquippedWeaponKey = "weapon_1",
            OwnedEquipmentKeys = ["weapon_1"],
            VisitedStages = ["village", "lilacworld1x1", "lilacworld4v"],
            CompletedQuestKeys = ["lilacworld1x1:11-lv"],
            DefeatedBossKeys = ["dio"],
            YoungPrincessCleared = true,
            PrologueCompleted = true,
            StoryChoices = new Dictionary<string, string> { ["haruWho"] = "save" },
        };

        string json = SertzSaveStore.SerializeWithIntegrity(payload);
        var loaded = SertzSaveStore.DeserializeAndVerify(json);
        Assert.True(loaded.Succeeded);
        Assert.NotNull(loaded.Payload);
        Assert.Equal("lilacworld4v", loaded.Payload!.CurrentStageId);
        Assert.Equal("berserker", loaded.Payload.ClassKey);
        Assert.Equal(28, loaded.Payload.Level);
        Assert.True(loaded.Payload.YoungPrincessCleared);
        Assert.Equal("save", loaded.Payload.StoryChoices["haruWho"]);

        // 기존 웹 세이브 이관: 레거시 위치(forest1)는 안전한 village로 대체, 자동사냥·가챠 필드는 무시
        string legacyWebJson = """
        {
            "lv": 42,
            "exp": 900,
            "gold": 8500,
            "cls": "warlord",
            "stage": "forest1",
            "youngPrincessCleared": true,
            "autoHunt": true,
            "gachaPity": 99,
            "storyChoices": { "haruWho": "save" }
        }
        """;
        using var doc = JsonDocument.Parse(legacyWebJson);
        var migrated = SertzSaveStore.ImportFromLegacyWebSave(doc.RootElement);
        Assert.True(migrated.Succeeded);
        Assert.True(migrated.WasMigratedFromLegacy);
        Assert.Equal("village", migrated.Payload!.CurrentStageId);
        Assert.Equal("warlord", migrated.Payload.ClassKey);
        Assert.Equal(42, migrated.Payload.Level);
        Assert.True(migrated.Payload.YoungPrincessCleared);
    }

    [Theory]
    [InlineData("harold", StoryBossPattern.TidalRush, 156)]
    [InlineData("rasion", StoryBossPattern.Charge, 48)]
    [InlineData("feron", StoryBossPattern.ShadowLunge, 42)]
    [InlineData("scarlet_blood", StoryBossPattern.Crosscut, 40)]
    [InlineData("scarlet_dark", StoryBossPattern.Corruption, 185)]
    [InlineData("scarlet_seal", StoryBossPattern.GuardRing, 210)]
    [InlineData("desknis", StoryBossPattern.Nova, 165)]
    [InlineData("littlestar", StoryBossPattern.RoseCore, 60)]
    [InlineData("reversecore", StoryBossPattern.TargetCross, 32)]
    [InlineData("fabian", StoryBossPattern.SparringJab, 32)]
    [InlineData("snorikaking", StoryBossPattern.ProjectileBarrage, 115)]
    [InlineData("jade", StoryBossPattern.Refraction, 32)]
    [InlineData("dio", StoryBossPattern.Charge, 48)]
    public void BossAttacks_PreserveTelegraphedShapeThroughImpact(string key, StoryBossPattern type, int radius)
    {
        var ai = new StoryBossAi(LoadWorldCatalog().FindBoss(key)!);
        ai.Tick(.016, 1, 90, 0, false);
        var preview = ai.Tick(.05, 1, 90, 0, false);
        Assert.Equal(type, preview.Pattern);
        Assert.Equal(radius, preview.TelegraphRadius);
        for (int i = 0; i < 120; i++)
        {
            var attack = ai.Tick(.016, 1, 90, 0, false);
            if (!attack.TriggerAttackHitbox) continue;
            Assert.Equal(preview.Pattern, attack.Pattern);
            Assert.Equal(preview.TelegraphRadius, attack.TelegraphRadius);
            return;
        }
        Assert.Fail("Missing attack");
    }

    [Theory]
    [InlineData("dio", StoryBossAi.ChargeLength)]
    [InlineData("reversecore", 320)]
    [InlineData("scarlet_blood", 320)]
    [InlineData("desknis", 165)]
    [InlineData("littlestar", 210)]
    [InlineData("harold", StoryBossAi.ChargeLength)]
    [InlineData("scarlet_seal", 210)]
    [InlineData("jade", StoryBossAi.BeamLength)]
    public void BossClosesDistanceAndStrikesOnceOnTheAdvertisedBeat(string key, double reach)
    {
        var ai = new StoryBossAi(LoadWorldCatalog().FindBoss(key)!);
        for (int i = 0; i < 20; i++)
            Assert.Equal(StoryBossState.Chase, ai.Tick(.016, 1, reach + 1, 0, false).State);
        var warning = ai.Tick(.016, 1, reach, 0, false);
        Assert.Equal(StoryBossState.Telegraph, warning.State);
        Assert.Equal(0, warning.MoveDirX);
        var almost = ai.Tick(ai.PatternDuration - .01, 1, 0, reach, false);
        Assert.InRange(almost.TelegraphRatio, .97, 1);
        Assert.False(almost.TriggerAttackHitbox);
        var strike = ai.Tick(.011, 1, 0, reach, false);
        Assert.Equal(warning.Pattern, strike.Pattern);
        Assert.Equal(1, ai.LockedDirX);
        Assert.True(strike.TriggerAttackHitbox);
        Assert.Equal(0, strike.MoveDirX);
        for (int frame = 0; frame < 25; frame++)
            Assert.False(ai.Tick(.016, 1, reach, 0, false).TriggerAttackHitbox);
        Assert.Equal(StoryBossState.Recover, ai.State);
    }

    [Theory]
    [InlineData("jade", StoryBossPattern.Refraction, StoryBossPattern.Refraction)]
    [InlineData("snorikaking", StoryBossPattern.FrostRing, StoryBossPattern.Nova)]
    [InlineData("feron", StoryBossPattern.ShadowLunge, StoryBossPattern.TwinBlades)]
    [InlineData("scarlet_dark", StoryBossPattern.Corruption, StoryBossPattern.OuterRing)]
    [InlineData("littlestar", StoryBossPattern.RoseCore, StoryBossPattern.RoseCore)]
    [InlineData("desknis", StoryBossPattern.Nova, StoryBossPattern.TargetCross)]
    [InlineData("reversecore", StoryBossPattern.TargetCross, StoryBossPattern.BloodSeal)]
    [InlineData("fabian", StoryBossPattern.SparringJab, StoryBossPattern.Nova)]
    [InlineData("rasion", StoryBossPattern.Charge, StoryBossPattern.Nova)]
    public void PhaseTwoFollowup_WarnsSeparatelyAndCanBeBrokenByPerfectDodge(
        string key, StoryBossPattern first, StoryBossPattern second)
    {
        var boss = LoadWorldCatalog().FindBoss(key)!;
        foreach (bool dodge in new[] { false, true })
        {
            var ai = new StoryBossAi(boss);
            StoryBossDecision Tick(double dt) => ai.Tick(dt, .50, 120, 0, false);
            Assert.True(Tick(.01).EnteredNewPhase);
            Tick(.76);
            Assert.Equal(first, Tick(.56).Pattern);
            Assert.True(ai.HasSecondBeat);
            Assert.True(Tick(ai.PatternDuration).TriggerAttackHitbox);
            if (dodge) ai.OnPlayerPerfectDodged();
            var warning = ai.Tick(.37, .5, -60, 170, false);
            if (dodge)
            {
                Assert.Equal(StoryBossState.Recover, warning.State);
                Assert.True(ai.StateTimer > 1.4);
                Assert.False(Tick(.93).TriggerAttackHitbox);
                continue;
            }
            Assert.Equal(StoryBossState.Telegraph, warning.State);
            Assert.Equal(second, warning.Pattern);
            Assert.False(warning.TriggerAttackHitbox || ai.HasSecondBeat);
            if (key == "jade")
            {
                Assert.Equal(Math.Sqrt(.5), ai.LockedDirX, 6);
                Assert.Equal(Math.Sqrt(.5), ai.LockedDirY, 6);
            }
            else if (key == "littlestar")
            {
                Assert.Equal(Math.Sqrt(.75), ai.LockedDirX, 6);
                Assert.Equal(.5, ai.LockedDirY, 6);
            }
            else Assert.Equal((1.0, 0.0), (ai.LockedDirX, ai.LockedDirY));
            Assert.InRange(ai.PatternDuration, .75, 1.05);
            Assert.False(Tick(ai.PatternDuration - .025).TriggerAttackHitbox);
            Assert.True(Tick(.03).TriggerAttackHitbox);
            Assert.Equal(StoryBossState.Recover, Tick(.26).State);
        }
    }

    [Fact]
    public void GuardAttacksOnlyAddASecondBeatForDirectHitsDuringTheTell()
    {
        var def = LoadWorldCatalog().FindBoss("scarlet_seal")!;
        foreach (string input in new[] { "wait", "strike", "break", "stun", "phase" })
        {
            var ai = new StoryBossAi(def);
            StoryBossDecision Tick(double dt) => ai.Tick(dt, 1, 110, 0, false);
            ai.OnStruck();
            Assert.Equal(StoryBossPattern.GuardRing, Tick(.01).Pattern);
            Assert.False(ai.HasSecondBeat);
            if (input != "wait") ai.OnStruck();
            if (input is "stun" or "phase")
            {
                Assert.False(ai.Tick(.2, input == "phase" ? .45 : 1, 110, 0, input == "stun").TriggerAttackHitbox);
                Assert.False(ai.HasSecondBeat);
                continue;
            }
            Assert.True(Tick(ai.PatternDuration).TriggerAttackHitbox);
            ai.OnStruck();
            if (input == "break") ai.OnPlayerPerfectDodged();
            var next = Tick(.26);
            if (input == "strike")
            {
                Assert.Equal(StoryBossPattern.Nova, next.Pattern);
                Assert.Equal(StoryBossState.Telegraph, next.State);
                Assert.False(Tick(.95).TriggerAttackHitbox);
                Assert.True(Tick(.11).TriggerAttackHitbox);
            }
            else
            {
                Assert.Equal(StoryBossState.Recover, next.State);
                Assert.False(ai.HasSecondBeat);
                Assert.Equal(input == "break" ? 2.25 : 1.55, ai.PatternDuration, 6);
            }
        }
    }

    [Fact]
    public void OneSideStepCannotSolveEveryOpening()
    {
        bool Tide(int x, int y) => AttackZone.Contains(TelegraphShape.TidalWedge, x, y, 156, 270);
        Assert.True(Tide(154, 65) && Tide(270, -156));
        Assert.False(Tide(64, 65) || Tide(154, 139) || Tide(271, 0) || Tide(-5, 0));
        bool Sides(int x, int y) => AttackZone.Contains(TelegraphShape.TwinLanes, x, y, 36, 270);
        Assert.True(Sides(154, 65) && Sides(154, -65));
        Assert.False(Sides(154, 0) || Sides(154, 117) || Sides(271, -80));
        Assert.True(AttackZone.Contains(TelegraphShape.Crosscut, 0, 65, 40, 230));
        Assert.False(AttackZone.Contains(TelegraphShape.Crosscut, 65, 0, 40, 230));
        Assert.False(AttackZone.Contains(TelegraphShape.Crosscut, 0, 231, 40, 230));
        for (int i = 0; i < 12; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.PI / 6);
            Assert.Equal(i % 2 == 0, AttackZone.Contains(TelegraphShape.Petals, 150 * cos, 150 * sin, 60, 150));
        }
        Assert.False(AttackZone.Contains(TelegraphShape.Petals, 89, 0, 60, 150));
        Assert.False(AttackZone.Contains(TelegraphShape.Petals, 211, 0, 60, 150));
    }

    [Fact]
    public void BeamHasFourFiniteArmsAndSafeDiagonals_SealUsesItsOwnCenter()
    {
        var shape = StoryBossAi.Shape(StoryBossPattern.Refraction);
        bool Beam(double x, double y) => AttackZone.Contains(shape, x, y, 32, StoryBossAi.BeamLength);
        Assert.True(Beam(-340, 32) && Beam(-32, -340) && Beam(0, 300) && Beam(300, 0));
        Assert.False(Beam(341, 0) || Beam(0, -341) || Beam(33, -33));
        var ai = new StoryBossAi(LoadWorldCatalog().FindBoss("scarlet_blood")!);
        ai.Tick(.01, 1, 140, 0, false);
        ai.Tick(1, 1, 140, 0, false);
        ai.Tick(.37, 1, 140, 0, false);
        ai.Tick(2, 1, 140, 0, false);
        var seal = ai.Tick(.7, 1, 180, 0, false);
        Assert.Equal(StoryBossPattern.BloodSeal, seal.Pattern);
        var mark = StoryBossAi.Shape(seal.Pattern);
        Assert.True(AttackZone.Contains(mark, 0, 96, seal.TelegraphRadius));
        Assert.False(AttackZone.Contains(mark, 0, 97, seal.TelegraphRadius));
    }

    [Fact]
    public void KillQuests_SpawnExactlyTheRemainingTargets_IncludingAfterReentry()
    {
        var catalog = LoadWorldCatalog();
        int rooms = 0;
        foreach (var stage in catalog.Document.Stages.Where(s => !s.IsBoss && s.EnemyRoles.Count > 0))
        {
            var objective = stage.Quests.FirstOrDefault(q => (q.Type is "hunt" or "collect") && q.Id != "14-hw-sword");
            if (objective == null) continue;
            var p = new CharacterProgression();
            p.EnterStage(stage.Id);
            int kills = 0;
            while (kills < objective.ActionNeed)
            {
                var wave = p.FieldWave(stage);
                Assert.InRange(wave.Count, 1, Math.Min(stage.EnemyRoles.Count, objective.ActionNeed - kills));
                foreach (var role in wave)
                {
                    Assert.Contains(role, stage.EnemyRoles);
                    p.RecordEnemyKill(catalog, stage.Id, false);
                    kills++;
                }
            }
            p.EnterStage(stage.Id);
            Assert.Empty(p.FieldWave(stage));
            rooms++;
        }
        Assert.Equal(38, rooms);
    }

    [Fact]
    public void Gate_BridgesOnlyLocalXpDeficitInOneWave_ThenRestoresNormalRate()
    {
        var catalog = LoadWorldCatalog();
        foreach (var stage in catalog.Document.Stages.Where(s => s.Quests.Any(q => q.Type == "level")))
        {
            var p = new CharacterProgression();
            p.EnterStage(stage.Id);
            int target = stage.Quests.Single(q => q.Type == "level").ActionNeed;
            if (target <= p.Level) continue;
            var wave = p.FieldWave(stage);
            for (int left = wave.Count; left > 0; left--)
                p.GrantRewards(catalog, p.FieldExp(catalog, stage, left), 0);
            Assert.True(p.Level >= target);
            Assert.Equal(22L + stage.EntranceLevel * 8, p.FieldExp(catalog, stage, 1));
        }
    }
}
