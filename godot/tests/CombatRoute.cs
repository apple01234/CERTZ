#if DEBUG
using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Combat;
using Sertz.Core.Narrative;
using Sertz.Core.Relics;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;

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
            Projectile2D.FireFan(caster, Vector2.Right, 2, 350, 41, Colors.Purple, 480f);
            await Frames(35);
            Require(!GetChildren().OfType<Projectile2D>().Any() && hero.CurrentHp + hero.Shield == before,
                "Volley crossed a physical wall");
            CheckFlashSettings();
            GD.Print("SERTZ_RANGE_OK 380/480, wall and pulse reset");
            GD.Print("VOLLEY_PASS • simultaneous five- and three-ray volleys, one damage event each");
            GD.Print("COMBAT_PASS • perfect dodge, no free healing, corrupt primary restored from backup");
            AudioManager.Instance!.StopAll();
            ulong end = Time.GetTicksMsec() + 300;
            while (Time.GetTicksMsec() < end) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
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
