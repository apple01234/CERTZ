using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Narrative;
using Sertz.Core.Relics;
using Sertz.Core.Progression;
using Sertz.Core.World;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;
using Sertz.Godot.Ui;

namespace Sertz.Godot.World;

/// <summary>
/// SERTZ Godot 통합 월드 컨트롤러.
/// - StoryCampaign 모드: main 웹 게임에서 이식한 정본 116구역(시작 마을·라일락 월드 1~15장·그랜드 플레닛·스노리카 외전),
///   Prologue.json 오프닝 선택지(haruWho), 5계열 35직업 전직, 확정 장비/물약, 14종 정본 보스, 이동 부적, 선택 수련을 구동한다.
/// - TrainingArena 모드: 기존 4웨이브 + 디오 버티컬 슬라이스 수련 아레나를 보존한다.
/// </summary>
public partial class WorldController : Node2D
{
    private PackedScene _enemyScene = null!;
    private PackedScene _bossDioScene = null!;

    private TextureRect _arenaFloor = null!;
    private HaruPlayer2D _player = null!;
    private CameraShake2D _camera = null!;
    private CombatHudController _hud = null!;
    private RelicDraftController _relicDraft = null!;
    private DialogueOverlayController _dialogue = null!;
    private WorldMenuOverlay _worldMenu = null!;
    private ColorRect _flashOverlay = null!;
    private Node2D _entityContainer = null!;

    private int _aliveEnemies;
    private int _draftIndex;
    private float _flashAlpha;
    private bool _runEnded;
    private bool _inTrainingExpedition;
    private TrainingRegionDefinition? _activeTraining;
    private StageDefinition? _currentStage;
    private StoryBoss2D? _activeStoryBoss;

    public override void _Ready()
    {
        _enemyScene = ResourceLoader.Load<PackedScene>("res://scenes/Enemy.tscn");
        _bossDioScene = ResourceLoader.Load<PackedScene>("res://scenes/BossDio.tscn");

        _arenaFloor = GetNode<TextureRect>("ArenaFloor");
        _player = GetNode<HaruPlayer2D>("Entities/Player");
        _camera = GetNode<CameraShake2D>("Entities/Player/CameraShake2D");
        _hud = GetNode<CombatHudController>("HudLayer/CombatHud");
        _relicDraft = GetNode<RelicDraftController>("OverlayLayer/RelicDraftOverlay");
        _dialogue = GetNode<DialogueOverlayController>("OverlayLayer/DialogueOverlay");
        _flashOverlay = GetNode<ColorRect>("OverlayLayer/FlashOverlay");
        _entityContainer = GetNode<Node2D>("Entities");

        _dialogue.VisibilityChanged += () =>
        {
            _hud.Visible = !_dialogue.Visible;
            if (_room != null && _dialogue.Visible) _room.Marker.Hide();
        };
        _worldMenu = new WorldMenuOverlay();
        GetNode<CanvasLayer>("OverlayLayer").AddChild(_worldMenu);

        _player.StatsChanged += _hud.UpdatePlayerStats;
        _player.PerfectDodged += () => _hud.ShowSynergyBanner("저스트 회피!", "검기 +25 · 공명 +20 · 반격 강화");
        _player.ImpactRequested += OnImpactRequested;
        _player.PlayerDefeated += OnPlayerDefeated;

        _relicDraft.RelicChosen += OnRelicChosen;

        _hud.WarpButtonPressed += () => _worldMenu.Open(WorldMenuOverlay.MenuTab.Warp);
        _hud.JobMenuButtonPressed += () => _worldMenu.Open(WorldMenuOverlay.MenuTab.ClassJob);
        _hud.GearMenuButtonPressed += () => _worldMenu.Open(WorldMenuOverlay.MenuTab.GearAndVillage);
        _hud.PotionButtonPressed += OnUsePotion;
        _hud.VillageReturnButtonPressed += OnReturnToNearestVillage;
        _hud.ForwardPortalButtonPressed += OnForwardPortalPressed;

        _worldMenu.StageWarpRequested += stageId => LoadCampaignStage(stageId);
        _worldMenu.TrainingRequested += LoadTrainingRegion;
        _worldMenu.VillageNpcTalkRequested += npc =>
        {
            var lines = PrologueLoader.ToDialogueLines(npc.Lines);
            _dialogue.PlaySequence(lines, () => { });
        };
        _worldMenu.VillageRestRequested += () =>
        {
            _player.FullRestore();
            _hud.ShowSynergyBanner("여관 휴식", "체력과 검기를 완전히 회복했어요.");
        };
        _worldMenu.ProgressionChanged += RefreshCampaignHud;

        var gs = GameState.Instance;
        if (gs is not null && gs.RunMode == GameRunMode.StoryCampaign && gs.Catalog is not null)
        {
            LoadCampaignStage(gs.Progression.CurrentStageId, allowPrologueOpening: !gs.Progression.PrologueCompleted);
        }
        else
        {
            StartTrainingArenaMode();
        }
    }

