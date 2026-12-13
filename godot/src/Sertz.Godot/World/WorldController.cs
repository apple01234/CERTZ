using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Narrative;
using Sertz.Core.Relics;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;
using Sertz.Godot.Ui;

namespace Sertz.Godot.World;

/// <summary>
/// SERTZ Phase 2 버티컬 슬라이스 월드 컨트롤러.
/// 오프닝 정본 대사 → 3개 역할 웨이브(매 웨이브 종료 시 3지선다 유물 빌드 카드) → 보스 디오 2페이즈 결전.
/// </summary>
public partial class WorldController : Node2D
{
    private PackedScene _enemyScene = null!;
    private PackedScene _bossScene = null!;

    private HaruPlayer2D _player = null!;
    private CameraShake2D _camera = null!;
    private CombatHudController _hud = null!;
    private RelicDraftController _relicDraft = null!;
    private DialogueOverlayController _dialogue = null!;
    private ColorRect _flashOverlay = null!;
    private Node2D _entityContainer = null!;

    private int _aliveEnemies;
    private int _draftIndex;
    private float _flashAlpha;
    private bool _runEnded;

    public override void _Ready()
    {
        _enemyScene = ResourceLoader.Load<PackedScene>("res://scenes/Enemy.tscn");
        _bossScene = ResourceLoader.Load<PackedScene>("res://scenes/BossDio.tscn");

        _player = GetNode<HaruPlayer2D>("Entities/Player");
        _camera = GetNode<CameraShake2D>("Entities/Player/CameraShake2D");
        _hud = GetNode<CombatHudController>("HudLayer/CombatHud");
        _relicDraft = GetNode<RelicDraftController>("OverlayLayer/RelicDraftOverlay");
        _dialogue = GetNode<DialogueOverlayController>("OverlayLayer/DialogueOverlay");
        _flashOverlay = GetNode<ColorRect>("OverlayLayer/FlashOverlay");
        _entityContainer = GetNode<Node2D>("Entities");

        _player.StatsChanged += _hud.UpdatePlayerStats;
        _player.PerfectDodged += () => _hud.ShowSynergyBanner("저스트 회피!", "검기 +25 · 공명 +20 · 반격 강화");
        _player.ImpactRequested += OnImpactRequested;
        _player.PlayerDefeated += OnPlayerDefeated;

        _relicDraft.RelicChosen += OnRelicChosen;

        GameState.Instance?.StartNewRun();
        AudioManager.Instance?.PlayBgm("res://assets/audio/bgm_forest_1.ogg");

        _dialogue.PlaySequence(CanonLore.OpeningCutscene, () => StartWave(1));
    }

    public override void _Process(double delta)
    {
        if (_flashAlpha > 0.001f)
        {
            _flashAlpha = Mathf.Max(0f, _flashAlpha - (float)delta * 3.5f);
            _flashOverlay.Color = new Color(1f, 0.96f, 0.9f, _flashAlpha);
        }

        _hud.UpdateSkillCooldowns(_player.Swordsmanship);
    }

