using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Narrative;
using Sertz.Core.Progression;
using Sertz.Core.World;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;
using Sertz.Godot.Ui;
using System.Linq;

namespace Sertz.Godot.World;

public partial class WorldController
{
    private StoryWorld? _room;
    private EnemyActor2D? _rat;
    private bool _transitioning;
    private float _guideTime;
    private Vector2 _waypoint;
    private string _lesson = "";
    private bool _canLeave;

    private void ResetRoom()
    {
        if (_room == null) return;
        _entityContainer.RemoveChild(_room);
        _room.QueueFree();
        _room = null;
        _rat = null;
        _lesson = "";
        _arenaFloor.Show();
        _player.SetNameplateVisible(true);
        _hud.SetInteraction("");
        _minimap?.Bind(null, null, "");
        if (_cameraRig is { IsActive: true })
        {
            _cameraRig.ResetLimits();
        }
        else
        {
            _camera.LimitLeft = _camera.LimitTop = -10000000;
            _camera.LimitRight = _camera.LimitBottom = 10000000;
            _camera.ForceUpdateScroll();
            _camera.ResetSmoothing();
            _camera.ForceUpdateScroll();
        }
    }

    private void PrepareRoom(GameState gs, StageDefinition stage, bool returning)
    {
        if (!StoryWorld.HasRoom(stage.Id))
        {
            ApplyStageTerrain(stage.Terrain, stage.BgColor);
            return;
        }

        _arenaFloor.Hide();
        _room = new StoryWorld { Name = "StoryWorld" };
        _entityContainer.AddChild(_room);
        string NameOf(string id) => gs.Catalog!.FindStage(id)?.Name ?? "";
        _room.Setup(stage.Id, NameOf(stage.Prev), stage.Id == StoryProgressionEngine.FinalStageId ? "여정의 끝" : NameOf(stage.Next));
        if (gs.HeardFlowers.Contains(stage.Id)) _room.MarkFlowerHeard();
        _player.Position = returning ? _room.SafePoint(_room.Exit + Vector2.Left * 105) : _room.Start;
        _player.Velocity = Vector2.Zero;
        _player.ResetPhysicsInterpolation();
        if (_cameraRig is { IsActive: true })
        {
            _cameraRig.SetLimits(0, 0, (int)_room.Bounds.Size.X, (int)_room.Bounds.Size.Y);
        }
        else
        {
            _camera.LimitLeft = _camera.LimitTop = 0;
            _camera.LimitRight = (int)_room.Bounds.Size.X;
            _camera.LimitBottom = (int)_room.Bounds.Size.Y;
            _camera.ForceUpdateScroll();
            _camera.ResetSmoothing();
            _camera.ForceUpdateScroll();
        }
        _room.Gate.Hide();
        if (_room.Sword != null) _room.Sword.Visible = !gs.Progression.HasSword;
        _minimap?.Bind(_room, _player, stage.Name);
    }

    // A player who has already left a lesson in an older save never has to repeat it.
    private static string LessonId(CharacterProgression p)
    {
        bool Seen(string id) => p.SeenCutscenes.Contains("lesson:" + id);
        if (p.CurrentStageId == StoryProgressionEngine.LilacStartId)
            return Seen("talk") || p.VisitedStages.Contains(CharacterProgression.TrainingGround) ? "" : "talk";
        if (p.CurrentStageId != CharacterProgression.TrainingGround || p.VisitedStages.Contains("lilacworld1x3")) return "";
        if (!Seen("accept")) return "accept";
        if (!Seen("mission")) return "mission";
        return Seen("ending") ? "" : "ending";
    }

    private StoryWorld.StoryNpc? PendingTalkNpc(GameState gs, StageDefinition stage)
    {
        if (_room == null) return null;
        var statuses = gs.Progression.GetStageQuestStatuses(gs.Catalog!, stage.Id);
        foreach (var npc in _room.Npcs)
        {
            if (npc.Kind != "talk" || string.IsNullOrEmpty(npc.QuestId)) continue;
            var status = statuses.FirstOrDefault(q => q.Definition.Id == npc.QuestId);
            if (status is not null && !status.IsCompleted) return npc;
        }
        return null;
    }

    private StoryWorld.StoryNpc? NearbyVillageNpc(StageDefinition stage)
    {
        if (_room == null || stage.VillageNpcs.Count == 0) return null;
        return _room.Npcs
            .Where(n => n.Kind == "village" && n.VillageNpcIndex >= 0 && n.VillageNpcIndex < stage.VillageNpcs.Count && Near(n.Position, 112))
            .MinBy(n => _player.Position.DistanceSquaredTo(n.Position));
    }

