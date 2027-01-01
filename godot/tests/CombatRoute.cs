#if DEBUG
using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Combat;
using Sertz.Core.Narrative;
using Sertz.Core.Relics;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;
using Sertz.Godot.World;

// Exercise the real player, collision checks and hit callbacks in a fresh test copy.
// Stationary targets make splash radius, wall occlusion and repeat hits observable.
public partial class CombatRoute : Node2D
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public override async void _Ready()
    {
        var profile = OS.GetUserDataDir();
        if (!(profile.StartsWith("/tmp/sertz-route-", StringComparison.Ordinal)
              || System.IO.Path.GetFileName(profile).StartsWith("sertz-route-", StringComparison.Ordinal))
            || SaveManager.Instance!.HasExistingSave() || Godot.FileAccess.FileExists(SaveManager.BackupPath))
        {
            GD.PushError("Use a fresh sertz-route-* test profile");
            GetTree().Quit(1);
            return;
        }

        try
        {
            GD.Seed(221);
            var gs = GameState.Instance!;
            gs.StartNewCampaign();
            await FamilyRoutes(gs);
            GD.Seed(221);
            var hero = GD.Load<PackedScene>("res://scenes/Player.tscn").Instantiate<HaruPlayer2D>();
            AddChild(hero);
            var prefab = GD.Load<PackedScene>("res://scenes/Enemy.tscn");
            EnemyActor2D Target(int x, int y)
            {
                var enemy = prefab.Instantiate<EnemyActor2D>();
                enemy.Configure(EnemyArchetype.CursedWarden, 150);
                enemy.Position = new(x, y);
                AddChild(enemy);
                enemy.ProcessMode = ProcessModeEnum.Disabled;
                return enemy;
            }

            var a = Target(75, -35);
            var b = Target(75, 35);
            var outside = Target(200, 0);
            var blocked = Target(75, 200);
            var far = Target(450, 0);
            var wall = new StaticBody2D { Position = new Vector2(75, 125), CollisionLayer = 1 };
            wall.AddChild(new CollisionShape2D { Shape = new RectangleShape2D { Size = new Vector2(220, 18) } });
            AddChild(wall);
            int hits = 0;
            hero.HitLanded += (_, _) => hits++;
            await Frames(3);
            await Tap("skill_4");
            Require(hits == 0 && hero.Combat.Phase == CombatPhase.Idle, "Failed cast locked input");
            await Tap("skill_1");
            Require(hits == 2 && hero.Swordsmanship.SwordAura == 18, "Unexpected Q cost or hit count");
            Require(a.CurrentStatuses.Any(s => s.Key == StatusKey.Bleed) &&
                    b.CurrentStatuses.Any(s => s.Key == StatusKey.Bleed), "Secondary target missed bleed");
            await Frames(16);
            await Tap("skill_2");
            Require(hits == 4 && hero.Swordsmanship.SwordAura == 3, "E cost per target");
            await Frames(16);
            Require(hero.TryUseAuraPotion(), "Could not restore aura");
            await Tap("skill_3");
            Require(hits == 7 && hero.Swordsmanship.SwordAura == 18, "Expected two direct hits and one echo");
            Require(a.CurrentStatuses.Single().Key == StatusKey.Stun &&
                    b.CurrentStatuses.Single().Key == StatusKey.Stun, "Detonation lost status");
            Require(outside.CurrentHp < outside.MaxHp && blocked.CurrentHp == blocked.MaxHp &&
                    far.CurrentHp == far.MaxHp, "Chain range or wall");
            GD.Print($"Q/E/R • {hits} hits, one echo, wall and distant warden untouched");
            await Frames(20);

            var pendant = RelicCatalog.FindById("oath_starlight_pendant_echo")!;
            gs.ClaimRelic(pendant, true);
            await Tap("dash");
            hero.ReceiveThreat(40, Vector2.Zero);
            hero.ReceiveThreat(40, Vector2.Zero);
            Require(hero.Shield == 28 && hero.Combat.IsCounterEmpowered, "Single reward per dodge");
            var glass = RelicCatalog.FindById("resonant_glass_vow")!;
            gs.ClaimRelic(glass, true);
            int reducedHp = hero.CurrentHp;
            Require(gs.ToggleRelic(glass) && hero.CurrentHp == reducedHp, "Unequipping healed player");
            gs.SaveCampaignProgress();
            using (var broken = Godot.FileAccess.Open(SaveManager.SavePath, Godot.FileAccess.ModeFlags.Write))
                broken.StoreString("[]");
            string validBackup = Godot.FileAccess.GetFileAsString(SaveManager.BackupPath);
            gs.SaveCampaignProgress();
            Require(Godot.FileAccess.GetFileAsString(SaveManager.BackupPath) == validBackup,
                "Bad primary replaced a valid backup");
            Require(!Godot.FileAccess.FileExists(SaveManager.SavePath + ".tmp") &&
                    !Godot.FileAccess.FileExists(SaveManager.BackupPath + ".tmp"), "Stale staging file");
            using (var broken = Godot.FileAccess.Open(SaveManager.SavePath, Godot.FileAccess.ModeFlags.Write))
                broken.StoreString("[]");
            var restored = SaveManager.Instance.LoadOrCreate();
            Require(restored.EquippedRelicIds!.SequenceEqual(new[] { pendant.Id }) &&
                    restored.UnlockedRelicIds.Contains(glass.Id), "Backup recovery failed");
            gs.ContinueCampaign();
            Require(gs.EquippedRelics.Count == 1 && gs.UnlockedRelicIds.Count == 2, "Collection mismatch");
            await Frames(55);
            var caster = new Node2D { Position = new Vector2(-500, -500) };
            AddChild(caster);
            hero.Position = caster.Position + Vector2.Right * 46;
            await Frames(3);
            int before = hero.CurrentHp + hero.Shield;
            int single = DamageModel.IncomingDamage(41, gs.GetEffectiveCombatStats().Defense, gs.BuildProfile.IncomingDamageTakenMultiplier);
            Projectile2D.FireFan(caster, Vector2.Right, 2, 350, 41, Colors.Purple, 480f);
            Projectile2D.FireFan(caster, Vector2.Right, 1, 290, 41, Colors.Green, 480f);
            await Frames(16);
            Require(before - hero.CurrentHp - hero.Shield == 2 * single,
                "A single fan hit repeatedly, or one volley masked a separate attack");
            // At x=320 a center ray can graze the player's feet, but the next ray
            // leaves a viable gap. Check both against the actual physics bodies.
            var warning = new TelegraphRing2D();
            caster.AddChild(warning);
            warning.UpdateTelegraph(TelegraphShape.ProjectileFan, .5, 115, Vector2.Right, length: 480);
            hero.SetPhysicsProcess(false);
            foreach (var (y, hit) in new[] { (20, true), (35, false) })
            {
                hero.Position = caster.Position + new Vector2(320, y);
                await Frames(2);
                Require(warning.Covers(hero.Position - caster.Position) == hit, $"Wrong fan warning at {y}");
                before = hero.CurrentHp + hero.Shield;
                var volley = Projectile2D.FireFan(caster, Vector2.Right, 1, 350, 41, Colors.Purple, 480);
                await Frames(60); // The front has passed the player but not the 480px limit.
                Require(volley.Resolved == hit, $"Incorrect flight state after passing the player at {y}");
                await Frames(30);
                Require(volley.Resolved, "Expired rays still hold the boss's counter window closed");
                Require(before - hero.CurrentHp - hero.Shield == (hit ? single : 0), $"Fan disagrees with warning at {y}");
            }
            warning.QueueFree();
            hero.SetPhysicsProcess(true);
            await Frames(20);
            GD.Print("SERTZ_FAN_OK • body graze and safe gap");
            // Outrun the original cast. Including the two body radii, no ray may hit here.
            before = hero.CurrentHp + hero.Shield;
            foreach (float range in new[] { (float)BossDioAi.Patterns[DioPatternId.ThoughtWave].RangePx,
                         StoryBossAi.Length(StoryBossPattern.Wall) })
            {
                hero.Position = caster.Position + Vector2.Right * (range + 45);
                Projectile2D.FireFan(caster, Vector2.Right, 2, 350, 41, Colors.Purple, range);
                await Frames(100);
                Require(!GetChildren().OfType<Projectile2D>().Any() && hero.CurrentHp + hero.Shield == before,
                    $"Volley travelled beyond the {range}px warning");
            }
            wall.Position = caster.Position + Vector2.Right * 80;
            wall.Rotation = Mathf.Pi / 2;
            hero.Position = caster.Position + Vector2.Right * 145;
            await Frames(2);
            var blockedVolley = Projectile2D.FireFan(caster, Vector2.Right, 2, 350, 41, Colors.Purple, 480f);
            await Frames(35);
            Require(blockedVolley.Resolved && !GetChildren().OfType<Projectile2D>().Any() && hero.CurrentHp + hero.Shield == before,
                "Volley crossed a physical wall or failed to resolve");
            CheckFlashSettings();
            GD.Print("SERTZ_RANGE_OK 380/480, wall and pulse reset");
            GD.Print("VOLLEY_PASS • simultaneous five- and three-ray volleys, one damage event each");
            // Fixed-fps playback runs much faster than the mixer. Release the actors and their
            // state charts before draining the sound pool, while the SceneTree can still process frees.
            foreach (var node in GetChildren()) node.QueueFree();
            await Frames(3);
            AudioManager.Instance!.StopAll();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            ulong end = Time.GetTicksMsec() + 300;
            while (Time.GetTicksMsec() < end) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print("COMBAT_PASS • five families, ranged targets, perfect dodge, no free healing, backup recovery");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            GetTree().Quit(1);
        }
    }

    private static void CheckFlashSettings()
    {
        var rig = PostProcessingRig.Instance!;
        var settings = AccessibilitySettings.Instance!;
        var material = (ShaderMaterial)rig.GetNode<ColorRect>("PostProcessOverlayLayer/PostProcessScreenRect").Material;
        float Read(string name) => material.GetShaderParameter(name).AsSingle();
        rig.SetQuality(PostProcessingQuality.High);
        rig.TriggerPulse(1, Colors.White);
        Require(Read("pulse_strength") > 0 && Read("ca_offset") > 0, "No pulse for test");
        settings.Apply(1, 0, true);
        Require(Read("pulse_strength") == 0 && Read("ca_offset") == 0 && Read("bloom_intensity") == 0,
            "Flash-off setting left an active pulse");
        settings.Apply(1, 1, true);
        rig.TriggerPulse(1, Colors.White);
        rig.SetQuality(PostProcessingQuality.Off);
        rig.SetQuality(PostProcessingQuality.High);
        Require(Read("pulse_strength") == 0 && Read("ca_offset") == 0, "Stale pulse after re-enabling effects");
    }

    // Same level, equipment and stationary opponent; only the real player polls the inputs.
    private async Task FamilyRoutes(GameState gs)
    {
        var catalog = gs.Catalog!;
        var player = GD.Load<PackedScene>("res://scenes/Player.tscn");
        async Task Trial(string family, string sequence, int distance = 90, int aura = 0, bool counter = false)
        {
            Require(gs.Progression.TrySwitchBaseFamily(catalog, family), family);
            var hero = player.Instantiate<HaruPlayer2D>();
            AddChild(hero);
            var target = new StoryBoss2D { Position = new(distance, 0) };
            target.Configure(catalog.FindBoss("rasion")!, 1);
            AddChild(target);
            target.SetPhysicsProcess(false);
            if (counter)
            {
                target.Ai.Tick(.01, 1, distance, 0, false);
                target.Ai.Tick(1.3, 1, distance, 0, false);
                target.Ai.OnPlayerPerfectDodged();
                Require(target.IsInCounterWindow, "No counter window");
            }
            hero.Swordsmanship.AddResources(aura, 0);
            await Frames(3);
            GD.Seed(221);
            int hits = 0;
            hero.HitLanded += (_, _) => hits++;
            var resource = new List<double>();
            foreach (char key in sequence)
            {
                await Tap(key switch
                {
                    'J' => "attack", 'D' => "dash", 'Q' => "skill_1", 'E' => "skill_2",
                    'R' => "skill_3", 'F' => "skill_4", _ => throw new ArgumentException(sequence)
                });
                await Frames(key == 'J' ? 31 : 16);
                resource.Add(hero.Swordsmanship.SwordAura);
            }
            GD.Print($"FAMILY {family} {sequence} range={distance} aura={aura}->{string.Join('/', resource)} " +
                $"hits={hits} damage={target.MaxHp-target.CurrentHp} resonance={hero.Swordsmanship.Resonance} " +
                $"status={string.Join('/', target.CurrentStatuses.Select(s => s.Key))} x={hero.Position.X}");
            Require(hits == sequence.Count(c => c != 'D'), $"Missed input: {family}/{sequence}");
            if (sequence == "QER")
            {
                Require(target.CurrentStatuses.Any(s => s.Key == StatusKey.Stun), $"Missing supernova: {family}");
                Require(hero.Position.X == (family == "ranger" ? -84 : 0), $"Wrong retreat: {family}");
            }
            else
            {
                Require(family switch
                {
                    "warrior" => resource[^2] == 40 && resource[^1] == 0,
                    "ranger" => resource[^1] == 0 && hero.Position.IsZeroApprox() && target.CurrentStatuses.Count == 0,
                    "mage" => resource[^1] == 25 && target.CurrentStatuses.Any(s => s.Key == StatusKey.Weaken),
                    "thief" => resource[^1] == 0 && target.CurrentStatuses.Single().Key == StatusKey.Stun,
                    "pirate" => resource[^1] == 3 && target.CurrentStatuses.Any(s => s.Key == StatusKey.Weaken),
                    _ => false
                }, $"Family link failed: {family}");
            }
            hero.QueueFree();
            target.QueueFree();
            await Frames(3);
        }
        foreach (var family in Sertz.Core.Progression.CharacterProgression.BaseFamilies)
            await Trial(family, "QER", aura: 40);
        await Trial("warrior", "QERF", aura: 40, counter: true);
        await Trial("ranger", "EQF", 190);
        await Trial("mage", "QRQ");
        await Trial("thief", "DQF");
        await Trial("pirate", "JJJEFR");
        await CheckRangedTargets(gs);
        Require(gs.Progression.TrySwitchBaseFamily(catalog, "warrior"), "Reset class");
    }

    private async Task CheckRangedTargets(GameState gs)
    {
        Require(gs.Progression.TrySwitchBaseFamily(gs.Catalog!, "ranger"), "Ranger");
        var hero = GD.Load<PackedScene>("res://scenes/Player.tscn").Instantiate<HaruPlayer2D>();
        AddChild(hero);
        EnemyActor2D Target(Vector2 point)
        {
            var enemy = GD.Load<PackedScene>("res://scenes/Enemy.tscn").Instantiate<EnemyActor2D>();
            enemy.Position = point;
            enemy.Configure(EnemyArchetype.CursedWarden, 150);
            AddChild(enemy);
            enemy.SetPhysicsProcess(false);
            return enemy;
        }
        var marked = Target(new(125, 0));
        var behind = Target(new(195, 0));
        var side = Target(new(125, 75));
        var covered = Target(new(125, -75));
        var wall = new StaticBody2D { Position = new(125, -40), CollisionLayer = 1 };
        wall.AddChild(new CollisionShape2D { Shape = new RectangleShape2D { Size = new(50, 10) } });
        AddChild(wall);
        await Frames(3);
        await Tap("skill_2");
        Require(marked.CurrentHp < marked.MaxHp && behind.CurrentHp == behind.MaxHp && side.CurrentHp == side.MaxHp,
            "Mark must target a single enemy");
        var nearer = Target(new(-70, 0));
        await Frames(16);
        await Tap("skill_1");
        Require(hero.Swordsmanship.SwordAura == 40 && behind.CurrentHp < behind.MaxHp && side.CurrentHp == side.MaxHp
            && nearer.CurrentHp == nearer.MaxHp, "Piercing arrow lost mark or hit outside its lane");
        await Frames(16);
        await Tap("skill_4");
        Require(side.CurrentHp < side.MaxHp && covered.CurrentHp == covered.MaxHp && nearer.CurrentHp == nearer.MaxHp,
            "Arrow rain lost its center, crossed cover or exceeded splash radius");
        // An early tap must not fire seconds later. A tap in the last tenth of a second
        // should still launch the arrow even though the button has already been released.
        int Remaining() => hero.Swordsmanship.GetCooldownMs(HaruSkillId.CrimsonSlash);
        await Tap("skill_1");
        for (int i = 0; i < 140 && Remaining() > 110; i++) await Frames(1);
        Require(Remaining() is > 85 and <= 110 && hero.Swordsmanship.SwordAura == 0, "Premature shot");
        await Tap("skill_1");
        Require(nearer.CurrentHp == nearer.MaxHp, "Arrow bypassed cooldown");
        await Frames(10);
        Require(nearer.CurrentHp < nearer.MaxHp && hero.Swordsmanship.SwordAura == 8, "Lost buffered arrow");
        GD.Print("SERTZ_BUFFER_OK early tap rejected, final 110ms accepted once");
        foreach (Node node in new Node[] { marked, behind, side, covered, nearer, wall, hero }) node.QueueFree();
        await Frames(3);

        Require(gs.Progression.TrySwitchBaseFamily(gs.Catalog!, "mage"), "Mage");
        var mage = GD.Load<PackedScene>("res://scenes/Player.tscn").Instantiate<HaruPlayer2D>();
        AddChild(mage);
        var edge = Target(new(262, 0));
        await Frames(3);
        await Tap("skill_1");
        Require(edge.CurrentHp == edge.MaxHp && mage.Swordsmanship.SwordAura == 0, "Frost targeted beyond reach");
        var center = Target(new(187, 0));
        await Frames(3);
        await Tap("skill_1");
        Require(center.CurrentHp < center.MaxHp && edge.CurrentHp < edge.MaxHp && mage.Swordsmanship.SwordAura == 25,
            "Splash truncated at cast distance or paid twice");
        foreach (Node node in new Node[] { mage, center, edge }) node.QueueFree();
        await Frames(3);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async Task Tap(string action)
    {
        Input.ActionPress(action);
        await Frames(2);
        Input.ActionRelease(action);
    }
}
#endif