    public override void _Process(double delta)
    {
        if (_flashAlpha > 0.001f)
        {
            _flashAlpha = Mathf.Max(0f, _flashAlpha - (float)delta * 3.5f);
            _flashOverlay.Color = new Color(1f, 0.96f, 0.9f, _flashAlpha);
        }

        _hud.UpdateSkillCooldowns(_player.Swordsmanship);
        if (_room != null && !_transitioning) Guide((float)delta);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_transitioning || GetTree().Paused || GameState.Instance?.RunMode != GameRunMode.StoryCampaign) return;
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        switch (key.Keycode)
        {
            case Key.M:
                _worldMenu.Open(WorldMenuOverlay.MenuTab.Warp);
                GetViewport().SetInputAsHandled();
                break;
            case Key.K:
                _worldMenu.Open(WorldMenuOverlay.MenuTab.ClassJob);
                GetViewport().SetInputAsHandled();
                break;
            case Key.B:
                _worldMenu.Open(WorldMenuOverlay.MenuTab.GearAndVillage);
                GetViewport().SetInputAsHandled();
                break;
            case Key.C:
                OnUsePotion();
                GetViewport().SetInputAsHandled();
                break;
            case Key.H:
                OnReturnToNearestVillage();
                GetViewport().SetInputAsHandled();
                break;
            case Key.G:
                OnForwardPortalPressed();
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    // ------------------------------------------------------------------
    // 정본 스토리 캠페인 모드 (116구역)
    // ------------------------------------------------------------------
    private void LoadCampaignStage(string stageId, bool allowPrologueOpening = false, bool returning = false)
    {
        var gs = GameState.Instance;
        var catalog = gs?.Catalog;
        if (gs is null || catalog is null) return;

        var stage = catalog.FindStage(stageId) ?? catalog.FindStage(StoryProgressionEngine.LilacStartId);
        if (stage is null) return;

        _inTrainingExpedition = false;
        _activeTraining = null;
        _currentStage = stage;
        _runEnded = false;

        ClearActiveMonsters();
        _hud.HideBossBar();
        _player.GlobalPosition = Vector2.Zero;

        gs.Progression.EnterStage(stage.Id);
        PrepareRoom(gs, stage, returning);

        string header = StoryProgressionEngine.FormatStageBadge(stage);
        gs.AdvanceWave(Math.Max(1, stage.ChapterNumber), header);
        AudioManager.Instance?.PlayBgm(
            stage.IsBoss ? "res://assets/audio/bgm_kingdom_boss.ogg" : "res://assets/audio/bgm_forest_1.ogg"
        );

        // 프롤로그 최초 진입: Prologue.json 정본 오프닝 + haruWho 3선택지
        if (allowPrologueOpening && stage.Id == StoryProgressionEngine.LilacStartId && gs.Prologue is not null)
        {
            var opening = gs.Prologue.Steps.FirstOrDefault(s => s.Id == "opening");
            if (opening is not null && opening.Lines.Count > 0)
            {
                var lines = PrologueLoader.ToDialogueLines(opening.Lines);
                _dialogue.PlaySequenceWithChoice(
                    lines,
                    opening.Choices,
                    opening.Prompt,
                    opening.ChoiceAfter,
                    choiceId => gs.Progression.RecordChoice(opening.ChoiceKey, choiceId),
                    () =>
                    {
                        gs.Progression.MarkPrologueCompleted();
                        gs.Progression.MarkCutsceneSeen($"stage:{stage.Id}");
                        gs.SaveCampaignProgress();
                        BeginStageGameplay(stage);
                    }
                );
                return;
            }
        }

        // 미열람 구역 정본 컷씬 재생
        string cutsceneKey = $"stage:{stage.Id}";
        if (stage.IntroLines.Count > 0 && gs.Progression.MarkCutsceneSeen(cutsceneKey))
        {
            var lines = PrologueLoader.ToDialogueLines(stage.IntroLines);
            _dialogue.PlaySequence(lines, () => BeginStageGameplay(stage));
            return;
        }

        BeginStageGameplay(stage);
    }

    private void BeginStageGameplay(StageDefinition stage)
    {
        var gs = GameState.Instance;
        if (gs is null || gs.Catalog is null) return;

        if (_room != null)
        {
            gs.Progression.EvaluatePassiveQuests(gs.Catalog, stage.Id);
            gs.NotifyProgressionChanged();
            gs.SaveCampaignProgress();
            if (stage.Id is StoryProgressionEngine.LilacStartId or CharacterProgression.TrainingGround
                || stage.EnemyRoles.Count == 0 && !stage.IsBoss
                || stage.IsBoss && gs.Progression.AreCombatQuestsCleared(gs.Catalog, stage.Id))
            {
                if (LessonId(gs.Progression) == "mission") SpawnRat();
                RefreshCampaignHud();
                return;
            }
        }

        if (stage.IsVillage)
        {
            _player.FullRestore();
            gs.Progression.RecordDialogueCompleted(gs.Catalog, stage.Id);
            gs.SaveCampaignProgress();
            RefreshCampaignHud();
            _hud.ShowSynergyBanner(stage.Name, string.IsNullOrEmpty(stage.Subtitle) ? "안전 거점 · 휴식·전직·정비 가능" : stage.Subtitle);
            return;
        }

        if (stage.IsBoss && !string.IsNullOrEmpty(stage.BossKey))
        {
            SpawnCanonicalBossForStage(stage);
            RefreshCampaignHud();
            return;
        }

        if (stage.EnemyRoles.Count == 0)
        {
            // 대화/이동 전용 구역 (예: 6장, 15장)
            gs.Progression.RecordDialogueCompleted(gs.Catalog, stage.Id);
            gs.SaveCampaignProgress();
            RefreshCampaignHud();
            _hud.ShowSynergyBanner(stage.Name, "평온한 구간 · [G] 버튼으로 다음 구역으로 이동하세요");
            return;
        }

        SpawnFieldWave(stage.EnemyRoles, Math.Max(stage.EntranceLevel, gs.Progression.Level));
        RefreshCampaignHud();
    }

    private void SpawnFieldWave(IReadOnlyList<string> roles, int level)
    {
        _aliveEnemies = 0;
        Vector2[] offsets =
        [
            new(340, -130),
            new(380, 110),
            new(-340, 120),
            new(-360, -120),
            new(0, -250),
        ];

        for (int i = 0; i < roles.Count; i++)
        {
            var archetype = ParseArchetype(roles[i]);
            var offset = offsets[i % offsets.Length];
            if (_room != null)
            {
                var position = _room.SafePoint(_room.Focus + offset * .55f);
                if (position.DistanceTo(_player.Position) < 140)
                    position = _room.SafePoint(_room.Exit + offset * .4f);
                offset = position - _player.Position;
            }
            SpawnEnemy(archetype, offset, level, isBossSummon: false);
        }
    }

    private void SpawnCanonicalBossForStage(StageDefinition stage)
    {
        var gs = GameState.Instance;
        var bossDef = gs?.Catalog?.FindBoss(stage.BossKey);

        Action spawnAction = () =>
        {
            if (stage.BossKey == "dio")
            {
                var dio = _bossDioScene.Instantiate<BossDio2D>();
                dio.GlobalPosition = _room?.Focus ?? _player.GlobalPosition + new Vector2(360, 0);
                dio.BossStatsChanged += _hud.UpdateBossStats;
                dio.Phase2Entered += () =>
                {
                    _camera.AddTrauma(0.65);
                    _dialogue.PlaySequence(CanonLore.BossPhase2Cutscene, () => { });
                };
                dio.BossDefeated += () => OnCanonicalBossDefeated("dio", repelOnly: true);
                _entityContainer.AddChild(dio);
                return;
            }

            if (bossDef is null) return;
            var storyBoss = new StoryBoss2D();
            storyBoss.Configure(bossDef, gs?.Progression.Level ?? 1);
            storyBoss.GlobalPosition = _player.GlobalPosition + new Vector2(360, 0);
            storyBoss.BossStatsChanged += _hud.UpdateBossStats;
            storyBoss.BossPhaseChanged += phase =>
            {
                _camera.AddTrauma(0.55);
                _hud.ShowSynergyBanner($"{bossDef.Name}", $"Phase {phase} 패턴 전환!");
            };
            storyBoss.BossSummonRequested += pos =>
            {
                SpawnEnemy(EnemyArchetype.Thought, pos - _player.GlobalPosition, gs?.Progression.Level ?? 1, isBossSummon: true);
            };
            storyBoss.BossDefeated += OnCanonicalBossDefeated;
            _activeStoryBoss = storyBoss;
            _entityContainer.AddChild(storyBoss);
        };

        var introLines = stage.BossIntroLines.Count > 0
            ? PrologueLoader.ToDialogueLines(stage.BossIntroLines)
            : (bossDef is not null && bossDef.IntroLines.Count > 0
                ? PrologueLoader.ToDialogueLines(bossDef.IntroLines)
                : []);

        if (introLines.Count > 0)
        {
            _dialogue.PlaySequence(introLines, spawnAction);
        }
        else
        {
            spawnAction();
        }
    }

    private void OnCanonicalBossDefeated(string bossKey, bool repelOnly)
    {
        _activeStoryBoss = null;
        _hud.HideBossBar();

        var gs = GameState.Instance;
        if (gs is null || gs.Catalog is null) return;

        if (_inTrainingExpedition)
        {
            // CANON.md: 수련 원정 승패로 본편 진행·대사·마을 상태를 변경하지 않는다.
            _hud.ShowSynergyBanner("수련 완료!", "본편 진행에는 영향을 주지 않고 전투 연습을 마쳤어요.");
            LoadCampaignStage(gs.Progression.CurrentStageId);
            return;
        }

        if (_currentStage is null) return;
        var bossDef = gs.Catalog.FindBoss(bossKey);
        int exp = bossDef?.Exp ?? 240;
        int gold = bossDef?.Gold ?? 180;
        int levelUps = gs.Progression.GrantRewards(gs.Catalog, exp, gold);
        gs.Progression.RecordBossDefeat(gs.Catalog, _currentStage.Id, bossKey);
        gs.SaveCampaignProgress();
        gs.NotifyProgressionChanged();

        string verb = repelOnly ? "격퇴 · 구역 완료" : "토벌 완료";
        string lvNote = levelUps > 0 ? $" · 레벨 +{levelUps}!" : "";
        _hud.ShowSynergyBanner($"{bossDef?.Name ?? bossKey} {verb}", $"EXP +{exp} · {gold}G{lvNote}");

        if (_currentStage.Id == StoryProgressionEngine.LilacFinalId && gs.Progression.YoungPrincessCleared)
        {
            _hud.ShowSynergyBanner("라일락 월드 완결!", "스타게이트(그랜드 플레닛)와 스노리카 외전이 열렸어요.");
        }

        RefreshCampaignHud();
        OpenRelicDraft();
    }

    private void LoadTrainingRegion(TrainingRegionDefinition region)
    {
        _inTrainingExpedition = true;
        _activeTraining = region;
        ClearActiveMonsters();
        _hud.HideBossBar();
        _player.GlobalPosition = Vector2.Zero;
        _player.FullRestore();

        ApplyStageTerrain(region.Terrain, "#141824");
        GameState.Instance?.AdvanceWave(0, $"{region.Name} (본편 독립 수련)");

        if (!string.IsNullOrEmpty(region.BossKey))
        {
            var bossDef = GameState.Instance?.Catalog?.FindBoss(region.BossKey);
            if (bossDef is not null)
            {
                var storyBoss = new StoryBoss2D();
                storyBoss.Configure(bossDef, Math.Max(region.RecommendedLevel, GameState.Instance?.Progression.Level ?? 1));
                storyBoss.GlobalPosition = _player.GlobalPosition + new Vector2(340, 0);
                storyBoss.BossStatsChanged += _hud.UpdateBossStats;
                storyBoss.BossDefeated += OnCanonicalBossDefeated;
                _activeStoryBoss = storyBoss;
                _entityContainer.AddChild(storyBoss);
            }
        }
        else
        {
            SpawnFieldWave(region.EnemyRoles, region.RecommendedLevel);
        }

        RefreshCampaignHud();
    }

    private void RefreshCampaignHud()
    {
        var gs = GameState.Instance;
        if (gs is null || gs.Catalog is null || gs.RunMode != GameRunMode.StoryCampaign)
        {
            _hud.UpdateCampaignHud("", new PortalPreview("", "", true, ""), showCampaignControls: false);
            return;
        }

        if (_inTrainingExpedition && _activeTraining is not null)
        {
            _hud.UpdateCampaignHud(
                $"선택 수련 중 · {_activeTraining.Name} ([H] 누르면 본편 거점으로 복귀)",
                new PortalPreview("", "", true, ""),
                showCampaignControls: true
            );
            return;
        }

        if (_currentStage is null) return;
        var statuses = gs.Progression.GetStageQuestStatuses(gs.Catalog, _currentStage.Id);
        string questSummary = statuses.Count == 0
            ? (_currentStage.IsVillage ? "안전 마을 · 정비·전직·주민 대화 가능" : "다음 차원문으로 이동하세요")
            : string.Join("  |  ", statuses.Select(s =>
                s.IsCompleted ? $"✓ {s.Definition.Title}" : $"{s.Definition.Title} ({s.CurrentCount}/{s.TargetCount})"));

        bool cleared = gs.Progression.AreCombatQuestsCleared(gs.Catalog, _currentStage.Id);
        var preview = StoryProgressionEngine.GetForwardPortalPreview(
            gs.Catalog,
            _currentStage.Id,
            gs.Progression.YoungPrincessCleared,
            cleared
        );

        if (_room != null) questSummary = RoomObjective(gs, cleared);
        _hud.UpdateCampaignHud(questSummary, preview, showCampaignControls: true);
    }

    private void OnForwardPortalPressed()
    {
        var gs = GameState.Instance;
        if (gs is null || gs.Catalog is null || _currentStage is null || _inTrainingExpedition || _transitioning) return;
        if (_room != null && !AtExit(gs, _currentStage)) return;

        bool cleared = gs.Progression.AreCombatQuestsCleared(gs.Catalog, _currentStage.Id);
        var preview = StoryProgressionEngine.GetForwardPortalPreview(
            gs.Catalog,
            _currentStage.Id,
            gs.Progression.YoungPrincessCleared,
            cleared
        );
        if (preview.IsLocked || string.IsNullOrEmpty(preview.DestinationId))
        {
            _hud.ShowSynergyBanner("이동 불가", preview.LockReason);
            return;
        }

        gs.Progression.RecordDialogueCompleted(gs.Catalog, _currentStage.Id);
        gs.NotifyProgressionChanged();
        gs.SaveCampaignProgress();
        CrossGate(preview.DestinationId, false);
    }

    private void OnReturnToNearestVillage()
    {
        var gs = GameState.Instance;
        if (gs is null || gs.Catalog is null) return;
        string villageId = StoryProgressionEngine.ResolveNearestVillage(gs.Catalog, gs.Progression.CurrentStageId);
        LoadCampaignStage(villageId);
    }

    private void OnUsePotion()
    {
        if (_player.TryUseHpPotion())
        {
            _hud.ShowSynergyBanner("HP 물약 사용", "체력을 회복했어요.");
            RefreshCampaignHud();
        }
    }

    private void ApplyStageTerrain(string terrainKey, string bgHex)
    {
        string path = $"res://assets/tiles/terrain_{terrainKey}.png";
        if (ResourceLoader.Exists(path))
        {
            _arenaFloor.Texture = ResourceLoader.Load<Texture2D>(path);
        }
        _arenaFloor.Modulate = new Color(0.88f, 0.88f, 0.92f);
        RenderingServer.SetDefaultClearColor(Color.FromHtml(bgHex));
    }

    // ------------------------------------------------------------------
    // 기존 4웨이브 + 디오 수련 아레나 모드 (보존)
    // ------------------------------------------------------------------
    private void StartTrainingArenaMode()
    {
        GameState.Instance?.StartNewRun();
        AudioManager.Instance?.PlayBgm("res://assets/audio/bgm_forest_1.ogg");
        RefreshCampaignHud();
        _dialogue.PlaySequence(CanonLore.OpeningCutscene, () => StartArenaWave(1));
    }

    private void StartArenaWave(int wave)
    {
        _aliveEnemies = 0;
        switch (wave)
        {
            case 1:
                GameState.Instance?.AdvanceWave(1, "웨이브 1 · 에델리오나 성채 복도 (사념체 돌진)");
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(360, -120), 1, false);
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(420, 80), 1, false);
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(-340, 140), 1, false);
                break;