    private void SpawnRat()
    {
        _rat = _enemyScene.Instantiate<EnemyActor2D>();
        _rat.Configure(EnemyArchetype.Thought, 1, false);
        _rat.TrainingRat = true;
        _rat.Position = _room!.SafePoint(_room.Npc + new Vector2(225, 32));
        _rat.Defeated += _ =>
        {
            _rat = null;
            GameState.Instance!.Progression.MarkCutsceneSeen("lesson:mission");
            SaveRoom();
        };
        _entityContainer.AddChild(_rat);
    }

    private bool SaveRoom()
    {
        var gs = GameState.Instance!;
        bool saved = gs.SaveCampaignProgress();
        gs.NotifyProgressionChanged();
        RefreshCampaignHud();
        return saved;
    }

    private void TalkToTeacher(GameState gs)
    {
        var p = gs.Progression;
        PrologueStep Step(string id) => gs.Prologue!.Steps.Single(step => step.Id == id);
        if (_lesson == "accept")
        {
            var step = Step("accept");
            var lines = Step("training").Lines.Concat(step.Lines).ToList();
            bool accepted = false;
            _dialogue.PlaySequenceWithChoice(PrologueLoader.ToDialogueLines(lines), step.Choices,
                step.Prompt, lines.Count, id => accepted = id == "fieldreq_accept", () =>
                {
                    if (!accepted || !p.MarkCutsceneSeen("lesson:accept")) return;
                    SpawnRat();
                    SaveRoom();
                });
            return;
        }
        string id = _lesson;
        _dialogue.PlaySequence(PrologueLoader.ToDialogueLines(Step(id).Lines), () =>
        {
            if (!p.MarkCutsceneSeen("lesson:" + id)) return;
            if (id != "ending") { SaveRoom(); return; }
            // Grant once. A retry writes the same lesson marker and rewards, not the dialogue callback.
            p.GrantRewards(gs.Catalog!, 40, 48);
            void OfferRelic()
            {
                _hud.ShowSynergyBanner("수련 보고", "48 G · EXP 40");
                OpenRelicDraft(starter: true);
            }
            if (SaveRoom()) OfferRelic();
            else RetrySave(gs.SaveCampaignProgress, "수련 보상 48 G와 경험치 40을 저장하지 못했어요.", OfferRelic);
        });
    }

    private string RoomObjective(GameState gs, bool cleared)
    {
        var p = gs.Progression;
        _lesson = LessonId(p);
        _guideTime = 0;
        var talkNpc = _currentStage is not null ? PendingTalkNpc(gs, _currentStage) : null;
        _canLeave = cleared && _lesson == "" && talkNpc is null;
        _room!.Gate.Visible = _canLeave;
        if (_lesson != "")
            return _lesson switch
            {
                "talk" => "펜던트의 빛을 따라 라일락에게 다가가 말을 거세요",
                "accept" => "레지스터에게 첫 의뢰를 받으세요",
                "mission" => "공격을 길게 눌러 연격 · 붉은 전조 끝에 회피하면 검기 +25",
                _ => "레지스터에게 돌아가 보고하세요"
            };
        if (talkNpc is not null) return $"{talkNpc.Name}에게 다가가 이야기를 들으세요";
        if (_currentStage is not null && p.PendingInspection(_currentStage) is { } inspection) return inspection.Desc;
        if (_canLeave && p.CurrentStageId == StoryProgressionEngine.FinalStageId)
            return p.SeenCutscenes.Contains(StoryProgressionEngine.EndingMemory)
                ? "서약을 완수했어요. 지도에서 다시 갈 곳을 골라 보세요."
                : "빛나는 차원문에서 여정을 마무리하세요";
        if (_canLeave) return _room.Description;
        if (_room.Sword is { Visible: true } && p.CanDrawSword(gs.Catalog!)) return "펜던트의 빛을 따라 검을 뽑으세요";
        if (_currentStage!.IsBoss)
        {
            string bossName = gs.Catalog!.FindBoss(_currentStage.BossKey)?.Name ?? "보스";
            return $"{bossName}의 공격을 피하고 빈틈을 노리세요";
        }
        return gs.Progression.GetStageQuestStatuses(gs.Catalog!, p.CurrentStageId)
            .FirstOrDefault(q => !q.IsCompleted)?.Definition.Title ?? _room.Description;
    }

    private bool Near(Vector2 target, float range = 91) => _player.Position.DistanceSquaredTo(target) < range * range;

