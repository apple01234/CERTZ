#if DEBUG
using Godot;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;
using Sertz.Godot.World;
using System;
using System.Linq;

// Integration test. Run with a temporary Linux profile or a uniquely named test project copy.
public partial class StoryRoute : Node
{
    private WorldController _world = null!;
    private HaruPlayer2D _hero = null!;
    private int _tick;
    private string _last = "";
    private bool _declined, _returned;
    private int _beforeReward = -1;
    private long _beforeExp;
    private int _beforeLevel;
    private bool _rewardRetried;
    private bool _relicRetried;
    private readonly string[] _actions = ["move_left", "move_right", "move_up", "move_down", "attack", "skill_1", "skill_2", "skill_3"];

    public override void _Ready()
    {
        var profile = OS.GetUserDataDir();
        bool isolated = profile.StartsWith("/tmp/sertz-route-", StringComparison.Ordinal)
            || System.IO.Path.GetFileName(profile).StartsWith("sertz-route-", StringComparison.Ordinal);
        if (!isolated || SaveManager.Instance!.HasExistingSave()
            || Godot.FileAccess.FileExists(SaveManager.BackupPath))
        {
            GD.PushError("Use a fresh sertz-route-* test profile");
            GetTree().Quit(1);
            return;
        }
        GD.Seed(221);
        ProcessMode = ProcessModeEnum.Always;
        GameState.Instance!.StartNewCampaign();
        _world = GD.Load<PackedScene>("res://scenes/World.tscn").Instantiate<WorldController>();
        _world.ProcessMode = ProcessModeEnum.Pausable;
        AddChild(_world);
        _hero = _world.GetNode<HaruPlayer2D>("Entities/Player");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_world == null) return;
        foreach (var key in _actions) Input.ActionRelease(key);
        var p = GameState.Instance!.Progression;
        if (++_tick > 36000 || p.CurrentStageId == "village")
        {
            GD.PushError($"Route failed at {p.CurrentStageId} {_hero.Position}");
            GetTree().Quit(1);
            return;
        }
        if (GetTree().Paused)
        {
            if (_tick % 6 != 0) return;
            // Block only the training report in an isolated profile. Repeated retries must never pay twice.
            if (!_rewardRetried && p.CurrentStageId == "lilacworld1x2" && p.SeenCutscenes.Contains("lesson:mission"))
            {
                string blocker = ProjectSettings.GlobalizePath(SaveManager.SavePath) + ".tmp";
                if (_beforeReward == -1 && !p.SeenCutscenes.Contains("lesson:ending"))
                {
                    _beforeReward = p.Gold;
                    _beforeExp = p.Exp;
                    _beforeLevel = p.Level;
                    System.IO.Directory.CreateDirectory(blocker);
                }
                if (p.SeenCutscenes.Contains("lesson:ending"))
                {
                    var retry = _world.GetNodeOrNull<ConfirmationDialog>("RetrySave");
                    var draft = _world.GetNode<Control>("OverlayLayer/RelicDraftOverlay");
                    if (retry == null || draft.Visible || !SaveManager.Instance!.LastWriteFailed)
                    {
                        GD.PushError("Training continued before the failed reward save was handled");
                        GetTree().Quit(1);
                        return;
                    }
                    retry.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
                    System.IO.Directory.Delete(blocker);
                    retry.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
                    var saved = SaveManager.Instance.LoadOrCreate();
                    long gained = saved.Exp - _beforeExp;
                    for (int level = _beforeLevel; level < saved.Level; level++)
                        gained += GameState.Instance!.Catalog!.ExpRequiredForLevel(level);
                    _rewardRetried = draft.Visible && p.Gold == _beforeReward + 48 && saved.Gold == p.Gold &&
                        saved.Exp == p.Exp && saved.Level == p.Level && gained == 40 && saved.SeenCutscenes.Contains("lesson:ending");
                    if (!_rewardRetried) { GD.PushError("Training reward lost or duplicated"); GetTree().Quit(1); }
                    else GD.Print("SERTZ_REWARD_RETRY_OK");
                    return;
                }
            }
            var buttons = _world.GetNode("OverlayLayer").FindChildren("*", "Button", true, false)
                .Cast<Button>().Where(b => b.IsVisibleInTree()).ToList();
            if (buttons.Count > 0)
            {
                var button = buttons.FirstOrDefault(b => b.Name == "EquipReward" && !b.Disabled)
                    ?? buttons.FirstOrDefault(b => b.Name == "KeepReward" && !b.Disabled) ?? buttons[0];
                if (!_world.GetNode<Control>("OverlayLayer/RelicDraftOverlay").Visible)
                {
                    if (buttons.Count == 3 && p.CurrentStageId == "lilacworld1x1") button = buttons[2];
                    if (buttons.Count == 2 && !_declined) { button = buttons[1]; _declined = true; }
                }
                if (_rewardRetried && !_relicRetried && (button.Name == "EquipReward" || button.Name == "KeepReward"))
                {
                    string blocker = ProjectSettings.GlobalizePath(SaveManager.SavePath) + ".tmp";
                    var manager = SaveManager.Instance!;
                    var checkpoint = manager.CurrentSave;
                    System.IO.Directory.CreateDirectory(blocker);
                    button.EmitSignal(BaseButton.SignalName.Pressed);
                    var retry = _world.GetNode<ConfirmationDialog>("RetrySave");
                    retry.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
                    bool blocked = GetTree().Paused && manager.LastWriteFailed && manager.CurrentSave == checkpoint;
                    System.IO.Directory.Delete(blocker);
                    retry.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
                    var saved = manager.LoadOrCreate();
                    _relicRetried = blocked && !GetTree().Paused && saved.Gold == checkpoint.Gold && saved.Exp == checkpoint.Exp &&
                        saved.UnlockedRelicIds.Count == checkpoint.UnlockedRelicIds.Count + 1 &&
                        GameState.Instance!.UnlockedRelicIds.SetEquals(saved.UnlockedRelicIds);
                    if (!_relicRetried) { GD.PushError("Lost starter relic on retry"); GetTree().Quit(1); }
                    else GD.Print("SERTZ_RELIC_RETRY_OK");
                }
                else button.EmitSignal(BaseButton.SignalName.Pressed);
            }
            return;
        }
        if (_hero.GetParent<Node2D>().ProcessMode == ProcessModeEnum.Disabled) return;
        var map = _world.GetNodeOrNull<StoryWorld>("Entities/StoryWorld");
        if (map == null) return;
        if (_last != p.CurrentStageId || _tick % 1200 == 0)
        {
            GD.Print($"Route {_tick} {p.CurrentStageId} {_hero.Position} HP {_hero.CurrentHp} Lv.{p.Level}");
            _last = p.CurrentStageId;
        }
        var enemy = GetTree().GetNodesInGroup("enemies").OfType<IDamageableActor>().Where(e => e.IsAlive)
            .MinBy(e => e.ActorPosition.DistanceSquaredTo(_hero.Position));
        Vector2 target = enemy?.ActorPosition ?? (map.Gate.Visible ? map.Exit :
            map.Sword is { Visible: true } ? map.Focus : map.Npc);
        if (p.CurrentStageId == "lilacworld1x2" && !_returned)
            target = map.Entrance;
        if (p.CurrentStageId == "lilacworld1x1" && p.VisitedStages.Contains("lilacworld1x2")) _returned = true;
        float dist = _hero.Position.DistanceTo(target);
        if (enemy != null && dist < 88)
        {
            if (_tick % 8 == 0) Input.ActionPress("attack");
            if (_tick % 90 == 35) Input.ActionPress("skill_1");
            if (_tick % 90 == 55) Input.ActionPress("skill_2");
            if (_tick % 90 == 75) Input.ActionPress("skill_3");
            if (_hero.CurrentHp < _hero.MaxHp / 2 && _tick % 30 == 0) Press(Key.C);
        }
        if (dist < 64)
        {
            if (enemy == null && _tick % 6 == 0)
            {
                if (p.CurrentStageId == "lilacworld3x5" && map.Gate.Visible)
                {
                    var save = SaveManager.Instance!.LoadOrCreate();
                    bool ok = _rewardRetried && _relicRetried && _declined && _returned && save.StoryChoices["haruWho"] == "save"
                        && save.CurrentStageId == p.CurrentStageId && save.SeenCutscenes.Contains("lesson:ending")
                        && save.DefeatedBossKeys.Contains("dio") && p.HasSword
                        && save.VisitedStages.Contains("lilacworld3v")
                        && save.CompletedQuestKeys.Contains("lilacworld3x3:33-hw5");
                    ok &= save.EquippedRelicIds is { Count: > 0 and <= 3 }
                        && save.UnlockedRelicIds.Contains("oath_serrated_ancient_edge");
                    GD.Print($"Story rewards • {save.UnlockedRelicIds.Count} unlocked, {save.EquippedRelicIds?.Count} equipped");
                    GD.Print($"Story route {(ok ? "PASS" : "FAIL")} at {_tick} ticks");
                    Finish(ok);
                }
                else Press(Key.G);
            }
            return;
        }
        Vector2 dir = _hero.Position.DirectionTo(map.Waypoint(_hero.Position, target));
        Input.ActionPress(dir.X < 0 ? "move_left" : "move_right", Math.Abs(dir.X));
        Input.ActionPress(dir.Y < 0 ? "move_up" : "move_down", Math.Abs(dir.Y));
    }

    private async void Finish(bool ok)
    {
        SetPhysicsProcess(false);
        _world.ProcessMode = ProcessModeEnum.Disabled;
        AudioManager.Instance!.StopAll();
        // Let the audio mixer release its playbacks before destroying the SceneTree.
        ulong stop = Time.GetTicksMsec() + 150;
        while (Time.GetTicksMsec() < stop)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetTree().Quit(ok ? 0 : 1);
    }

    private void Press(Key key) => _world._UnhandledInput(new InputEventKey { Keycode = key, Pressed = true });
}
#endif