            case 2:
                GameState.Instance?.AdvanceWave(2, "웨이브 2 · 칼리야 경계 언덕 (도깨비 원거리 견제)");
                SpawnEnemy(EnemyArchetype.Dokkaebi, new Vector2(390, -150), 2, false);
                SpawnEnemy(EnemyArchetype.Dokkaebi, new Vector2(-390, -140), 2, false);
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(340, 160), 2, false);
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(-320, 150), 2, false);
                break;

            case 3:
                GameState.Instance?.AdvanceWave(3, "웨이브 3 · 데스크니스 성채 앞 (저주받은 파수꾼)");
                SpawnEnemy(EnemyArchetype.CursedWarden, new Vector2(360, 0), 3, false);
                SpawnEnemy(EnemyArchetype.CursedWarden, new Vector2(-360, 0), 3, false);
                SpawnEnemy(EnemyArchetype.Dokkaebi, new Vector2(0, -240), 3, false);
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(0, 240), 3, false);
                break;

            default:
                StartArenaBossEncounter();
                break;
        }
    }

    private void StartArenaBossEncounter()
    {
        GameState.Instance?.AdvanceWave(4, "보스 결전 · 에델리오나 왕좌의 전당 (디오)");
        AudioManager.Instance?.PlayBgm("res://assets/audio/bgm_kingdom_boss.ogg");

        _dialogue.PlaySequence(CanonLore.BossIntroCutscene, () =>
        {
            var boss = _bossDioScene.Instantiate<BossDio2D>();
            boss.GlobalPosition = _player.GlobalPosition + new Vector2(360, 0);
            boss.BossStatsChanged += _hud.UpdateBossStats;
            boss.Phase2Entered += () =>
            {
                _camera.AddTrauma(0.65);
                _dialogue.PlaySequence(CanonLore.BossPhase2Cutscene, () => { });
            };
            boss.BossDefeated += OnArenaBossDefeated;
            _entityContainer.AddChild(boss);
        });
    }

    private void OnArenaBossDefeated()
    {
        _runEnded = true;
        _hud.HideBossBar();

        if (SaveManager.Instance is not null)
        {
            var prev = SaveManager.Instance.CurrentSave;
            var unlocked = prev.UnlockedRelicIds
                .Concat(GameState.Instance?.EquippedRelics.Select(r => r.Id) ?? [])
                .Distinct(StringComparer.Ordinal)
                .ToList();

            SaveManager.Instance.Save(prev with
            {
                RunsCompleted = prev.RunsCompleted + 1,
                BestWaveReached = Math.Max(prev.BestWaveReached, 4),
                BossDioDefeated = true,
                UnlockedRelicIds = unlocked,
            });
        }

        _dialogue.PlaySequence(CanonLore.VictoryCutscene, () =>
        {
            GetTree().ChangeSceneToFile("res://scenes/TitleScreen.tscn");
        });
    }

    // ------------------------------------------------------------------
    // 공통 스폰 · 유물 드래프트 · 피격/패배 처리
    // ------------------------------------------------------------------
    private void SpawnEnemy(EnemyArchetype archetype, Vector2 offsetFromPlayer, int level, bool isBossSummon)
    {
        var actor = _enemyScene.Instantiate<EnemyActor2D>();
        actor.Configure(archetype, level, isBossSummon);
        actor.GlobalPosition = _player.GlobalPosition + offsetFromPlayer;
        if (_room != null)
        {
            actor.GlobalPosition = _room.SafePoint(actor.GlobalPosition);
            actor.ThoughtSkin = _currentStage?.ChapterNumber == 2;
        }
        actor.Defeated += OnEnemyDefeated;
        _entityContainer.AddChild(actor);
        if (!isBossSummon) _aliveEnemies++;
    }

    private void OnEnemyDefeated(EnemyActor2D actor)
    {
        if (actor.IsBossSummon)
        {
            _activeStoryBoss?.NotifySummonDefeated();
            return;
        }

        _aliveEnemies = Math.Max(0, _aliveEnemies - 1);
        var gs = GameState.Instance;

        if (gs is not null && gs.RunMode == GameRunMode.StoryCampaign && gs.Catalog is not null)
        {
            if (_inTrainingExpedition)
            {
                if (_aliveEnemies == 0)
                {
                    _hud.ShowSynergyBanner("수련 웨이브 완료!", "거점으로 복귀합니다.");
                    LoadCampaignStage(gs.Progression.CurrentStageId);
                }
                return;
            }

            if (_currentStage is not null)
            {
                int expGain = 22 + _currentStage.EntranceLevel * 8;
                int goldGain = 18 + _currentStage.EntranceLevel * 4;
                int lvs = gs.Progression.GrantRewards(gs.Catalog, expGain, goldGain);
                gs.Progression.RecordEnemyKill(gs.Catalog, _currentStage.Id, isBossSummon: false);
                gs.NotifyProgressionChanged();
                if (lvs > 0)
                {
                    _hud.ShowSynergyBanner($"레벨 업! Lv.{gs.Progression.Level}", "전직(K) 메뉴에서 새 전직을 확인해 보세요.");
                }

                if (_aliveEnemies == 0)
                {
                    _player.HealBetweenWaves(0.35);
                    if (gs.Progression.AreCombatQuestsCleared(gs.Catalog, _currentStage.Id)
                        || gs.Progression.CanDrawSword(gs.Catalog))
                    {
                        gs.SaveCampaignProgress();
                        RefreshCampaignHud();
                        OpenRelicDraft();
                    }
                    else
                    {
                        // 아직 사냥 목표가 남았으면 추가 웨이브 소환
                        SpawnFieldWave(_currentStage.EnemyRoles, Math.Max(_currentStage.EntranceLevel, gs.Progression.Level));
                        RefreshCampaignHud();
                    }
                }
                else
                {
                    RefreshCampaignHud();
                }
            }
            return;
        }

        // TrainingArena 모드
        if (_aliveEnemies > 0 || _runEnded) return;
        _player.HealBetweenWaves(0.35);
        OpenRelicDraft();
    }

    private void OpenRelicDraft()
    {
        _draftIndex++;
        int seed = (GameState.Instance?.RunSeed ?? 20261213) + _draftIndex * 97;
        var owned = GameState.Instance?.EquippedRelics.Select(r => r.Id) ?? [];
        var offers = RelicDraftEngine.RollThreeChoices(owned, seed, 3);
        if (offers.Count > 0)
        {
            _relicDraft.ShowOffers(offers);
        }
    }

    private void OnRelicChosen(string relicId)
    {
        var relic = RelicCatalog.FindById(relicId);
        if (relic is not null)
        {
            GameState.Instance?.EquipRelic(relic);
        }

        if (GameState.Instance?.RunMode == GameRunMode.StoryCampaign)
        {
            GameState.Instance.SaveCampaignProgress();
            RefreshCampaignHud();
            return;
        }

        int nextWave = (GameState.Instance?.CurrentWave ?? 1) + 1;
        StartArenaWave(nextWave);
    }

    private void OnPlayerDefeated()
    {
        if (GameState.Instance?.RunMode == GameRunMode.StoryCampaign && GameState.Instance.Catalog is not null)
        {
            // CANON.md/SYSTEMS.md: 패배 시 영구 성장을 잃지 않고 가장 가까운 안전 마을로 귀환
            string safeVillage = StoryProgressionEngine.ResolveNearestVillage(
                GameState.Instance.Catalog,
                GameState.Instance.Progression.CurrentStageId
            );
            _player.FullRestore();
            _dialogue.PlaySequence(
                [new DialogueLine("라일락", "lilac", "무리하지 마. 가장 가까운 마을에서 정비한 뒤 다시 도전하자.")],
                () => LoadCampaignStage(safeVillage)
            );
            return;
        }

        _runEnded = true;
        if (SaveManager.Instance is not null && GameState.Instance is not null)
        {
            var prev = SaveManager.Instance.CurrentSave;
            SaveManager.Instance.Save(prev with
            {
                BestWaveReached = Math.Max(prev.BestWaveReached, GameState.Instance.CurrentWave),
            });
        }

        _dialogue.PlaySequence(
            [new DialogueLine("하루", "haru", "지금은 쓰러졌지만… 검을 놓을 수 없어. 다시 일어서자.")],
            () => GetTree().ChangeSceneToFile("res://scenes/TitleScreen.tscn")
        );
    }

    private void OnImpactRequested(int hitstopMs, double cameraTrauma, double flashAlpha)
    {
        _camera.AddTrauma(cameraTrauma);
        _flashAlpha = Mathf.Max(_flashAlpha, (float)flashAlpha);

        if (hitstopMs > 0)
        {
            TriggerHitstop(hitstopMs);
        }
    }

    private async void TriggerHitstop(int durationMs)
    {
        Engine.TimeScale = 0.08;
        await ToSignal(GetTree().CreateTimer(durationMs / 1000.0, processAlways: true, processInPhysics: false, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);
        Engine.TimeScale = 1.0;
    }

    private void ClearActiveMonsters()
    {
        _activeStoryBoss = null;
        _aliveEnemies = 0;
        ResetRoom();
        foreach (Node child in _entityContainer.GetChildren())
        {
            if (child != _player)
            {
                child.QueueFree();
            }
        }
    }

    private static EnemyArchetype ParseArchetype(string role) => role switch
    {
        "Dokkaebi" => EnemyArchetype.Dokkaebi,
        "CursedWarden" => EnemyArchetype.CursedWarden,
        _ => EnemyArchetype.Thought,
    };
}