    private void Guide(float delta)
    {
        var map = _room!;
        var gs = GameState.Instance;
        var talkNpc = gs is not null && _currentStage is not null ? PendingTalkNpc(gs, _currentStage) : null;
        var villageNpc = _currentStage is not null ? NearbyVillageNpc(_currentStage) : null;
        bool atEntry = Near(map.Entrance, 78) && !string.IsNullOrEmpty(_currentStage?.Prev)
            && gs?.Progression.VisitedStages.Contains(_currentStage.Prev) == true;
        bool teacher = _lesson is "accept" or "talk" or "ending";
        bool sword = map.Sword is { Visible: true } && gs?.Progression.CanDrawSword(gs.Catalog!) == true;
        var inspection = _currentStage is null ? null : gs?.Progression.PendingInspection(_currentStage);
        bool nearNpc = (teacher && Near(map.Npc, 112))
            || (talkNpc is not null && Near(talkNpc.Position, 112))
            || villageNpc is not null;

        bool nearStar = map.SaveStarPos is Vector2 star && Near(star, 82);
        bool nearFlower = map.MemoryFlowerPos is Vector2 flower && Near(flower, 82);
        bool crowded = map.OverlapsCaption(_player.Position);
        _player.SetNameplateVisible(!crowded && (_currentStage?.IsBoss != true || _canLeave));
        string exitLabel = _currentStage?.Id != StoryProgressionEngine.FinalStageId ? "다음 구역" :
            gs?.Progression.SeenCutscenes.Contains(StoryProgressionEngine.EndingMemory) == true ? "에필로그 다시 보기" : "여정 마무리";
        var tracking = map.TrackedLandmark;
        string fallback = tracking is null ? "길 확인" : tracking == map.MemoryFlowerPos ? "꽃 안내 해제" : "별 안내 해제";
        _hud.SetInteraction(atEntry ? "이전 구역" : nearNpc ? "대화하기" :
            inspection != null && Near(map.Focus) ? $"{inspection.TargetLabel} 조사" :
            sword && Near(map.Focus) ? "검 뽑기" : _canLeave && Near(map.Exit) ? exitLabel :
            nearStar ? "기억의 별" : nearFlower ? "메아리 꽃" : fallback);
        map.Marker.Visible = !_dialogue.Visible && (tracking.HasValue ? !Near(tracking.Value, 82) :
            _canLeave || teacher || talkNpc is not null || sword || inspection != null || _rat != null);
        if (!map.Marker.Visible) return;
        var target = tracking ?? (teacher ? map.Npc : talkNpc?.Position ?? _rat?.Position ?? (sword || inspection != null ? map.Focus : map.Exit));
        _guideTime -= delta;
        if (_guideTime <= 0)
        {
            map.Marker.SelfModulate = tracking is null ? Colors.White : tracking == map.MemoryFlowerPos ? new Color("8ceaff") : new Color("ffe177");
            _waypoint = map.Waypoint(_player.Position, target);
            _guideTime = .10f;
        }
        var anchor = _player.Position + (_waypoint - _player.Position).LimitLength(180);
        float lift = anchor.DistanceTo(target) < 38 ? (tracking.HasValue ? 68 : teacher || talkNpc is not null ? 120 : 96) : 20;
        map.Marker.Position = anchor + Vector2.Up * (lift + 4 * Mathf.Sin(Time.GetTicksMsec() * .005f));
    }

