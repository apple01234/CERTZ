#if DEBUG
using Godot;
using Sertz.Core.Combat;
using Sertz.Core.World;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;
using Sertz.Godot.World;

// Run with --fixed-fps 60. Sweep the real collision shapes along the in-game guide's
// waypoints. No teleporting between objectives or substituting tile connectivity for physics.
public partial class WorldRoute : Node2D
{
    private HaruPlayer2D _hero = null!;
    private string _stage = "";
    private int _goals, _npcs, _stars, _bosses;

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public override async void _Ready()
    {
        try
        {
            Require(OS.GetUserDataDir().StartsWith("/tmp/sertz-route-", StringComparison.Ordinal)
                && !SaveManager.Instance!.HasExistingSave(), "Use a fresh sertz-route-* profile");
            GD.Seed(221);
            var catalog = GameState.Instance!.Catalog!;
            _hero = GD.Load<PackedScene>("res://scenes/Player.tscn").Instantiate<HaruPlayer2D>();
            AddChild(_hero);
            _hero.SetPhysicsProcess(false);
            foreach (var stage in catalog.Document.Stages)
            {
                _stage = stage.Id;
                var map = new StoryWorld { Name = "StoryWorld" };
                AddChild(map);
                map.Setup(stage.Id, stage.Prev, stage.Next);
                _hero.Position = map.Entrance;
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

                Walk(map, map.Start, "spawn");
                foreach (var quest in stage.Quests.Where(q => q.Type == "talk" && !stage.IsVillage))
                    Require(map.Npcs.Any(n => n.QuestId == quest.Id), $"Missing speaker for {quest.Id}");
                foreach (var npc in map.Npcs)
                {
                    Walk(map, npc.Position, npc.Id);
                    _npcs++;
                }
                Walk(map, map.Focus, "focus");
                if (map.SaveStarPos is Vector2 star)
                {
                    Walk(map, star, "save star");
                    _stars++;
                }
                Walk(map, map.MemoryFlowerPos ?? throw new InvalidOperationException("No flower"), "flower");
                Walk(map, map.Exit, "exit");
                Walk(map, map.Entrance, "return");
                if (stage.IsBoss)
                {
                    foreach (var test in Enum.GetValues<Opening>()) await CheckBoss(map, stage, catalog, test);
                    _bosses++;
                    GD.Print($"COURT_OK {stage.Id} {stage.BossKey} hit, dodge, wall");
                }
                map.QueueFree();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            Require(catalog.Document.Stages.Count == 116 && _bosses == 14, "Unexpected world coverage");
            AudioManager.Instance!.StopAll();
            await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
            GD.Print($"SERTZ_WORLD_OK rooms=116 flowers=116 npcs={_npcs} stars={_stars} goals={_goals} courts={_bosses}");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PushError($"WorldRoute {_stage}: {ex}");
            GetTree().Quit(1);
        }
    }

    private void Walk(StoryWorld map, Vector2 target, string name)
    {
        for (int i = 0; i < map.OpenMask.Length && _hero.Position.DistanceTo(target) > 1; i++)
        {
            var step = map.Waypoint(_hero.Position, target) - _hero.Position;
            Require(step.Length() > .01f, $"Stalled before {name} at {_hero.Position}, goal {target}");
            var collision = _hero.MoveAndCollide(step);
            Require(collision is null, $"Wall before {name} at {_hero.Position}, goal {target}");
        }
        Require(_hero.Position.DistanceTo(target) <= 1, $"Unreachable {name} at {target}");
        _goals++;
    }

    private enum Opening { Hit, Evade, Wall }

    private async Task CheckBoss(StoryWorld map, StageDefinition stage, WorldCatalog catalog, Opening test)
    {
        // Hit trials freeze the actor at impact. Resolve that stagger before the next trial:
        // otherwise knockback alone can leave a warning and masquerade as a successful dash.
        _hero.SetPhysicsProcess(true);
        for (int frame = 0; frame < 65 && (_hero.Combat.Phase != CombatPhase.Idle || _hero.Combat.DashCooldownTimerMs > 0); frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        _hero.SetPhysicsProcess(false);
        Require(_hero.Combat.Phase == CombatPhase.Idle && !_hero.Combat.IsInvulnerable, "Previous trial still active");
        _hero.Position = map.Start;
        _hero.Velocity = Vector2.Zero;
        _hero.FullRestore();
        CharacterBody2D boss;
        if (stage.BossKey == "dio")
            boss = GD.Load<PackedScene>("res://scenes/BossDio.tscn").Instantiate<BossDio2D>();
        else
        {
            var actor = new StoryBoss2D();
            actor.Configure(catalog.FindBoss(stage.BossKey)!, stage.EntranceLevel);
            boss = actor;
        }
        boss.Position = map.SafePoint(map.Focus);
        AddChild(boss);
        var warning = boss.GetChildren().OfType<TelegraphRing2D>().Single();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        for (int frame = 0; frame < 900 && !warning.Visible; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Require(warning.Visible && CombatPath.Clear(boss, _hero.Position), $"Isolated boss at {boss.Position}");
        var origin = warning.GlobalPosition;
        Require(warning.Covers(_hero.Position - origin), "Opening warning missed stationary target");
        int hp = _hero.CurrentHp + _hero.Shield;
        StaticBody2D? wall = null;
        if (test == Opening.Wall)
        {
            // Introduce cover after lock-on so a blocked pursuit cannot prevent the cast.
            wall = new StaticBody2D
            {
                Position = boss.Position.Lerp(_hero.Position, .5f), CollisionLayer = 1,
                Rotation = boss.Position.DirectionTo(_hero.Position).Angle(),
            };
            wall.AddChild(new CollisionShape2D { Shape = new RectangleShape2D { Size = new(12, 600) } });
            AddChild(wall);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Require(!CombatPath.Clear(boss, _hero.Position), "Cover did not intercept line of sight");
        }
        if (test == Opening.Evade)
        {
            float dash = _hero.DashSpeed * ActionCombatController.DashDurationMs / 1000f;
            var escape = Enumerable.Range(0, 16).Select(i => Vector2.Right.Rotated(i * Mathf.Tau / 16))
                .FirstOrDefault(dir => !_hero.TestMove(_hero.GlobalTransform, dir * dash)
                    && !warning.Covers(_hero.Position + dir * dash - origin));
            Require(escape != Vector2.Zero, "No dodge lane");
            string x = escape.X < 0 ? "move_left" : "move_right";
            string y = escape.Y < 0 ? "move_up" : "move_down";
            _hero.SetPhysicsProcess(true);
            Input.ActionPress(x, Mathf.Abs(escape.X));
            Input.ActionPress(y, Mathf.Abs(escape.Y));
            Input.ActionPress("dash");
            // Match the two-frame tap used by CombatRoute when physics is re-enabled.
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Input.ActionRelease("dash");
            Input.ActionRelease(x);
            Input.ActionRelease(y);
            Require(_hero.Combat.Phase == CombatPhase.Dashing,
                $"Dodge input left {_hero.Combat.Phase} cooldown={_hero.Combat.DashCooldownTimerMs} hitstop={_hero.Combat.HitstopTimerMs}");
            for (int i = 0; i < 14; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Require(!warning.Covers(_hero.Position - origin), $"Dodge still in warning at {_hero.Position}");
        }
        for (int frame = 0; frame < 120 && warning.Visible; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Require(!warning.Visible, "Attack never resolved");
        boss.SetPhysicsProcess(false);
        // Wait for any volley, but no second cast.
        for (int frame = 0; frame < 100 && GetChildren().OfType<Projectile2D>().Any(); frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        bool hit = _hero.CurrentHp + _hero.Shield < hp;
        Require(hit == (test == Opening.Hit), $"Unexpected damage result for {test}");
        _hero.SetPhysicsProcess(false);
        wall?.QueueFree();
        boss.QueueFree();
        foreach (var projectile in GetChildren().OfType<Projectile2D>()) projectile.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}
#endif
