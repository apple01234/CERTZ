using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Combat;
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
    private EndgameChallengeEngine _endgame => GameState.Instance!.Challenges;
    private TowerFloorPlan? _tower;
    private BossDefinition? _rush;
    private Label? _perfOverlay;
    private PackedScene _enemyScene = null!;
    private PackedScene _bossDioScene = null!;

    private TextureRect _arenaFloor = null!;
    private HaruPlayer2D _player = null!;
    private CameraShake2D _camera = null!;
    private WorldCameraRig _cameraRig = null!;
    private Node2D? _playerLight;
    private CombatHudController _hud = null!;
    private RelicDraftController _relicDraft = null!;
    private DialogueOverlayController _dialogue = null!;
    private WorldMenuOverlay _worldMenu = null!;
    private StoryAtmosphere _atmosphere = null!;
    private RoomMinimap _minimap = null!;
    private MemoryJournalOverlay _journal = null!;
    private float _mercyCooldown;
    private MmoChatBox _mmoChat = null!;
    private DesktopMenu _desktop = null!;
    private double _perfTimer;
    private MmoPartyFrame _partyFrame = null!;
    private MmoSocialOverlay _mmoSocial = null!;
    private readonly Dictionary<string, MmoAdventurer2D> _remoteAvatars = [];
    private readonly List<MmoAdventurer2D> _localMmoAvatars = [];
    private ColorRect _flashOverlay = null!;
    private Node2D _entityContainer = null!;

    private int _aliveEnemies;
    private int _draftIndex;
    private float _flashAlpha;
    private ulong _hitstopEndUsec;
    private Node2D? _stageDecor;
    private bool _runEnded;
    private bool _inTrainingExpedition;
    private TrainingRegionDefinition? _activeTraining;
    private StageDefinition? _currentStage;
    private StoryBoss2D? _activeStoryBoss;

    private bool _previousAutoQuit;
    private ConfirmationDialog? _saveRetry;
    private bool _retryOnResume;

    public override void _Ready()
    {
        _previousAutoQuit = GetTree().AutoAcceptQuit;
        GetTree().AutoAcceptQuit = false;
        if (OathUi.Touch) GetTree().QuitOnGoBack = false;
        _enemyScene = ResourceLoader.Load<PackedScene>("res://scenes/Enemy.tscn");
        _bossDioScene = ResourceLoader.Load<PackedScene>("res://scenes/BossDio.tscn");

        _arenaFloor = GetNode<TextureRect>("ArenaFloor");
        _player = GetNode<HaruPlayer2D>("Entities/Player");
        _camera = GetNode<CameraShake2D>("Entities/Player/CameraShake2D");
        _cameraRig = new WorldCameraRig { Name = "WorldCameraRig" };
        AddChild(_cameraRig);
        _cameraRig.Attach(_camera, _player);
        _playerLight = LitLightingHelper.AttachPointLight(_player, new Vector2(0, -14), new Color("ffe8c2"), 260f, 0.55f, 1.25f, "PlayerAuraLight");
        _hud = GetNode<CombatHudController>("HudLayer/CombatHud");
        _relicDraft = GetNode<RelicDraftController>("OverlayLayer/RelicDraftOverlay");
        _dialogue = GetNode<DialogueOverlayController>("OverlayLayer/DialogueOverlay");
        _flashOverlay = GetNode<ColorRect>("OverlayLayer/FlashOverlay");
        _entityContainer = GetNode<Node2D>("Entities");

        _dialogue.VisibilityChanged += () =>
        {
            _cameraRig?.SetDialogueFocus(_dialogue.Visible);
            if (_room != null && _dialogue.Visible) _room.Marker.Hide();
        };
        _worldMenu = new WorldMenuOverlay();
        GetNode<CanvasLayer>("OverlayLayer").AddChild(_worldMenu);
        _atmosphere = new StoryAtmosphere { Name = "StoryAtmosphere" };
        AddChild(_atmosphere);
        _minimap = new RoomMinimap { Name = "RoomMinimap" };
        GetNode<CanvasLayer>("HudLayer").AddChild(_minimap);
        _journal = new MemoryJournalOverlay { Name = "MemoryJournalOverlay" };
        _journal.RestoreRoomBgmRequested += () =>
        {
            if (_currentStage is not null)
                AudioManager.Instance?.PlayBgm(StoryAtmosphere.ResolveBgmPath(_currentStage));
        };
        GetNode<CanvasLayer>("OverlayLayer").AddChild(_journal);
        _mmoChat = new MmoChatBox { Name = "MmoChatBox" };
        _mmoChat.LocalChatSent += text => _player.ShowSpeechBubble(text);
        _mmoChat.TypingChanged += typing =>
        {
            _player.IsTyping = typing;
            if (OathUi.Touch) _hud.Visible = !typing && !_transitioning;
        };
        _desktop = new DesktopMenu { Name = "DesktopMenu" };
        _desktop.PerformanceRequested += TogglePerfOverlay;
        GetNode<CanvasLayer>("OverlayLayer").AddChild(_desktop);
        _hud.PauseRequested += _desktop.Open;
        GetNode<CanvasLayer>("HudLayer").AddChild(_mmoChat);

        _partyFrame = new MmoPartyFrame { Name = "MmoPartyFrame" };
        GetNode<CanvasLayer>("HudLayer").AddChild(_partyFrame);

        _mmoSocial = new MmoSocialOverlay { Name = "MmoSocialOverlay" };
        _mmoSocial.ProgressionBoosted += () => { _player.RefreshNameplate(); RefreshCampaignHud(); };
        GetNode<CanvasLayer>("OverlayLayer").AddChild(_mmoSocial);
        var dialogs = new Control[] { _dialogue, _relicDraft, _worldMenu, _journal, _desktop, _mmoSocial };
        void RefreshFieldVisibility() => GetNode<CanvasLayer>("HudLayer").Visible = !dialogs.Any(item => item.Visible);
        foreach (var dialog in dialogs) dialog.VisibilityChanged += RefreshFieldVisibility;
        RefreshFieldVisibility();

        var net = MmoNetworkManager.Instance;
        if (net is not null)
        {
            net.RemotePeerUpdated += OnRemotePeerUpdated;
            net.RemotePeerLeft += OnRemotePeerLeft;
            net.PartyChanged += RebuildLocalMmoAvatars;
            net.GuildChanged += _player.RefreshNameplate;
        }

        _player.StatsChanged += (hp, maxHp, shield, aura, res, berserker) =>
        {
            _hud.UpdatePlayerStats(hp, maxHp, shield, aura, res, berserker);
            if (_playerLight is not null)
            {
                _playerLight.Set("color", berserker ? new Color("ff6e52") : new Color("ffe8c2"));
                _playerLight.Set("energy", berserker ? 1.15f : 0.55f);
                _playerLight.Set("range", berserker ? 340f : 260f);
            }
        };
        _player.PerfectDodged += () => _hud.ShowSynergyBanner("저스트 회피!", GameState.Instance?.Progression.HasSword == true
            ? $"{FinisherName} 준비 · 검기 +40 · 공명 +20 · 강화 2.4초" : "검기 +25 · 공명 +20 · 강화 2.4초");
        _player.ImpactRequested += OnImpactRequested;
        _player.PlayerDefeated += OnPlayerDefeated;
        _player.HitLanded += (_, isCrit) => _hud.RegisterComboHit(isCrit);
        _player.NoSkillTarget += _hud.ShowNoSkillTarget;
        _hud.HotkeyPressed += _player.RequestHotkey;

        _relicDraft.RelicChosen += OnRelicChosen;

        _hud.WarpButtonPressed += () => _worldMenu.Open(WorldMenuOverlay.MenuTab.Warp);
        _hud.ChallengeButtonPressed += () => _worldMenu.Open(WorldMenuOverlay.MenuTab.Challenge);
        _worldMenu.TowerRequested += StartInfiniteTowerFloor;
        _worldMenu.RushRequested += StartBossRushEncounter;
        _worldMenu.TierRequested += CycleTier;
        _worldMenu.AccessoryRequested += CycleAccessory;
        _worldMenu.BattleLookRequested += look =>
        {
            _desktop.ChooseBattleLook(look);
            _player.ApplyBattleLook(look);
        };
        _hud.JobMenuButtonPressed += () => _worldMenu.Open(WorldMenuOverlay.MenuTab.ClassJob);
        _hud.GearMenuButtonPressed += () => _worldMenu.Open(WorldMenuOverlay.MenuTab.GearAndVillage);
        _hud.ShopRequested += () => _worldMenu.Open(WorldMenuOverlay.MenuTab.Shop);
        _hud.RelicsRequested += () => _worldMenu.Open(WorldMenuOverlay.MenuTab.Relics);
        _hud.PotionButtonPressed += OnUsePotion;
        _hud.VillageReturnButtonPressed += OnReturnToNearestVillage;
        _hud.ForwardPortalButtonPressed += OnForwardPortalPressed;
        _hud.ActMercyButtonPressed += OnActMercyPressed;
        _hud.JournalButtonPressed += () => _journal.Open(_room);
        _hud.MmoHubButtonPressed += () => _mmoSocial.Open(0);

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

    private string FinisherName => _player.Swordsmanship.Style.Skill(HaruSkillId.Issen).Label;

    public override void _Notification(int what)
    {
        if (!IsNodeReady()) return;
        if (_saveRetry is { } retry)
        {
            // Never bypass a pending result with a second OS close, or stack dialogs on resume.
            if (what == NotificationWMCloseRequest && retry.Name == "RetryQuit")
                retry.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
            return;
        }
        if (what == NotificationWMCloseRequest)
        {
            RequestQuit();
            return;
        }
        if (GameState.Instance is { RunMode: GameRunMode.StoryCampaign } gs)
        {
            if (what == NotificationApplicationPaused)
                _retryOnResume = !gs.SaveCampaignProgress();
            if (what == NotificationApplicationResumed && _retryOnResume)
            {
                _retryOnResume = false;
                if (SaveManager.Instance?.LastWriteFailed == true && !gs.SaveCampaignProgress())
                    RetrySave(gs.SaveCampaignProgress, "앱을 나갈 때 진행 상황을 저장하지 못했어요.");
            }
        }
        if (what != NotificationWMGoBackRequest || _transitioning || !OathUi.Touch) return;
        if (_desktop.Visible) _desktop.Close();
        else if (_worldMenu.Visible) _worldMenu.Back();
        else if (_journal.Visible) _journal.Back();
        else if (_mmoSocial.Visible) _mmoSocial.Close();
        else if (_mmoChat.IsTyping) _mmoChat.CloseInput();
        else if (!_hud.CloseMenu() && !GetTree().Paused) _desktop.Open();
    }

    private void RequestQuit()
    {
        if (GameState.Instance is not { RunMode: GameRunMode.StoryCampaign } gs || gs.SaveCampaignProgress())
        {
            GetTree().Quit();
            return;
        }

        RetrySave(gs.SaveCampaignProgress, "진행 상황을 저장하지 못했어요.", quit: true);
    }

    private void RetrySave(Func<bool> write, string reason, Action? resume = null, bool quit = false)
    {
        if (_saveRetry != null) return;
        bool wasPaused = GetTree().Paused;
        var focus = GetViewport().GuiGetFocusOwner();
        GetTree().Paused = true;
        var prompt = _saveRetry = new ConfirmationDialog
        {
            Name = quit ? "RetryQuit" : "RetrySave", Title = "저장 실패", Exclusive = true, Borderless = true, DialogHideOnOk = false,
            DialogText = reason + "\n저장 공간을 확인한 뒤 다시 시도해 주세요.",
            OkButtonText = quit ? "다시 저장하고 종료" : "다시 저장",
            CancelButtonText = "게임으로 돌아가기",
            ProcessMode = ProcessModeEnum.Always,
        };
        AddChild(prompt);
        prompt.AddThemeStyleboxOverride("panel", OathUi.Frame(20));
        prompt.GetLabel().HorizontalAlignment = HorizontalAlignment.Center;
        OathUi.Text(prompt.GetLabel(), 20, OathUi.Gold);
        prompt.GetOkButton().CustomMinimumSize = prompt.GetCancelButton().CustomMinimumSize = new(202, 48);
        OathUi.Button(prompt.GetOkButton(), true);
        OathUi.Button(prompt.GetCancelButton());
        void Finish(bool saved)
        {
            if (_saveRetry != prompt) return;
            _saveRetry = null;
            prompt.Hide();
            prompt.QueueFree();
            GetTree().Paused = wasPaused;
            if (quit && saved) { GetTree().Quit(); return; }
            if (IsInstanceValid(focus) && focus!.IsVisibleInTree()) focus.GrabFocus();
            resume?.Invoke();
        }
        prompt.Confirmed += () =>
        {
            if (_saveRetry != prompt) return;
            if (write()) Finish(true);
            else prompt.DialogText = reason + "\n저장 공간과 쓰기 권한을 확인해 주세요.";
        };
        void ShowRetry()
        {
            if (_saveRetry != prompt || !prompt.IsInsideTree()) return;
            prompt.PopupCentered(new Vector2I(560, 202));
            prompt.GetOkButton().GrabFocus();
        }
        // Only a quit request can be withdrawn. Esc schedules a deferred hide in AcceptDialog.
        prompt.GetCancelButton().Visible = quit;
        prompt.Canceled += () =>
        {
            if (quit) Finish(false);
            else Callable.From(ShowRetry).CallDeferred();
        };
        ShowRetry();
    }

    public override void _ExitTree()
    {
        GetTree().AutoAcceptQuit = _previousAutoQuit;
        Engine.TimeScale = 1.0;
        if (MmoNetworkManager.Instance is { } net)
        {
            net.RemotePeerUpdated -= OnRemotePeerUpdated;
            net.RemotePeerLeft -= OnRemotePeerLeft;
            net.PartyChanged -= RebuildLocalMmoAvatars;
            net.GuildChanged -= _player.RefreshNameplate;
        }
    }

    public override void _Process(double delta)
    {
        if (_hitstopEndUsec > 0 && Time.GetTicksUsec() >= _hitstopEndUsec)
        {
            _hitstopEndUsec = 0;
            Engine.TimeScale = 1.0;
        }

        if (_flashAlpha > 0.001f)
        {
            _flashAlpha = Mathf.Max(0f, _flashAlpha - (float)delta * 3.5f);
            _flashOverlay.Color = new Color(1f, 0.96f, 0.9f, _flashAlpha);
        }

        if (_mercyCooldown > 0f) _mercyCooldown = Mathf.Max(0f, _mercyCooldown - (float)delta);
        if (_perfOverlay is not null && _perfOverlay.Visible && (_perfTimer -= delta) <= 0)
        {
            _perfTimer = .25;
            double fps = Engine.GetFramesPerSecond();
            double ms = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
            int nodes = (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
            int relics = GameState.Instance?.BuildProfile?.Equipped.Count ?? 0;
            var textures = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed);
            string memory = textures > 0 ? $"{textures / 1048576.0:F1} MiB" : "측정 불가";
            _perfOverlay.Text = OathUi.Touch ? $"{fps:F0} FPS  ·  전체 텍스처 {memory}" :
                $"FPS {fps:F0} ({ms:F1}ms) | 전체 텍스처 {memory} | Nodes {nodes} | 티어:[{_endgame.CurrentTier.Name}] | 탑:{_endgame.TowerFloor}층(최고{_endgame.TowerBestFloor}) | 유물:{relics} | [F6]탑 [F7]보스러시 [F8]티어 [F9]숨김";
        }
        _hud.UpdateSkillCooldowns(_player.Swordsmanship, _player.Combat.DashCooldownTimerMs);
        if (_room != null && !_transitioning) Guide((float)delta);
        if (_currentStage is not null)
        {
            MmoNetworkManager.Instance?.BroadcastPlayerState(
                _currentStage.Id,
                GameState.Instance?.Progression.Level ?? 1,
                _player.GlobalPosition,
                _player.Facing.X < 0,
                (float)delta);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_transitioning || GetTree().Paused || _mmoChat.IsTyping) return;
        if (@event is not InputEventKey key || !key.Pressed || key.Echo || key.AltPressed || key.CtrlPressed || key.MetaPressed) return;
        if (key.Keycode is Key.Escape or Key.F1)
        {
            _desktop.Open();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (GameState.Instance?.RunMode != GameRunMode.StoryCampaign) return;
        if (WorldMenuOverlay.Shortcut(key.Keycode) is { } tab)
        {
            _worldMenu.Open(tab);
            GetViewport().SetInputAsHandled();
            return;
        }

        switch (key.Keycode)
        {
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
            case Key.T:
                OnActMercyPressed();
                GetViewport().SetInputAsHandled();
                break;
            case Key.N:
                _journal.Open(_room);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Tab:
                _minimap.ToggleVisibility();
                GetViewport().SetInputAsHandled();
                break;
            case Key.P:
                _mmoSocial.Open(0);
                GetViewport().SetInputAsHandled();
                break;
            case Key.F6:
                StartInfiniteTowerFloor();
                GetViewport().SetInputAsHandled();
                break;
            case Key.F7:
                StartBossRushEncounter();
                GetViewport().SetInputAsHandled();
                break;
            case Key.F8:
                CycleTier();
                GetViewport().SetInputAsHandled();
                break;
            case Key.F9:
                TogglePerfOverlay();
                GetViewport().SetInputAsHandled();
                break;
            case Key.F10:
                CycleAccessory();
                GetViewport().SetInputAsHandled();
                break;
            case Key.Enter:
            case Key.KpEnter:
                if (!_mmoChat.IsTyping)
                {
                    _mmoChat.OpenInput();
                    GetViewport().SetInputAsHandled();
                }
                break;
        }
    }

    // ------------------------------------------------------------------
    // 정본 스토리 캠페인 모드 (116구역)
    // ------------------------------------------------------------------
    private void LoadCampaignStage(string stageId, bool allowPrologueOpening = false, bool returning = false, bool retryBoss = false)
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
        _cameraRig?.SetBossFocus(null);
        _hud.HideBossBar();
        _player.GlobalPosition = Vector2.Zero;

        gs.Progression.EnterStage(stage.Id);
        PrepareRoom(gs, stage, returning);

        string header = StoryProgressionEngine.FormatStageBadge(stage);
        gs.AdvanceWave(Math.Max(1, stage.ChapterNumber), header);
        AudioManager.Instance?.PlayBgm(StoryAtmosphere.ResolveBgmPath(stage));
        _atmosphere.ApplyMood(StoryAtmosphere.ResolveMood(stage));
        _player.RefreshNameplate();
        RebuildLocalMmoAvatars();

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

        // 똑같은 대화는 말 걸기·조사·출구에서만 듣는다. 전투 의뢰는 입장 대사를 유지한다.
        string cutsceneKey = $"stage:{stage.Id}";
        if (stage.IntroLines.Count > 0 && (_room is null || !StoryProgressionEngine.IntroAtInteraction(stage))
            && !gs.Progression.SeenCutscenes.Contains(cutsceneKey))
        {
            PlayStageLines(stage, stage.IntroLines, () => BeginStageGameplay(stage, retryBoss));
            return;
        }

        BeginStageGameplay(stage, retryBoss);
    }

    private void PlayStageLines(StageDefinition stage, IReadOnlyList<PrologueLine> lines, Action then)
    {
        _dialogue.PlaySequence(PrologueLoader.ToDialogueLines(lines), () =>
        {
            // The last painting already has its own quest and epilogue markers in existing saves.
            if (stage.Id != StoryProgressionEngine.FinalStageId && stage.IntroLines.SequenceEqual(lines))
                GameState.Instance!.Progression.MarkCutsceneSeen($"stage:{stage.Id}");
            then();
        });
    }

    private void BeginStageGameplay(StageDefinition stage, bool retryBoss = false)
    {
        var gs = GameState.Instance;
        if (gs is null || gs.Catalog is null) return;

        if (_room != null)
        {
            gs.Progression.EvaluatePassiveQuests(gs.Catalog, stage.Id);
            gs.NotifyProgressionChanged();
            gs.SaveCampaignProgress();
            if (stage.IsVillage)
            {
                _player.FullRestore();
                gs.Progression.RecordDialogueCompleted(gs.Catalog, stage.Id);
                gs.SaveCampaignProgress();
                RefreshCampaignHud();
                _hud.ShowSynergyBanner(stage.Name, string.IsNullOrEmpty(stage.Subtitle) ? "안전 거점 · 휴식·전직·정비 가능" : stage.Subtitle);
                return;
            }
            bool talkOnly = stage.Quests.Count > 0 && stage.Quests.All(q => q.Type is "talk" or "reach") && !stage.IsBoss;
            if (stage.Id is StoryProgressionEngine.LilacStartId or CharacterProgression.TrainingGround
                || talkOnly
                || stage.EnemyRoles.Count == 0 && !stage.IsBoss
                || (stage.IsBoss || stage.Quests.Any(q => q.Type is "hunt" or "collect" or "level"))
                   && gs.Progression.AreCombatQuestsCleared(gs.Catalog, stage.Id))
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
            SpawnCanonicalBossForStage(stage, retryBoss);
            RefreshCampaignHud();
            return;
        }

        if (stage.EnemyRoles.Count == 0)
        {
            // 대화/이동 전용 구역 (예: 6장, 15장)
            gs.Progression.RecordDialogueCompleted(gs.Catalog, stage.Id);
            gs.SaveCampaignProgress();
            RefreshCampaignHud();
            _hud.ShowSynergyBanner(stage.Name, VirtualTouchControls.Enabled ? "평온한 구간 · 위쪽 이동 버튼을 눌러 주세요" : "평온한 구간 · [G] 버튼으로 다음 구역으로 이동하세요");
            return;
        }

        SpawnFieldWave(gs.Progression.FieldWave(stage), Math.Max(stage.EntranceLevel, gs.Progression.Level));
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
                if (position.DistanceTo(_player.Position) < 140)
                    position = _room.SafePoint(_room.Focus - offset * .55f);
                offset = position - _player.Position;
            }
            SpawnEnemy(archetype, offset, level, isBossSummon: false);
        }
    }

    private void SpawnCanonicalBossForStage(StageDefinition stage, bool retryBoss)
    {
        // An exploration toast can survive a map jump while the intro pauses its timer.
        _hud.ClearBanner();
        var gs = GameState.Instance;
        var bossDef = gs?.Catalog?.FindBoss(stage.BossKey);

        Action spawnAction = () =>
        {
            if (stage.BossKey == "dio")
            {
                var dio = _bossDioScene.Instantiate<BossDio2D>();
                dio.GlobalPosition = _room?.SafePoint(_room.Focus) ?? _player.GlobalPosition + new Vector2(360, 0);
                dio.BossStatsChanged += _hud.UpdateBossStats;
                dio.Phase2Entered += () =>
                {
                    _camera.AddTrauma(0.65);
                    _dialogue.PlaySequence(CanonLore.BossPhase2Cutscene, () => { });
                };
                dio.BossDefeated += () => OnCanonicalBossDefeated("dio", repelOnly: true);
                _entityContainer.AddChild(dio);
                _cameraRig?.SetBossFocus(dio);
                return;
            }

            if (bossDef is null) return;
            SpawnStoryBoss(bossDef, gs?.Progression.Level ?? 1);
        };

        if (retryBoss || (stage.BossIntroLines.Count > 0 && stage.BossIntroLines.SequenceEqual(stage.IntroLines)))
        {
            spawnAction();
            return;
        }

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

    private void SpawnStoryBoss(BossDefinition boss, int level)
    {
        var actor = new StoryBoss2D();
        actor.Configure(boss, level, _worldMenu.InChallenge ? _endgame.CurrentTier : null);
        actor.Position = _room?.SafePoint(_room.Focus) ?? _player.Position + new Vector2(340, 0);
        actor.BossStatsChanged += _hud.UpdateBossStats;
        actor.BossPhaseChanged += phase =>
        {
            _camera.AddTrauma(0.55);
            // Clear the banner before the next tell, especially over the upper petals.
            _hud.ShowSynergyBanner(boss.Name, $"{phase}단계 · 공격 패턴 전환!", 1.2f);
        };
        actor.BossSummonRequested += pos => SpawnEnemy(EnemyArchetype.Thought, pos - _player.GlobalPosition, level, true);
        actor.BossDefeated += OnCanonicalBossDefeated;
        _activeStoryBoss = actor;
        _entityContainer.AddChild(actor);
        _cameraRig?.SetBossFocus(actor);
    }

    private void OnCanonicalBossDefeated(string bossKey, bool repelOnly)
    {
        _activeStoryBoss = null;
        _cameraRig?.SetBossFocus(null);
        _hud.HideBossBar();

        var gs = GameState.Instance;
        if (gs is null || gs.Catalog is null) return;

        foreach (var child in _entityContainer.GetChildren())
            if (child is EnemyActor2D { IsBossSummon: true } or Projectile2D) child.QueueFree();
        if (_worldMenu.InChallenge)
        {
            TryCompleteChallenge(gs);
            return;
        }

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
        MmoNetworkManager.Instance?.PushChat("월드", $"{MmoNetworkManager.Instance.Nickname} 님이 [{bossDef?.Name ?? bossKey}] 토벌에 성공했습니다!", new Color("ffe478"));

        if (_currentStage.Id == StoryProgressionEngine.LilacFinalId && gs.Progression.YoungPrincessCleared)
        {
            _hud.ShowSynergyBanner("라일락 월드 완결!", "스타게이트(그랜드 플레닛)와 스노리카 외전이 열렸어요.");
        }

        RefreshCampaignHud();
        OpenRelicDraft();
    }

    private void LoadTrainingRegion(TrainingRegionDefinition region)
    {
        _currentStage = null;
        _inTrainingExpedition = true;
        _activeTraining = region;
        ClearActiveMonsters();
        _cameraRig?.SetBossFocus(null);
        _hud.HideBossBar();
        _player.GlobalPosition = Vector2.Zero;
        _cameraRig?.ResetLimits();
        _player.FullRestore();

        ApplyStageTerrain(region.Terrain, "#141824");
        GameState.Instance?.AdvanceWave(0, $"{region.Name} (본편 독립 수련)");

        if (!string.IsNullOrEmpty(region.BossKey))
        {
            var bossDef = GameState.Instance?.Catalog?.FindBoss(region.BossKey);
            if (bossDef is not null)
            {
                SpawnStoryBoss(bossDef, Math.Max(region.RecommendedLevel, GameState.Instance?.Progression.Level ?? 1));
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

        if (_worldMenu.InChallenge)
        {
            string tip = !_worldMenu.ChallengeUnderway ? "돌파 완료 · 도전 메뉴에서 계속하세요"
                : _rush != null ? "붉은 전조를 피하고 금빛 고리가 보이면 반격하세요" : "모든 적을 쓰러뜨리세요";
            _hud.UpdateCampaignHud(tip, new PortalPreview("", "", true, ""), true);
            return;
        }

        if (_inTrainingExpedition && _activeTraining is not null)
        {
            _hud.UpdateCampaignHud(
                $"선택 수련 중 · {_activeTraining.Name} (마을을 누르면 본편 복귀)",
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
        string villageId = _worldMenu.InChallenge || _inTrainingExpedition ? gs.Progression.CurrentStageId
            : StoryProgressionEngine.ResolveNearestVillage(gs.Catalog, gs.Progression.CurrentStageId);
        LoadCampaignStage(villageId);
    }

    private void OnUsePotion()
    {
        if (_player.TryUseHpPotion())
        {
            FloatingPopup2D.Spawn(_entityContainer, _player.GlobalPosition, "+HP 회복!", new Color("86ffb4"), 19);
            _hud.ShowSynergyBanner("HP 물약 사용", "체력을 회복했어요.");
            RefreshCampaignHud();
        }
    }

    private void OnActMercyPressed()
    {
        if (_mercyCooldown > 0f || _dialogue.Visible || _journal.Visible) return;
        _mercyCooldown = 0.85f;

        var nearbyEnemies = GetTree().GetNodesInGroup("enemies")
            .OfType<EnemyActor2D>()
            .Where(e => e.IsAlive && e.GlobalPosition.DistanceTo(_player.GlobalPosition) <= 260f)
            .OrderBy(e => e.GlobalPosition.DistanceSquaredTo(_player.GlobalPosition))
            .ToList();

        if (nearbyEnemies.Count > 0)
        {
            int pacifiedNow = 0;
            foreach (var enemy in nearbyEnemies.Take(2))
            {
                if (enemy.TryResonate())
                {
                    pacifiedNow++;
                }
            }
            if (pacifiedNow > 0)
            {
                if (GameState.Instance is { RunMode: GameRunMode.StoryCampaign } gs)
                {
                    gs.SparedCount += pacifiedNow;
                    gs.SaveCampaignProgress();
                }
                _hud.ShowSynergyBanner("✦ 화해 성공!", "검을 내리고 진심을 전하자 상대가 평온히 물러났어요.");
            }
            else
            {
                AudioManager.Instance?.PlayVoiceBlip("라일락");
                _hud.ShowSynergyBanner("✦ 교감 시도", "상대의 눈빛이 흔들린다 · 한 번 더 교감하면 화해할 수 있어요.");
            }
            return;
        }

        if (_currentStage is { IsBoss: true } bossStage)
        {
            var bossDef = GameState.Instance?.Catalog?.FindBoss(bossStage.BossKey);
            string bName = bossDef?.Name ?? "보스";
            AudioManager.Instance?.PlayVoiceBlip("기억의 별");
            FloatingPopup2D.Spawn(_entityContainer, _player.GlobalPosition, "✦ 결의 다지기!", new Color("ffe478"), 19);
            _hud.ShowSynergyBanner($"✦ 살피기 · {bName}", "차가운 검기 너머로 오래된 슬픔이 느껴진다. 결의가 흔들리지 않는다.");
            return;
        }

        AudioManager.Instance?.PlayVoiceBlip("기억의 별");
        FloatingPopup2D.Spawn(_entityContainer, _player.GlobalPosition, "✦ 평온함", new Color("b8e6ff"), 18);
        _hud.ShowSynergyBanner("✦ 마음 가다듬기", "펜던트가 조용히 맥박친다. 주변은 평온하다.");
    }

    private void ApplyStageTerrain(string terrainKey, string bgHex)
    {
        string tilePath = $"res://assets/tiles/terrain_{terrainKey}.png";
        if (!ResourceLoader.Exists(tilePath)) tilePath = "res://assets/tiles/terrain_castle.png";
        _arenaFloor.Texture = ResourceLoader.Load<Texture2D>(tilePath);
        // Keep one source pixel at two world units and let the background soften the seams.
        _arenaFloor.Scale = Vector2.One * 2;
        _arenaFloor.Size = new Vector2(1600, 1200);
        _arenaFloor.TextureFilter = TextureFilterEnum.Nearest;
        _arenaFloor.Modulate = new Color(.95f, 1f, 1.22f, .22f);
        RenderingServer.SetDefaultClearColor(terrainKey == "castle" ? new Color("22263a") : Color.FromHtml(bgHex));
        PopulateArenaProps(terrainKey);
    }

    private void ClearStageDecor()
    {
        if (_stageDecor is not null && GodotObject.IsInstanceValid(_stageDecor))
        {
            _stageDecor.QueueFree();
        }
        _stageDecor = null;
    }

    private void PopulateArenaProps(string terrainKey)
    {
        ClearStageDecor();
        _stageDecor = new Node2D { Name = "StageDecor", YSortEnabled = true, TextureFilter = TextureFilterEnum.Nearest };
        _entityContainer.AddChild(_stageDecor);

        string[] primary = terrainKey switch
        {
            "forest" or "grass" or "earth" => [
                "res://assets/phaser_objects/forest/obj_forest_tree_orange.png",
                "res://assets/phaser_objects/forest/obj_forest_tree_pink.png",
                "res://assets/phaser_objects/forest/obj_forest_rock_monument.png",
                "res://assets/phaser_objects/forest/obj_forest_bush_tall.png",
                "res://Props/Houses/Sprites/house_01.png",
            ],
            "castle" or "ruin" or "astral" => [
                "res://assets/phaser_objects/dungeon/obj_dungeon_throne.png",
                "res://assets/phaser_objects/dungeon/obj_dungeon_bookshelf.png",
                "res://assets/phaser_objects/dungeon/obj_dungeon_pentagram.png",
                "res://assets/phaser_objects/dungeon/obj_dungeon_chest.png",
                "res://assets/phaser_objects/dungeon/obj_dungeon_torch.png",
            ],
            "sand" or "volcano" or "rock" or "machine" => [
                "res://assets/phaser_objects/dungeon/obj_dungeon_anvil.png",
                "res://assets/phaser_objects/forest/obj_forest_tree_dried.png",
                "res://assets/phaser_objects/dungeon/obj_dungeon_grave.png",
                "res://assets/phaser_objects/forest/obj_forest_rock.png",
                "res://assets/phaser_objects/dungeon/obj_dungeon_torch.png",
            ],
            _ => [
                "res://assets/phaser_objects/town/obj_town_shop_black.png",
                "res://assets/phaser_objects/town/obj_town_stall_stripe.png",
                "res://assets/phaser_objects/town/obj_town_bench.png",
                "res://assets/phaser_objects/town/obj_town_planter.png",
                "res://Props/Trees/Sprites/tree_03.png",
            ],
        };

        string[] accents = [
            "res://assets/phaser_objects/town/obj_town_barrel.png",
            "res://assets/phaser_objects/dungeon/obj_dungeon_jar.png",
            "res://assets/phaser_objects/forest/obj_forest_bush.png",
            "res://assets/phaser_objects/dungeon/obj_dungeon_candle.png",
            "res://assets/phaser_objects/forest/obj_forest_sign.png",
        ];

        int seed = Math.Abs(terrainKey.GetHashCode());
        for (int i = 0; i < 18; i++)
        {
            float angle = (MathF.Tau / 18f) * i + ((seed + i * 19) % 7 - 3) * 0.04f;
            float radius = 500f + ((seed + i * 37) % 240);
            Vector2 pos = new Vector2(MathF.Cos(angle) * radius * 1.25f, MathF.Sin(angle) * radius * 0.85f);

            bool isLamp = i % 6 == 0;
            string assetPath = isLamp
                ? "res://Props/Lamps/Sprites/lamp_01.png"
                : (i % 3 == 0 ? accents[(seed + i) % accents.Length] : primary[(seed + i) % primary.Length]);

            if (!ResourceLoader.Exists(assetPath)) continue;
            var tex = ResourceLoader.Load<Texture2D>(assetPath);
            if (tex is null) continue;

            float targetW = assetPath.Contains("Houses") || assetPath.Contains("shop") || assetPath.Contains("stall") ? 136f
                : (assetPath.Contains("tree") || assetPath.Contains("Trees") || assetPath.Contains("throne") || assetPath.Contains("monument") ? 96f : 56f);
            float scale = Math.Clamp(targetW / Math.Max(16f, tex.GetWidth()), 1.0f, 3.0f);
            var sp = new Sprite2D
            {
                Texture = tex,
                TextureFilter = TextureFilterEnum.Nearest,
                Position = pos,
                Offset = new Vector2(0f, -tex.GetHeight() * 0.45f),
                Scale = Vector2.One * scale,
            };
            _stageDecor.AddChild(sp);
            StoryWorld.AddShadow(sp, new Vector2(0.55f, 0.32f));

            if (isLamp)
            {
                LitLightingHelper.AttachPointLight(sp, new Vector2(0f, -tex.GetHeight() * 0.7f), new Color("ffd27d"), 240f, 0.85f, 1.2f, $"ArenaLamp{i}");
            }
        }
    }

    // ------------------------------------------------------------------
    // 기존 4웨이브 + 디오 수련 아레나 모드 (보존)
    // ------------------------------------------------------------------
    private void StartTrainingArenaMode()
    {
        GameState.Instance?.StartNewRun();
        ApplyStageTerrain("castle", "#141824");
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
        _hud.HideBossBar();
        EndArena(true);
    }

    private void EndArena(bool won)
    {
        if (_runEnded) return;
        _runEnded = true;
        bool Save() => GameState.Instance!.SaveArenaResult(won);
        void Finish() => _dialogue.PlaySequence(won ? CanonLore.VictoryCutscene :
            [new DialogueLine("하루", "haru", "지금은 쓰러졌지만… 검을 놓을 수 없어. 다시 일어서자.")],
            () => GetTree().ChangeSceneToFile("res://scenes/TitleScreen.tscn"));
        if (Save()) Finish();
        else RetrySave(Save, "전투 수련 결과를 저장하지 못했어요.", Finish);
    }

    // ------------------------------------------------------------------
    // 공통 스폰 · 유물 드래프트 · 피격/패배 처리
    // ------------------------------------------------------------------
    private void SpawnEnemy(EnemyArchetype archetype, Vector2 offsetFromPlayer, int level, bool isBossSummon)
    {
        var actor = _enemyScene.Instantiate<EnemyActor2D>();
        actor.Configure(archetype, level, isBossSummon, _worldMenu.InChallenge ? _endgame.CurrentTier : null);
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
            if (_worldMenu.InChallenge)
            {
                TryCompleteChallenge(gs);
                return;
            }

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
                long expGain = gs.Progression.FieldExp(gs.Catalog, _currentStage, _aliveEnemies + 1);
                int goldGain = 18 + _currentStage.EntranceLevel * 4;
                int lvs = gs.Progression.GrantRewards(gs.Catalog, expGain, goldGain);
                gs.Progression.RecordEnemyKill(gs.Catalog, _currentStage.Id, isBossSummon: false);
                gs.NotifyProgressionChanged();
                gs.SaveCampaignProgress();
                if (lvs > 0)
                {
                    string jobs = VirtualTouchControls.Enabled ? "전직" : "전직(K)";
                    _hud.ShowSynergyBanner($"레벨 업! Lv.{gs.Progression.Level}", $"{jobs} 메뉴에서 새 전직을 확인해 보세요.");
                }

                if (_aliveEnemies == 0)
                {
                    _player.HealBetweenWaves(0.35);
                    if (gs.Progression.AreCombatQuestsCleared(gs.Catalog, _currentStage.Id)
                        || gs.Progression.CanDrawSword(gs.Catalog))
                    {
                        RefreshCampaignHud();
                        OpenRelicDraft();
                    }
                    else
                    {
                        // 아직 사냥 목표가 남았으면 추가 웨이브 소환
                        SpawnFieldWave(gs.Progression.FieldWave(_currentStage), Math.Max(_currentStage.EntranceLevel, gs.Progression.Level));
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

    private void OpenRelicDraft(bool starter = false)
    {
        var gs = GameState.Instance!;
        _draftIndex++;
        int seed = gs.RunSeed + _draftIndex * 97;
        var offers = RelicDraftEngine.RollThreeChoices(gs.UnlockedRelicIds, seed, equipped: gs.EquippedRelics, starter: starter);
        if (offers.Count > 0)
        {
            _relicDraft.ShowOffers(offers);
        }
        else if (_worldMenu.InChallenge) _worldMenu.Open(WorldMenuOverlay.MenuTab.Challenge);
    }

    private void OnRelicChosen(string relicId)
    {
        var gs = GameState.Instance!;
        var relic = RelicCatalog.FindById(relicId);
        if (relic is not null) gs.ClaimRelic(relic, _relicDraft.EquipOnClaim);
        void FinishChoice()
        {
            if (relic is not null)
            {
                AudioManager.Instance?.PlaySaveStarChime();
                _hud.ShowSynergyBanner(relic.Name, _relicDraft.EquipOnClaim ? relic.RuleSummary : "보관 완료 · 가방에서 유물을 교체할 수 있어요.");
            }
            if (gs.RunMode == GameRunMode.StoryCampaign)
            {
                RefreshCampaignHud();
                if (_worldMenu.InChallenge) _worldMenu.Open(WorldMenuOverlay.MenuTab.Challenge);
            }
            else StartArenaWave(gs.CurrentWave + 1);
        }
        if (gs.RunMode == GameRunMode.StoryCampaign && SaveManager.Instance?.LastWriteFailed == true)
            RetrySave(gs.SaveCampaignProgress, "선택한 유물을 저장하지 못했어요.", FinishChoice);
        else FinishChoice();
    }

    private void OnPlayerDefeated()
    {
        if (GameState.Instance is { RunMode: GameRunMode.StoryCampaign, Catalog: not null } gs)
        {
            _hud.ResetEncounter();
            string hint = _player.DefeatedBy switch
            {
                TelegraphShape.DashLine => "돌진이야. 길게 뻗은 선 옆으로 빠져나가자.",
                TelegraphShape.TidalWedge => "해일은 멀어질수록 넓어져. 해롤드 쪽으로 파고들면서 옆으로 빠져 봐.",
                TelegraphShape.TwinLanes => "첫 칼날을 피한 자리에 두 번째 검이 떨어져. 처음 빛났던 중앙으로 돌아가자.",
                TelegraphShape.Crosscut => "발밑을 가로지르는 선이 보이면 앞이나 뒤로 피하자. 옆으로는 벗어나기 어려워.",
                TelegraphShape.Petals => "꽃잎 사이로 들어가자. 꽃이 회전할 땐 처음 꽃잎이 피었던 자리로 옮겨 봐.",
                TelegraphShape.AreaRing => "충격파가 닿았어. 빛이 테두리에 닿기 전에 원 밖으로 나가자.",
                TelegraphShape.Annulus => "고리 한가운데는 안전해. 안쪽으로 파고들자.",
                TelegraphShape.ProjectileFan => "탄막은 멀어질수록 벌어져. 한 걸음 물러나서 틈으로 피하자.",
                TelegraphShape.CrossBeam => "십자의 두 선을 모두 벗어나야 해. 대각선으로 빠진 뒤 다음 전조를 보자.",
                TelegraphShape.GroundSeal => "발밑에 각인이 새겨진 순간, 그 자리를 벗어나. 원은 널 따라오지 않아.",
                _ => "금빛 고리가 줄어드는 동안이 반격할 기회야."
            };
            _player.FullRestore();
            if (_worldMenu.ChallengeUnderway && (_rush != null || _tower != null))
            {
                _dialogue.ShowRetryChoice(hint, "본편으로 돌아가기", () =>
                {
                    _worldMenu.ChallengeUnderway = false;
                    if (_rush != null) StartBossRushEncounter();
                    else StartInfiniteTowerFloor();
                }, () => LoadCampaignStage(gs.Progression.CurrentStageId));
                return;
            }
            if (_worldMenu.InChallenge || _inTrainingExpedition)
            {
                _dialogue.PlaySequence([new DialogueLine("라일락", "lilac", "잠시 쉬자. 마지막으로 돌파한 곳에서 다시 도전할 수 있어.")],
                    () => LoadCampaignStage(GameState.Instance.Progression.CurrentStageId));
                return;
            }
            // CANON.md/SYSTEMS.md: 패배 시 영구 성장을 잃지 않고 가장 가까운 안전 마을로 귀환
            string safeVillage = StoryProgressionEngine.ResolveNearestVillage(
                GameState.Instance.Catalog,
                GameState.Instance.Progression.CurrentStageId
            );
            if (_currentStage is { IsBoss: true } stage)
            {
                _dialogue.ShowRetryChoice(hint, "마을로 돌아가기",
                    () => LoadCampaignStage(stage.Id, retryBoss: true), () => LoadCampaignStage(safeVillage));
                return;
            }
            _dialogue.PlaySequence(
                [new DialogueLine("라일락", "lilac", "무리하지 마. 가장 가까운 마을에서 정비한 뒤 다시 도전하자.")],
                () => LoadCampaignStage(safeVillage)
            );
            return;
        }

        EndArena(false);
    }

    private void OnImpactRequested(int hitstopMs, double cameraTrauma, double flashAlpha)
    {
        _camera.AddTrauma(cameraTrauma, alreadyScaled: true);
        _flashAlpha = Mathf.Max(_flashAlpha, Math.Min(0.26f, (float)flashAlpha));

        if (hitstopMs > 0)
        {
            TriggerHitstop(hitstopMs);
        }
    }

    private void TriggerHitstop(int durationMs)
    {
        int clampedMs = Math.Clamp(durationMs, 15, 95);
        ulong targetEnd = Time.GetTicksUsec() + (ulong)clampedMs * 1000UL;
        if (targetEnd > _hitstopEndUsec)
        {
            _hitstopEndUsec = targetEnd;
        }
        Engine.TimeScale = 0.12;
    }

    private void ClearActiveMonsters()
    {
        // A retry can replace a paused fight before the last impact's slow motion expires.
        if (_hitstopEndUsec != 0)
        {
            _hitstopEndUsec = 0;
            Engine.TimeScale = 1.0;
        }
        _worldMenu.ChallengeUnderway = _worldMenu.InChallenge = false;
        _tower = null;
        _rush = null;
        _activeStoryBoss = null;
        _aliveEnemies = 0;
        ClearStageDecor();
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

    private void OnRemotePeerUpdated(RemotePeerState state)
    {
        if (_currentStage is null || state.StageId != _currentStage.Id) return;
        if (!_remoteAvatars.TryGetValue(state.Id, out var avatar) || !IsInstanceValid(avatar))
        {
            avatar = new MmoAdventurer2D { Name = $"Peer_{state.ShortId}" };
            avatar.Configure(state.Nickname, state.Guild, state.Level, state.SpriteFile, state.Position, isRemotePeer: true);
            _entityContainer.AddChild(avatar);
            _remoteAvatars[state.Id] = avatar;
        }
        avatar.UpdateRemoteTarget(state.Position, state.FlipH, state.Level, state.Guild);
    }

    private void OnRemotePeerLeft(string id)
    {
        if (_remoteAvatars.Remove(id, out var avatar) && IsInstanceValid(avatar))
        {
            avatar.QueueFree();
        }
    }

    private void RebuildLocalMmoAvatars()
    {
        foreach (var old in _localMmoAvatars)
        {
            if (IsInstanceValid(old)) old.QueueFree();
        }
        _localMmoAvatars.Clear();

        var net = MmoNetworkManager.Instance;
        if (net is null || _currentStage is null) return;
        int baseLv = GameState.Instance?.Progression.Level ?? 1;

        // 1. 영입된 파티 동료 배치
        int idx = 0;
        foreach (string compId in net.ActiveCompanionIds)
        {
            var spec = MmoNetworkManager.AllCompanions.FirstOrDefault(c => c.Id == compId);
            if (spec is null) continue;
            var offset = new Vector2(-58 - idx * 36, idx % 2 == 0 ? -42 : 42);
            var spawnPos = _room is not null ? _room.SafePoint(_player.Position + offset) : _player.Position + offset;
            var ally = new MmoAdventurer2D { Name = $"Companion_{spec.Id}" };
            ally.Configure(spec.Name, spec.Guild, Math.Max(1, baseLv), spec.SpriteFile, spawnPos, isPartyCompanion: true, role: spec.Role);
            _entityContainer.AddChild(ally);
            _localMmoAvatars.Add(ally);
            idx++;
        }

        // 2. 마을 광장 라이브 모험가 배치 (MMORPG 마을 분위기)
        if (_currentStage.IsVillage && _room is not null)
        {
            (string Name, string Guild, int Lv, string Sprite, Vector2 Offset)[] hubPlayers =
            [
                ("시온", "라일락 기사단", baseLv + 4, "sion.png", new Vector2(-120, -68)),
                ("루나", "별빛 수호대", baseLv + 2, "luna.png", new Vector2(130, 62)),
                ("카이", "자유의 여행자", Math.Max(1, baseLv), "kai.png", new Vector2(-80, 96)),
            ];
            foreach (var hp in hubPlayers)
            {
                var pos = _room.SafePoint(_room.Focus + hp.Offset);
                var adv = new MmoAdventurer2D { Name = $"Hub_{hp.Name}" };
                adv.Configure(hp.Name, hp.Guild, hp.Lv, hp.Sprite, pos, isAmbient: true);
                _entityContainer.AddChild(adv);
                _localMmoAvatars.Add(adv);
            }
        }
    }

    private void TogglePerfOverlay()
    {
        if (_perfOverlay is null)
        {
            var layer = new CanvasLayer { Layer = 40 };
            _perfOverlay = new Label
            {
                Name = "PerformanceReadout",
                Position = OathUi.Touch ? new Vector2(0, -36) : new Vector2(14, 6),
                Size = new Vector2(OathUi.Touch ? 0 : 1240, 24),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _perfOverlay.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 20 : 13);
            _perfOverlay.AddThemeConstantOverride("outline_size", 4);
            _perfOverlay.AddThemeColorOverride("font_color", new Color("7dff9c"));
            layer.AddChild(_perfOverlay);
            AddChild(layer);
            if (OathUi.Touch)
            {
                _perfOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
                _perfOverlay.OffsetTop = -38 - OathUi.Inset(_hud).Y;
                _perfOverlay.OffsetBottom = -OathUi.Inset(_hud).Y;
                _perfOverlay.HorizontalAlignment = HorizontalAlignment.Center;
            }
        }
        else _perfOverlay.Visible = !_perfOverlay.Visible;
        _desktop.ShowPerformanceState(_perfOverlay.Visible);
    }

    private void CycleTier()
    {
        if (_worldMenu.ChallengeUnderway) return;
        var tier = _endgame.CycleWorldTier();
        GameState.Instance!.SaveCampaignProgress();
        _hud.ShowSynergyBanner($"도전 난이도 · {tier.Name}", $"적 체력 ×{tier.HpMultiplier:0.##} · 보상 ×{tier.RewardMultiplier:0.##}");
    }

    private void CycleAccessory()
    {
        string name = _player.CycleAccessory();
        GameState.Instance!.SaveCampaignProgress();
        _hud.ShowSynergyBanner(name, "도전 메뉴에서 외형을 바꿀 수 있어요.");
    }

    private void PrepareChallenge(GameState gs, string title)
    {
        _inTrainingExpedition = false;
        _activeTraining = null;
        _currentStage = null;
        ClearActiveMonsters();
        _cameraRig.SetBossFocus(null);
        _hud.HideBossBar();
        _hud.ClearBanner();
        _worldMenu.ChallengeUnderway = _worldMenu.InChallenge = true;
        _player.Position = Vector2.Zero;
        _player.Velocity = Vector2.Zero;
        _cameraRig.ResetLimits();
        ApplyStageTerrain("castle", "#141824");
        gs.AdvanceWave(0, $"{title} · {_endgame.CurrentTier.Name}");
        RefreshCampaignHud();
    }

    private void StartInfiniteTowerFloor()
    {
        var gs = GameState.Instance;
        if (gs?.Catalog is null || _worldMenu.ChallengeUnderway) return;
        var plan = _endgame.BuildTowerFloor(gs.Catalog);
        PrepareChallenge(gs, $"무한의 서약 탑 {plan.Floor}층");
        _tower = plan;
        if (plan.BossKey is { } key && gs.Catalog.FindBoss(key) is { } boss)
            SpawnStoryBoss(boss, plan.RecommendedLevel);
        for (int i = 0; i < plan.Enemies.Count; i++)
        {
            float angle = (i / (float)Math.Max(1, plan.Enemies.Count)) * Mathf.Tau;
            Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 210f;
            SpawnEnemy(plan.Enemies[i], offset, plan.RecommendedLevel, isBossSummon: false);
        }
        _hud.ShowSynergyBanner(
            $"무한의 서약 탑 {plan.Floor}층 [{_endgame.CurrentTier.Name}]",
            plan.IsBossFloor ? "보스와 호위병을 모두 쓰러뜨리세요." : $"돌파 보상 · 경험치 {plan.ExpReward:N0} · {plan.GoldReward:N0} G");
    }

    private void StartBossRushEncounter()
    {
        var gs = GameState.Instance;
        if (gs?.Catalog is null || _worldMenu.ChallengeUnderway || _endgame.GetCurrentBossRushTarget(gs.Catalog) is not { } target) return;
        PrepareChallenge(gs, $"보스 러시 {_endgame.BossRushIndex + 1}/{gs.Catalog.Document.Bosses.Count}");
        _rush = target;
        SpawnStoryBoss(target, 12 + _endgame.BossRushIndex * 6);
        RefreshCampaignHud();
    }

    private void TryCompleteChallenge(GameState gs)
    {
        if (!_worldMenu.ChallengeUnderway || _activeStoryBoss != null || _aliveEnemies != 0) return;
        string title;
        int exp, gold;
        if (_tower is { } plan)
        {
            title = plan.Floor == 100 ? "무한의 서약 탑 완전 제패!" : $"서약의 탑 {plan.Floor}층 돌파!";
            (exp, gold) = (plan.ExpReward, plan.GoldReward);
            _endgame.CompleteTowerFloor();
        }
        else if (_rush is { } boss)
        {
            var tier = _endgame.CurrentTier;
            exp = (int)Math.Round(boss.Exp * tier.RewardMultiplier);
            gold = (int)Math.Round(boss.Gold * tier.RewardMultiplier);
            title = _endgame.CompleteBossRushStage(gs.Catalog) ? "보스 러시 완전 제패!" : $"보스 러시 {_endgame.BossRushIndex}연전 돌파!";
        }
        else return;
        _worldMenu.ChallengeUnderway = false;
        gs.Progression.GrantRewards(gs.Catalog!, exp, gold);
        gs.NotifyProgressionChanged();
        _player.HealBetweenWaves(_rush != null ? 0.65 : 0.5);
        gs.SaveCampaignProgress();
        _worldMenu.ChallengeResult = $"{title}   경험치 +{exp:N0} · {gold:N0} G";
        _hud.ShowSynergyBanner(title, $"경험치 +{exp:N0} · {gold:N0} G");
        RefreshCampaignHud();
        OpenRelicDraft();
    }
}