    private bool AtExit(GameState gs, StageDefinition stage)
    {
        var map = _room!;
        if (Near(map.Entrance, 78) && !string.IsNullOrEmpty(stage.Prev) && gs.Progression.VisitedStages.Contains(stage.Prev))
        {
            CrossGate(stage.Prev, true);
            return false;
        }
        if (_lesson is "talk" or "accept" or "ending" && Near(map.Npc, 112))
        {
            TalkToTeacher(gs);
            return false;
        }
        var talkNpc = PendingTalkNpc(gs, stage);
        if (talkNpc is not null && Near(talkNpc.Position, 112))
        {
            var quest = stage.Quests.FirstOrDefault(q => q.Id == talkNpc.QuestId);
            if (quest is not null && quest.Lines.Count > 0)
            {
                PlayStageLines(stage, quest.Lines, () =>
                {
                    gs.Progression.RecordDialogueCompleted(gs.Catalog!, stage.Id);
                    SaveRoom();
                });
            }
            else
            {
                gs.Progression.RecordDialogueCompleted(gs.Catalog!, stage.Id);
                SaveRoom();
            }
            return false;
        }
        var villageNpc = NearbyVillageNpc(stage);
        if (villageNpc is not null)
        {
            var npcDef = stage.VillageNpcs[villageNpc.VillageNpcIndex];
            _dialogue.PlaySequence(PrologueLoader.ToDialogueLines(npcDef.Lines), () => { });
            return false;
        }
        if (Near(map.Focus) && gs.Progression.PendingInspection(stage) is { } inspection)
        {
            PlayStageLines(stage, inspection.Lines, () =>
            {
                if (gs.Progression.Inspect(gs.Catalog!, stage)) SaveRoom();
            });
            return false;
        }
        if (map.Sword is { Visible: true } && Near(map.Focus) && gs.Progression.CanDrawSword(gs.Catalog!))
        {
            var sword = stage.Quests.Single(q => q.Id == "14-hw-sword");
            _dialogue.PlaySequence(PrologueLoader.ToDialogueLines(sword.Lines), () =>
            {
                if (!gs.Progression.DrawSword(gs.Catalog!)) return;
                map.Sword.Hide();
                AudioManager.Instance?.PlaySaveStarChime();
                _hud.ShowSynergyBanner("고대검의 반격을 배웠습니다", $"저스트 회피로 {FinisherName} 대기시간 초기화 · 검기 +40");
                SaveRoom();
            });
            return false;
        }
        if (_canLeave && Near(map.Exit))
        {
            if (stage.Id == StoryProgressionEngine.FinalStageId)
            {
                if (gs.Progression.MarkCutsceneSeen(StoryProgressionEngine.EndingMemory)) SaveRoom();
                _worldMenu.Open(WorldMenuOverlay.MenuTab.Ending);
                return false;
            }
            var reachStatus = gs.Progression.GetStageQuestStatuses(gs.Catalog!, stage.Id)
                .FirstOrDefault(q => q.Definition.Type == "reach" && !q.IsCompleted && q.Definition.Lines.Count > 0);
            if (reachStatus is not null)
            {
                PlayStageLines(stage, reachStatus.Definition.Lines, () =>
                {
                    gs.Progression.RecordDialogueCompleted(gs.Catalog!, stage.Id);
                    SaveRoom();
                    if (!string.IsNullOrEmpty(stage.Next)) CrossGate(stage.Next, false);
                });
                return false;
            }
            return true;
        }
        if (map.SaveStarPos is Vector2 starPos && Near(starPos, 82))
        {
            if (map.TrackedLandmark == starPos) map.TrackedLandmark = null;
            AudioManager.Instance?.PlaySaveStarChime();
            _player.FullRestore();
            bool firstVisit = gs.DiscoveredStars.Add(stage.Id);
            bool saved = SaveRoom();
            void Feedback() => _hud.ShowSynergyBanner("기억의 별", saved ? "체력과 검기 회복 · 저장 완료" : "회복했지만 저장하지 못했어요. 별을 다시 눌러 주세요.");
            if (firstVisit)
            {
                Vector2? direction = gs.HeardFlowers.Contains(stage.Id) ? null : map.MemoryFlowerPos - starPos;
                _dialogue.PlaySequence(StoryAtmosphere.BuildSaveStarLines(stage, saved, direction), Feedback);
            }
            else Feedback();
            return false;
        }
        if (map.MemoryFlowerPos is Vector2 flowerPos && Near(flowerPos, 82))
        {
            if (map.TrackedLandmark == flowerPos) map.TrackedLandmark = null;
            bool found = gs.HeardFlowers.Add(stage.Id);
            if (found || SaveManager.Instance?.LastWriteFailed == true) gs.SaveCampaignProgress();
            map.MarkFlowerHeard();
            _guideTime = 0;
            string echo = MemoryEchoes.Text(stage, gs.Progression.StoryChoices.GetValueOrDefault("haruWho"));
            _dialogue.PlaySequence([new DialogueLine("메아리 꽃", "", echo)], () =>
            {
                if (found && SaveManager.Instance?.LastWriteFailed == false)
                    _hud.ShowSynergyBanner($"메아리 꽃  {gs.HeardFlowers.Count}/{gs.Catalog!.Document.Stages.Count}", "기억에서 꽃의 이야기를 다시 읽을 수 있어요.");
            });
            return false;
        }
        if (map.TrackedLandmark.HasValue)
        {
            map.TrackedLandmark = null;
            _guideTime = 0;
            return false;
        }
        _hud.ShowSynergyBanner(stage.Name, RoomObjective(gs, gs.Progression.AreCombatQuestsCleared(gs.Catalog!, stage.Id)));
        return false;
    }

    private void CrossGate(string destination, bool returning)
    {
        if (_room == null)
        {
            LoadCampaignStage(destination);
            return;
        }
        _transitioning = true;
        _hud.Hide();
        _entityContainer.ProcessMode = ProcessModeEnum.Disabled;
        var tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
        tween.TweenProperty(_entityContainer, "modulate:a", 0.0, .13);
        tween.TweenCallback(Callable.From(() =>
        {
            LoadCampaignStage(destination, returning: returning);
            _entityContainer.ProcessMode = ProcessModeEnum.Inherit;
            // Dialogue visibility now belongs to the whole HUD layer, independently of this transition.
            _hud.Show();
            _transitioning = false;
        }));
        tween.TweenProperty(_entityContainer, "modulate:a", 1.0, .18);
    }
}