    private void StartWave(int wave)
    {
        _aliveEnemies = 0;
        switch (wave)
        {
            case 1:
                GameState.Instance?.AdvanceWave(1, "웨이브 1 · 에델리오나 성채 복도 (사념체 돌진)");
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(360, -120));
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(420, 80));
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(-340, 140));
                break;

            case 2:
                GameState.Instance?.AdvanceWave(2, "웨이브 2 · 칼리야 경계 언덕 (도깨비 원거리 견제)");
                SpawnEnemy(EnemyArchetype.Dokkaebi, new Vector2(390, -150));
                SpawnEnemy(EnemyArchetype.Dokkaebi, new Vector2(-390, -140));
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(340, 160));
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(-320, 150));
                break;

            case 3:
                GameState.Instance?.AdvanceWave(3, "웨이브 3 · 데스크니스 성채 앞 (저주받은 파수꾼)");
                SpawnEnemy(EnemyArchetype.CursedWarden, new Vector2(360, 0));
                SpawnEnemy(EnemyArchetype.CursedWarden, new Vector2(-360, 0));
                SpawnEnemy(EnemyArchetype.Dokkaebi, new Vector2(0, -240));
                SpawnEnemy(EnemyArchetype.Thought, new Vector2(0, 240));
                break;

            default:
                StartBossEncounter();
                break;
        }
    }

    private void SpawnEnemy(EnemyArchetype archetype, Vector2 offsetFromPlayer)
    {
        var actor = _enemyScene.Instantiate<EnemyActor2D>();
        actor.Configure(archetype);
        actor.GlobalPosition = _player.GlobalPosition + offsetFromPlayer;
        actor.Defeated += OnEnemyDefeated;
        _entityContainer.AddChild(actor);
        _aliveEnemies++;
    }

    private void OnEnemyDefeated(EnemyActor2D actor)
    {
        _aliveEnemies = Math.Max(0, _aliveEnemies - 1);
        if (_aliveEnemies > 0 || _runEnded) return;

        _player.HealBetweenWaves(0.35);
        OpenRelicDraftForNextWave();
    }

    private void OpenRelicDraftForNextWave()
    {
        _draftIndex++;
        int seed = (GameState.Instance?.RunSeed ?? 20261213) + _draftIndex * 97;
        var owned = GameState.Instance?.EquippedRelics.Select(r => r.Id) ?? [];
        var offers = RelicDraftEngine.RollThreeChoices(owned, seed, 3);
        _relicDraft.ShowOffers(offers);
    }

    private void OnRelicChosen(string relicId)
    {
        var relic = RelicCatalog.FindById(relicId);
        if (relic is not null)
        {
            GameState.Instance?.EquipRelic(relic);
        }

        int nextWave = (GameState.Instance?.CurrentWave ?? 1) + 1;
        StartWave(nextWave);
    }

    private void StartBossEncounter()
    {
        GameState.Instance?.AdvanceWave(4, "보스 결전 · 에델리오나 왕좌의 전당 (디오)");
        AudioManager.Instance?.PlayBgm("res://assets/audio/bgm_kingdom_boss.ogg");

        _dialogue.PlaySequence(CanonLore.BossIntroCutscene, () =>
        {
            var boss = _bossScene.Instantiate<BossDio2D>();
            boss.GlobalPosition = _player.GlobalPosition + new Vector2(360, 0);
            boss.BossStatsChanged += _hud.UpdateBossStats;
            boss.Phase2Entered += () =>
            {
                _camera.AddTrauma(0.65);
                _dialogue.PlaySequence(CanonLore.BossPhase2Cutscene, () => { });
            };
            boss.BossDefeated += OnBossDefeated;
            _entityContainer.AddChild(boss);
        });
    }

    private void OnBossDefeated()
    {
        _runEnded = true;
        _hud.HideBossBar();
        PersistRunResult(bossDefeated: true);
        _dialogue.PlaySequence(CanonLore.VictoryCutscene, () =>
        {
            GetTree().ChangeSceneToFile("res://scenes/TitleScreen.tscn");
        });
    }

    private void OnPlayerDefeated()
    {
        _runEnded = true;
        PersistRunResult(bossDefeated: false);
        _hud.ShowSynergyBanner("쓰러졌습니다", "타이틀로 돌아가 새 유물 조합으로 재도전하세요");
        GetTree().CreateTimer(2.4).Timeout += () =>
        {
            GetTree().ChangeSceneToFile("res://scenes/TitleScreen.tscn");
        };
    }

    private void PersistRunResult(bool bossDefeated)
    {
        var saveMgr = SaveManager.Instance;
        if (saveMgr is null) return;

        var cur = saveMgr.CurrentSave;
        int reached = GameState.Instance?.CurrentWave ?? 1;
        var unlocked = cur.UnlockedRelicIds
            .Concat(GameState.Instance?.EquippedRelics.Select(r => r.Id) ?? [])
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var updated = cur with
        {
            RunsCompleted = cur.RunsCompleted + (bossDefeated ? 1 : 0),
            BestWaveReached = Math.Max(cur.BestWaveReached, reached),
            BossDioDefeated = cur.BossDioDefeated || bossDefeated,
            UnlockedRelicIds = unlocked,
            ScreenShakeScale = AccessibilitySettings.Instance?.ScreenShakeScale ?? cur.ScreenShakeScale,
            FlashIntensityScale = AccessibilitySettings.Instance?.FlashIntensityScale ?? cur.FlashIntensityScale,
            HitstopEnabled = AccessibilitySettings.Instance?.HitstopEnabled ?? cur.HitstopEnabled,
        };
        saveMgr.Save(updated);
    }

    private void OnImpactRequested(int hitstopMs, double cameraTrauma, double flashAlpha)
    {
        _camera.AddTrauma(cameraTrauma);
        _flashAlpha = Math.Max(_flashAlpha, (float)flashAlpha);
    }
}
