using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Narrative;
using Sertz.Core.Progression;
using Sertz.Core.World;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;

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
        _hud.SetInteraction("");
        _camera.LimitLeft = _camera.LimitTop = -10000000;
        _camera.LimitRight = _camera.LimitBottom = 10000000;
        _camera.ForceUpdateScroll();
        _camera.ResetSmoothing();
        _camera.ForceUpdateScroll();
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
        _room.Setup(stage.Id, NameOf(stage.Prev), NameOf(stage.Next));
        _player.Position = returning ? _room.SafePoint(_room.Exit + Vector2.Left * 105) : _room.Start;
        _player.Velocity = Vector2.Zero;
        _player.ResetPhysicsInterpolation();
        _camera.LimitLeft = _camera.LimitTop = 0;
        _camera.LimitRight = (int)_room.Bounds.Size.X;
        _camera.LimitBottom = (int)_room.Bounds.Size.Y;
        _camera.ForceUpdateScroll();
        _camera.ResetSmoothing();
        _camera.ForceUpdateScroll();
        _room.Gate.Hide();
        if (_room.Sword != null) _room.Sword.Visible = !gs.Progression.HasSword;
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

    private void SaveRoom()
    {
        var gs = GameState.Instance!;
        gs.SaveCampaignProgress();
        gs.NotifyProgressionChanged();
        RefreshCampaignHud();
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
            if (id == "ending")
            {
                p.GrantRewards(gs.Catalog!, 40, 48);
                _hud.ShowSynergyBanner("수련 보고", "48 G · EXP 40");
            }
            SaveRoom();
        });
    }

    private string RoomObjective(GameState gs, bool cleared)
    {
        var p = gs.Progression;
        _lesson = LessonId(p);
        _guideTime = 0;
        _canLeave = cleared && _lesson == "";
        _room!.Gate.Visible = _canLeave;
        if (_lesson != "")
            return _lesson switch
            {
                "talk" => "WASD로 라일락에게 다가가 말을 거세요",
                "accept" => "레지스터에게 첫 의뢰를 받으세요",
                "mission" => "수련용 쥐를 처치하세요 · J 공격 / Space 회피",
                _ => "레지스터에게 돌아가 보고하세요"
            };
        if (_canLeave) return _room.Description;
        if (_room.Sword is { Visible: true } && p.CanDrawSword(gs.Catalog!)) return "펜던트의 빛을 따라 검을 뽑으세요";
        return _currentStage!.IsBoss ? "디오의 돌진을 피하고 빈틈을 노리세요" :
            gs.Progression.GetStageQuestStatuses(gs.Catalog!, p.CurrentStageId).First(q => !q.IsCompleted).Definition.Title;
    }

    private bool Near(Vector2 target, float range = 91) => _player.Position.DistanceSquaredTo(target) < range * range;

    private void Guide(float delta)
    {
        var map = _room!;
        bool atEntry = Near(map.Entrance, 78) && !string.IsNullOrEmpty(_currentStage?.Prev);
        bool teacher = _lesson is "accept" or "talk" or "ending";
        bool sword = map.Sword is { Visible: true };
        _hud.SetInteraction(atEntry ? "이전 구역" : teacher && Near(map.Npc, 112) ? "대화하기" :
            sword && Near(map.Focus) ? "검 뽑기" : _canLeave && Near(map.Exit) ? "다음 구역" : "길 확인");
        map.Marker.Visible = !_dialogue.Visible && (_canLeave || teacher || sword || _rat != null);
        if (!map.Marker.Visible) return;
        var target = teacher ? map.Npc : _rat?.Position ?? (sword ? map.Focus : map.Exit);
        _guideTime -= delta;
        if (_guideTime <= 0)
        {
            _waypoint = map.Waypoint(_player.Position, target);
            _guideTime = .10f;
        }
        var anchor = _player.Position + (_waypoint - _player.Position).LimitLength(180);
        float lift = anchor.DistanceTo(target) < 38 ? (teacher ? 120 : 96) : 20;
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
        if (map.Sword is { Visible: true } && Near(map.Focus) && gs.Progression.CanDrawSword(gs.Catalog!))
        {
            var sword = stage.Quests.Single(q => q.Id == "14-hw-sword");
            _dialogue.PlaySequence(PrologueLoader.ToDialogueLines(sword.Lines), () =>
            {
                if (!gs.Progression.DrawSword(gs.Catalog!)) return;
                map.Sword.Hide();
                SaveRoom();
            });
            return false;
        }
        if (_canLeave && Near(map.Exit)) return true;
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
            _hud.Visible = !_dialogue.Visible;
            _transitioning = false;
        }));
        tween.TweenProperty(_entityContainer, "modulate:a", 1.0, .18);
    }
}
