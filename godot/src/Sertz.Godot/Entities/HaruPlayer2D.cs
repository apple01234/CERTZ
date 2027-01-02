using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Combat;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Entities;

public interface IDamageableActor
{
    Vector2 ActorPosition { get; }
    bool IsAlive { get; }
    bool IsInCounterWindow { get; }
    IReadOnlyList<ActiveStatus> CurrentStatuses { get; }
    DefenderStats CurrentDefenderStats { get; }
    void ApplyCombatHit(
        int damage,
        Vector2 knockback,
        IReadOnlyList<ActiveStatus> updatedStatuses,
        SynergyTriggerResult? synergy,
        bool isCritical);
    void NotifyPerfectDodged();
}

/// <summary>
/// 주인공 [하루] 네이티브 Godot CharacterBody2D 컨트롤러.
/// - Sertz.Core의 ActionCombatController(3단 콤보, 150ms 입력 버퍼, 대시 캔슬, 저스트 회피)
/// - HaruSwordsmanship(전사→버서커, 검기/공명, 출혈→낙인→기폭→일섬)
/// - 펜던트와 카타나를 든 하루의 방향별 이동·검술 시트
/// </summary>
public partial class HaruPlayer2D : CharacterBody2D
{
    [Signal] public delegate void StatsChangedEventHandler(int hp, int maxHp, int shield, double swordAura, double resonance, bool berserker);
    [Signal] public delegate void PerfectDodgedEventHandler();
    [Signal] public delegate void ImpactRequestedEventHandler(int hitstopMs, double cameraTrauma, double flashAlpha);
    [Signal] public delegate void PlayerDefeatedEventHandler();
    [Signal] public delegate void HitLandedEventHandler(int damage, bool isCritical);
    public event Action<HaruSkillId>? NoSkillTarget;

    [Export] public float BaseMoveSpeed { get; set; } = 245f;
    [Export] public float DashSpeed { get; set; } = 690f;
    [Export] public int BaseMaxHp { get; set; } = 220;
    [Export] public double BaseAtk { get; set; } = 42.0;

    public ActionCombatController Combat { get; private set; } = new();
    public HaruSwordsmanship Swordsmanship { get; private set; } = new();
    public TelegraphShape DefeatedBy { get; private set; }

    public int MaxHp { get; private set; } = 220;
    public int CurrentHp { get; private set; } = 220;
    public int Shield { get; private set; }
    public Vector2 Facing { get; private set; } = Vector2.Right;
    public string ActiveStateChartAction => _stateChart?.ActiveActionState ?? "Idle";
    public string ActiveStateChartStance => _stateChart?.ActiveStanceState ?? "Swordsman";

    private Sprite2D _sprite = null!;
    private Area2D _attackHitbox = null!;
    private PlayerStateChartBridge? _stateChart;
    private Vector2 _dashDirection = Vector2.Right;
    private bool _hitAppliedThisSwing;
    private int _lastLevel;
    private readonly HashSet<IDamageableActor> _shockedThisDash = [];
    private (int Hp, int Max, int Shield, double Aura, double Resonance, bool Rage)? _lastStats;
    private CastAnimation _cast = null!;
    private float _windup;
    private float _smoothClock;
    private float _ghostCooldown;
    private Label? _nameplate;
    private Label? _speechBubble;
    private float _speechTimer;
    private Sprite2D? _auraRing;
    private Sprite2D? _accessorySprite;
    private int _accessoryIndex;
    private static readonly (string Name, string Path, Vector2 Offset, float Scale, bool Behind)[] Accessories =
    [
        ("외형 없음", "", Vector2.Zero, 1f, false),
        ("진홍 망토", "res://assets/phaser_fx/acc_cape_crimson.webp", new Vector2(0, -28), 1.85f, true),
        ("왕실 망토", "res://assets/phaser_fx/acc_cape_royal.webp", new Vector2(0, -28), 1.85f, true),
        ("요정 날개", "res://assets/phaser_fx/acc_wings_fairy.webp", new Vector2(0, -34), 2.0f, true),
        ("마족 날개", "res://assets/phaser_fx/acc_wings_devil.webp", new Vector2(0, -34), 2.0f, true),
        ("황금 왕관", "res://assets/phaser_fx/acc_crown.webp", new Vector2(0, -72), 2.4f, false),
        ("성스러운 헤일로", "res://assets/phaser_fx/acc_halo.webp", new Vector2(0, -76), 2.5f, false),
    ];

    public override void _Ready()
    {
        AddToGroup("player");
        MotionMode = MotionModeEnum.Floating;
        SafeMargin = 0.08f;
        var footCol = GetNode<CollisionShape2D>("CollisionShape2D");
        footCol.Position = Vector2.Zero;
        if (footCol.Shape is CircleShape2D footCircle && footCircle.Radius > 14f)
            footCircle.Radius = 14f;
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _sprite.Position = Vector2.Zero;
        _cast = new CastAnimation(_sprite, GameState.Instance!.Look.Id);
        World.StoryWorld.AddShadow(this);
        _attackHitbox = GetNode<Area2D>("AttackHitbox");

        if (GameState.Instance is not null)
        {
            GameState.Instance.RelicProfileUpdated += OnRelicProfileUpdated;
        }

        BuildAuraAndAccessory();
        BuildMmoNameplate();
        OnRelicProfileUpdated();
        CurrentHp = MaxHp;
        _stateChart = PlayerStateChartBridge.Attach(this);
        EmitStats();
    }

    public override void _ExitTree()
    {
        if (GameState.Instance is not null)
        {
            GameState.Instance.RelicProfileUpdated -= OnRelicProfileUpdated;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (CurrentHp <= 0) return;

        if (_speechTimer > 0f)
        {
            _speechTimer -= (float)delta;
            if (_speechTimer <= 0f && _speechBubble is not null) _speechBubble.Visible = false;
        }
        int deltaMs = Math.Max(1, (int)Math.Round(delta * 1000.0));
        PollInputs();

        var profile = GameState.Instance?.BuildProfile;
        double atkSpeed = 1.0 + Swordsmanship.CurrentAttackSpeedBonus + (profile?.AttackSpeedBonus ?? 0.0);

        Swordsmanship.Tick(deltaMs);
        var step = Combat.Tick(deltaMs, atkSpeed);

        if (step.DashStarted)
        {
            Vector2 moveInput = ReadMoveInput();
            _dashDirection = moveInput.LengthSquared() > 0.01f ? moveInput.Normalized() : Facing;
            Facing = _dashDirection;
            AudioManager.Instance?.PlaySfx("res://assets/audio/skl_heavydash1.ogg", -5f);

            _shockedThisDash.Clear();
        }

        if (step.AttackStarted && step.ActiveComboHit is not null)
        {
            _windup = 0;
            _hitAppliedThisSwing = false;
            string sfx = step.ActiveComboHit.Step switch
            {
                1 => "res://assets/audio/skl_sword1.ogg",
                2 => "res://assets/audio/skl_sword2.ogg",
                _ => "res://assets/audio/skl_sword3.ogg",
            };
            AudioManager.Instance?.PlaySfx(sfx, -4f);
            if (GetParent() is Node parentNode)
            {
                World.CombatSlashTrail2D.SpawnSlash(
                    parentNode,
                    GlobalPosition,
                    Facing,
                    step.ActiveComboHit.Step,
                    Swordsmanship.IsBerserkerActive
                );
            }
        }

        if (step.TriggeredSkill != CombatActionType.None)
        {
            ExecuteSkill(step.TriggeredSkill);
        }

        if (Combat.Phase == CombatPhase.AttackActive && !_hitAppliedThisSwing && Combat.CurrentComboSpec is not null)
        {
            _cast.Strike(CastPose.Attack, Facing);
            _hitAppliedThisSwing = true;
            PerformComboHitCheck(Combat.CurrentComboSpec);
        }

        UpdateMovementAndSprite((float)delta);
        if (Combat.Phase == CombatPhase.Dashing && (profile?.DashAppliesShock == true || Swordsmanship.Style.DashShock))
            ApplyDashShockToNearbyEnemies();
        _stateChart?.Sync(
            Combat.Phase,
            Velocity.LengthSquared() > 25f,
            Swordsmanship.IsBerserkerActive,
            (double)CurrentHp / Math.Max(1, MaxHp),
            Swordsmanship.SwordAura,
            Swordsmanship.Resonance,
            Shield,
            Combat.CurrentComboSpec?.Step ?? 0
        );
        EmitStats();
    }

    public void ReceiveThreat(int rawDamage, Vector2 knockback, IDamageableActor? attacker = null,
        TelegraphShape shape = TelegraphShape.None)
    {
        if (CurrentHp <= 0) return;

        var profile = GameState.Instance?.BuildProfile;
        var perfect = Combat.EvaluateIncomingThreat(profile?.ExtraPerfectDodgeWindowMs ?? 0);
        if (perfect.Triggered)
        {
            Swordsmanship.RewardDodge(perfect, GameState.Instance?.Progression.HasSword == true);
            if (profile?.PerfectDodgeGrantsShield == true)
            {
                Shield = Math.Min(MaxHp / 2, Shield + 28);
            }

            attacker?.NotifyPerfectDodged();
            AudioManager.Instance?.PlaySfx("res://assets/audio/skl_iainuki1.ogg", -3f);
            _stateChart?.NotifyPerfectDodge();
            if (GetParent() is Node dodgeParent)
            {
                World.CombatSlashTrail2D.SpawnShockwave(dodgeParent, GlobalPosition, new Color(0.88f, 0.74f, 0.42f, 0.92f), 20f, 3.2f, 0.26f);
            }
            EmitSignal(SignalName.PerfectDodged);
            EmitImpact(45, 0.25, 0.35, 0);
            EmitStats();
            return;
        }

        if (Combat.IsInvulnerable) return;

        double takenMult = profile?.IncomingDamageTakenMultiplier ?? 1.0;
        int dmg = DamageModel.IncomingDamage(rawDamage, GameState.Instance?.GetEffectiveCombatStats().Defense ?? 0, takenMult);

        if (Shield > 0)
        {
            int absorbed = Math.Min(Shield, dmg);
            Shield -= absorbed;
            dmg -= absorbed;
        }

        if (dmg > 0)
        {
            CurrentHp = Math.Max(0, CurrentHp - dmg);
            Velocity = knockback;
            Combat.ApplyStagger(220);
            EmitImpact(35, 0.30, 0.40, knockback.Length());
            if (CurrentHp <= 0)
            {
                DefeatedBy = shape;
                AudioManager.Instance?.PlaySfx("res://assets/audio/sfx_die.ogg", -2f);
                _stateChart?.NotifyDefeated();
                EmitSignal(SignalName.PlayerDefeated);
            }
        }

        EmitStats();
    }

    public void HealBetweenWaves(double ratio = 0.35)
    {
        int heal = Math.Max(1, (int)Math.Round(MaxHp * ratio));
        CurrentHp = Math.Min(MaxHp, CurrentHp + heal);
        EmitStats();
    }

    public void FullRestore()
    {
        if (CurrentHp <= 0)
        {
            Velocity = Vector2.Zero;
            Combat = new();
            Swordsmanship = new() { Style = Swordsmanship.Style };
            _shockedThisDash.Clear();
            _stateChart?.NotifyRevived();
        }
        CurrentHp = MaxHp;
        Swordsmanship.AddResources(40.0, 20.0);
        EmitStats();
    }

    public bool TryUseHpPotion()
    {
        var gs = GameState.Instance;
        if (gs is null || CurrentHp >= MaxHp) return false;
        if (!gs.Progression.TryUseHpPotion(out int heal)) return false;

        CurrentHp = Math.Min(MaxHp, CurrentHp + Math.Max(heal, MaxHp / 3));
        gs.SaveCampaignProgress();
        gs.NotifyProgressionChanged();
        EmitStats();
        return true;
    }

    public bool TryUseAuraPotion()
    {
        var gs = GameState.Instance;
        if (gs == null || Swordsmanship.SwordAura >= HaruSwordsmanship.MaxSwordAura ||
            !gs.Progression.TryUseMpPotion(out int amount)) return false;
        Swordsmanship.AddResources(amount, 0);
        gs.SaveCampaignProgress();
        EmitStats();
        return true;
    }

    private bool _mouseHeld, _mouseAttack, _mouseDodge;
    private string? _hotkey;
    public bool IsTyping { get; set; }

    // Consume a GUI click on the next physics tick, without aiming at the hotbar.
    public void RequestHotkey(string action)
    {
        if (!IsTyping && CanProcess() && !GetTree().Paused) _hotkey = action;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPaused || what == NotificationApplicationFocusOut)
        {
            _mouseHeld = _mouseAttack = _mouseDodge = false;
            _hotkey = null;
        }
    }

    // Only clicks that have passed GUI dispatch reach the combat buffer.
    public override void _UnhandledInput(InputEvent @event)
    {
        if (IsTyping || Ui.VirtualTouchControls.MobileRendering || @event.Device == global::Godot.InputEvent.DeviceIdEmulation ||
            @event is not InputEventMouseButton { Pressed: true } mouse) return;
        if (mouse.ButtonIndex == MouseButton.Left) _mouseHeld = _mouseAttack = true;
        else if (mouse.ButtonIndex == MouseButton.Right) _mouseDodge = true;
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void PollInputs()
    {
        string? click = _hotkey;
        _hotkey = null;
        if (IsTyping)
        {
            _mouseHeld = _mouseAttack = _mouseDodge = false;
            return;
        }
        _mouseHeld &= Input.IsMouseButtonPressed(MouseButton.Left);
        bool swing = _mouseAttack || _mouseHeld;
        if (swing || _mouseDodge)
        {
            Vector2 aim = GetGlobalMousePosition() - GlobalPosition;
            if (aim.LengthSquared() > 144f) Facing = aim.Normalized();
        }
        if (swing || Input.IsActionPressed("attack")) Combat.QueueInput(CombatActionType.Attack);
        if (_mouseDodge || click == "dash" || Input.IsActionJustPressed("dash")) Combat.QueueInput(CombatActionType.Dash);
        _mouseAttack = _mouseDodge = false;
        if (click == "skill_1" || Input.IsActionJustPressed("skill_1")) QueueSkill(CombatActionType.Skill1);
        if (click == "skill_2" || Input.IsActionJustPressed("skill_2")) QueueSkill(CombatActionType.Skill2);
        if (click == "skill_3" || Input.IsActionJustPressed("skill_3")) QueueSkill(CombatActionType.Skill3);
        if (click == "skill_4" || Input.IsActionJustPressed("skill_4")) QueueSkill(CombatActionType.Skill4);

        if ((click == "awaken" || Input.IsActionJustPressed("awaken")) && Swordsmanship.TryAwakenBerserker())
        {
            TriggerOriginAwakeningShockwave();
        }
    }

    private void PerformComboHitCheck(ComboHitSpec spec)
    {
        var profile = GameState.Instance?.BuildProfile;
        if (spec.Step == 3)
        {
            MoveAndCollide(Facing * 28f);
            StrikeEffect("double-slash", GlobalPosition + Facing * 54 + Vector2.Up * 20, 164, 108, 25, 178, .24, false);
        }
        else
        {
            StrikeEffect("sword-slash", GlobalPosition + Facing * 49 + Vector2.Up * 20, 136, 104, 24, spec.Step == 2 ? 128 : 116, .18, spec.Step == 2);
        }
        var targets = GetOverlappingTargets(spec.Step == 3 ? 108f : 94f);
        if (targets.Count == 0) return;

        var stats = GameState.Instance?.GetEffectiveCombatStats();
        foreach (var target in targets)
        {
            var statuses = target.CurrentStatuses;
            if (profile?.BasicComboAppliesBleed == true)
            {
                statuses = StatusEffects.ApplyStatus(statuses, StatusKey.Bleed, 1);
            }
            if (spec.Step == 3 && Swordsmanship.Style.FinisherMark)
                statuses = StatusEffects.ApplyStatus(statuses, StatusKey.Mark, 1);
            if (spec.Step == 3 && profile?.ChillOnComboFinisher == true)
            {
                statuses = StatusEffects.ApplyStatus(statuses, StatusKey.Chill, 2);
            }

            double baseCrit = stats?.CritRate ?? 0.15;
            double critChance = baseCrit + StatusEffects.CritChanceBonus(statuses) + (Combat.IsCounterEmpowered ? 0.35 : 0.0);
            bool isCrit = GD.Randf() < critChance;

            var input = new DamageInput(
                AtkTotal: BaseAtk * (target is BossDio2D or StoryBoss2D ? stats?.BossDamageMultiplier ?? 1 : 1),
                SkillMultiplier: spec.DamageMultiplier,
                IsSkill: false,
                RageMultiplier: Swordsmanship.CurrentRageMultiplier,
                RelicAdditiveBonus: profile?.AdditiveSkillBonus ?? 0.0,
                RelicMultiplicativeBonus: profile?.DamageAgainst(target.CurrentStatuses, Combat.IsCounterEmpowered) ?? 1.0,
                StatusReceivedMultiplier: StatusEffects.ReceivedDamageMultiplier(statuses),
                IsCritical: isCrit,
                CriticalDamageMultiplier: 1.65 + (profile?.CritDamageBonus ?? 0.0),
                IsCounterWindow: target.IsInCounterWindow || Combat.IsCounterEmpowered
            );

            var resolved = DamageModel.Resolve(in input, target.CurrentDefenderStats);
            Vector2 kb = (target.ActorPosition - GlobalPosition).Normalized() * (float)spec.KnockbackForce;
            HitEffect(target, resolved.IsCritical);
            target.ApplyCombatHit(resolved.FinalDamage, kb, statuses, null, resolved.IsCritical);
            EmitSignal(SignalName.HitLanded, resolved.FinalDamage, resolved.IsCritical);
        }

        Swordsmanship.AddResources(spec.SwordAuraGain + (spec.Step == 3 ? Swordsmanship.Style.FinisherAura : 0), 4.0 * targets.Count);
        EmitImpact(spec.HitstopMs, spec.CameraTrauma, 0.20, spec.KnockbackForce);
    }

    private static HaruSkillId SkillId(CombatActionType action) => action switch
    {
        CombatActionType.Skill1 => HaruSkillId.CrimsonSlash,
        CombatActionType.Skill2 => HaruSkillId.StarlightBrand,
        CombatActionType.Skill3 => HaruSkillId.ResonanceDetonate,
        _ => HaruSkillId.Issen,
    };

    private void QueueSkill(CombatActionType action) =>
        Combat.QueueInput(action, Swordsmanship.GetCooldownMs(SkillId(action)));

    private void ExecuteSkill(CombatActionType action)
    {
        var skillId = SkillId(action);
        var spec = Swordsmanship.Style.Skill(skillId);
        var targets = SkillTargets(spec);
        var profile = GameState.Instance?.BuildProfile;

        if (targets.Count == 0)
        {
            if (Swordsmanship.GetCooldownMs(skillId) == 0 && Swordsmanship.SwordAura >= Swordsmanship.AuraCost(skillId))
                NoSkillTarget?.Invoke(skillId);
            return;
        }

        var stats = GameState.Instance?.GetEffectiveCombatStats();
        var rolls = new SkillTarget[targets.Count];
        for (int i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            double mult = profile?.DamageAgainst(t.CurrentStatuses, Combat.IsCounterEmpowered) ?? 1;
            if (t is BossDio2D or StoryBoss2D) mult *= stats?.BossDamageMultiplier ?? 1;
            rolls[i] = new(t.CurrentStatuses, t.CurrentDefenderStats,
                t.IsInCounterWindow || Combat.IsCounterEmpowered, GD.Randf(), mult);
        }

        var hits = Swordsmanship.TryCastGroup(skillId, BaseAtk,
            (stats?.CritRate ?? 0.15) + (Combat.IsCounterEmpowered ? 0.35 : 0),
            1.75 + (profile?.CritDamageBonus ?? 0), rolls, profile?.AdditiveSkillBonus ?? 0,
            profile?.SynergyPowerMultiplier ?? 1, profile?.PreserveOneBleedOnDetonate ?? false,
            profile?.ExtraChainTargets ?? 0, stats?.SkillMultiplier ?? 1, stats?.CooldownMultiplier ?? 1);
        if (!hits[0].Succeeded) return;
        Vector2 origin = GlobalPosition, aim = targets[0].ActorPosition;
        if ((spec.Aim != SkillAim.Around || spec.Step != 0) && !origin.IsEqualApprox(aim))
            Facing = origin.DirectionTo(aim);
        _cast.Strike(skillId is HaruSkillId.CrimsonSlash or HaruSkillId.Issen ? CastPose.Skill1 : CastPose.Skill2, Facing);
        Combat.StartSkillRecovery();

        if (spec.Step != 0) MoveAndCollide(Facing * spec.Step);
        string cue = skillId switch
        {
            HaruSkillId.CrimsonSlash => "skl_sword3",
            HaruSkillId.StarlightBrand => "skl_dark1",
            HaruSkillId.ResonanceDetonate => "skl_rage1",
            _ => "skl_iainuki1"
        };
        AudioManager.Instance?.PlaySfx($"res://assets/audio/{cue}.ogg", -3f);
        if (Swordsmanship.LinkNotice is { } notice)
            World.FloatingPopup2D.Spawn(GetParent(), GlobalPosition + Vector2.Up * 65, notice, new Color("86ebff"));
        if (spec.Aim != SkillAim.Around || Swordsmanship.Style.Family == "pirate")
            World.SkillTrace2D.ShowCast(GetParent(), origin, aim, Swordsmanship.Style.Family, spec);
        else if (skillId == HaruSkillId.CrimsonSlash)
            StrikeEffect("sword-slash", GlobalPosition + Facing * 49 + Vector2.Up * 20, 136, 104, 24, 140, .18, false);
        else if (skillId == HaruSkillId.Issen)
            StrikeEffect("double-slash", GlobalPosition + Facing * 56 + Vector2.Up * 22, 164, 108, 25, 175, .28);
        else
            World.CombatSlashTrail2D.SpawnShockwave(GetParent(), GlobalPosition,
                new Color(skillId == HaruSkillId.StarlightBrand ? "5ad2ff" : "c77dff"), 24, 3, .24f);

        // Snapshot candidates before damage callbacks can replace an entire wave.
        var echoes = ChainHits(targets, hits);
        SynergyTriggerResult? best = null;
        int totalBonus = 0;
        for (int i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (!target.IsAlive || ((Node)target).IsQueuedForDeletion()) continue;
            var hit = hits[i];
            var damage = hit.Damage!.Value;
            var syn = hit.Synergy;
            Vector2 kb = (target.ActorPosition - GlobalPosition).Normalized() * 240f;
            HitEffect(target, syn != null || damage.IsCritical);
            target.ApplyCombatHit(damage.FinalDamage, kb, hit.UpdatedTargetStatuses, syn, damage.IsCritical);
            EmitSignal(SignalName.HitLanded, damage.FinalDamage + (syn?.BonusDamage ?? 0), damage.IsCritical || syn != null);
            if (syn == null) continue;
            totalBonus += syn.BonusDamage;
            if (best == null || syn.BonusDamage > best.BonusDamage) best = syn;
        }

        foreach (var (target, bonus) in echoes)
        {
            if (!target.IsAlive || ((Node)target).IsQueuedForDeletion()) continue;
            HitEffect(target, false);
            target.ApplyCombatHit(bonus, Vector2.Zero, target.CurrentStatuses, null, false);
            EmitSignal(SignalName.HitLanded, bonus, false);
            totalBonus += bonus;
        }
        if (best != null)
        {
            GameState.Instance?.NotifySynergy(best.DisplayName, best.Subtitle, totalBonus);
            EmitImpact(best.HitstopMs, best.CameraTrauma, 0.32, 260);
        }
        else EmitImpact(45, 0.28, 0.20, 220);
    }

    private List<IDamageableActor> SkillTargets(HaruSkillSpec spec)
    {
        // Choose the same anchor for the effect, movement and hit check on both input layouts.
        // Reach limits the center, not the far edge of a splash.
        bool splash = spec.Aim == SkillAim.Burst;
        var targets = GetOverlappingTargets(spec.Reach + (splash ? HaruSkillSpec.BurstRadius : 0));
        if (targets.Count == 0 || spec is { Aim: SkillAim.Around, Step: 0 }) return targets;
        bool followMark = Swordsmanship.Style.Family == "ranger" && spec.Id != HaruSkillId.StarlightBrand;
        var anchor = targets.Where(t => !splash || GlobalPosition.DistanceTo(t.ActorPosition) <= spec.Reach)
            .OrderByDescending(t => followMark && t.CurrentStatuses.Any(s => s.Key == StatusKey.Mark))
            .ThenBy(t => GlobalPosition.DistanceSquaredTo(t.ActorPosition)).FirstOrDefault();
        if (anchor == null) return [];
        if (spec.Aim == SkillAim.Single) return [anchor];

        targets.Remove(anchor);
        if (splash)
            targets.RemoveAll(t => t.ActorPosition.DistanceTo(anchor.ActorPosition) > HaruSkillSpec.BurstRadius ||
                !CombatPath.Clear((Node2D)anchor, t.ActorPosition));
        if (spec.Aim == SkillAim.Pierce)
        {
            var axis = GlobalPosition.DirectionTo(anchor.ActorPosition);
            targets.RemoveAll(t =>
            {
                var offset = t.ActorPosition - GlobalPosition;
                return axis.Dot(offset) < 0 || Math.Abs(axis.Cross(offset)) > 36;
            });
        }
        targets.Insert(0, anchor);
        return targets;
    }

    private Dictionary<IDamageableActor, int> ChainHits(List<IDamageableActor> direct, SkillCastOutcome[] hits)
    {
        var echoes = new Dictionary<IDamageableActor, int>();
        if (!hits.Any(h => h.Synergy?.ChainTargets > 0)) return echoes;

        var nearby = GetTree().GetNodesInGroup("enemies").OfType<IDamageableActor>()
            .Where(t => t.IsAlive && !direct.Contains(t) && !((Node)t).IsQueuedForDeletion()).ToArray();
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].Synergy is not { ChainTargets: > 0 } reaction) continue;
            var source = (Node2D)direct[i];
            var origin = source.GlobalPosition;
            foreach (var t in nearby
                .Where(t => t.ActorPosition.DistanceTo(origin) <= reaction.BlastRadiusPx && CombatPath.Clear(source, t.ActorPosition))
                .OrderBy(t => t.ActorPosition.DistanceSquaredTo(origin)).Take(reaction.ChainTargets))
            {
                // Overlapping blasts never hit an actor twice and cannot start further chains.
                int echo = DamageModel.MitigateEnemyDamage(reaction.BonusDamage * 0.5, t.CurrentDefenderStats, out _);
                echoes[t] = Math.Max(echoes.GetValueOrDefault(t), echo);
            }
        }
        return echoes;
    }

    private void HitEffect(IDamageableActor target, bool critical)
    {
        var point = target.ActorPosition + Vector2.Up * 25;
        if (critical)
        {
            StrikeEffect("crit-hit", point, 216, 136, 28, 118, .23, false);
            SpawnHitSparks(point, new Color("ffe168"), 14, 240f);
        }
        else
        {
            StrikeEffect("hit-spark", point, 136, 80, 16, 62, .15, false);
            SpawnHitSparks(point, new Color("fff6e0"), 8, 175f);
        }
    }

    private void SpawnHitSparks(Vector2 at, Color color, int count, float speed)
    {
        if (GetParent() is not Node parent) return;
        var sparks = new CpuParticles2D
        {
            Position = at,
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.95f,
            Amount = count,
            Lifetime = 0.24f,
            Direction = Facing,
            Spread = 115f,
            InitialVelocityMin = speed * 0.45f,
            InitialVelocityMax = speed,
            Gravity = new Vector2(0f, 180f),
            ScaleAmountMin = 2.5f,
            ScaleAmountMax = 5.0f,
            Color = color,
            ZIndex = 6,
        };
        parent.AddChild(sparks);
        GetTree().CreateTimer(0.45f).Timeout += () => { if (GodotObject.IsInstanceValid(sparks)) sparks.QueueFree(); };
    }

    // PixelFX sheets have unused cells at the end. Animate only their authored frames.
    private void StrikeEffect(string key, Vector2 at, int width, int height, int count, int size, double duration, bool flipV = false)
    {
        var intensity = (float)(AccessibilitySettings.Instance?.FlashIntensityScale ?? 1);
        if (intensity <= 0) return;
        var texture = GD.Load<Texture2D>($"res://assets/story/{key}.png");
        var effect = new Sprite2D
        {
            Texture = texture, Hframes = texture.GetWidth() / width, Vframes = texture.GetHeight() / height,
            Position = at, Rotation = Facing.Angle(), FlipV = flipV, Scale = Vector2.One * size / width,
            Modulate = new Color(1, 1, 1, intensity), ZIndex = 4
        };
        GetParent().AddChild(effect);
        var tween = effect.CreateTween();
        tween.TweenProperty(effect, "frame", count - 1, duration);
        tween.TweenCallback(Callable.From(effect.QueueFree));
    }

    private void ApplyDashShockToNearbyEnemies()
    {
        foreach (var target in GetOverlappingTargets(64f))
        {
            if (!_shockedThisDash.Add(target)) continue;
            var shocked = StatusEffects.ApplyStatus(target.CurrentStatuses, StatusKey.Shock, 1);
            target.ApplyCombatHit(4, Vector2.Zero, shocked, null, false);
        }
    }

    private List<IDamageableActor> GetOverlappingTargets(float maxDistancePx)
    {
        var results = new List<IDamageableActor>();
        foreach (var node in GetTree().GetNodesInGroup("enemies"))
        {
            if (node is IDamageableActor actor && actor.IsAlive && !node.IsQueuedForDeletion())
            {
                if (actor.ActorPosition.DistanceTo(GlobalPosition) <= maxDistancePx
                    && CombatPath.Clear(this, actor.ActorPosition))
                {
                    results.Add(actor);
                }
            }
        }
        return results;
    }

    private void UpdateMovementAndSprite(float delta)
    {
        if (Combat.IsInHitstop) return;

        Vector2 move = ReadMoveInput();
        if (Combat.Phase == CombatPhase.Dashing)
        {
            Velocity = _dashDirection * DashSpeed;
        }
        else if (Combat.Phase is CombatPhase.AttackStartup or CombatPhase.AttackActive)
        {
            Velocity = Facing * 45f;
        }
        else if (Combat.Phase != CombatPhase.Staggered)
        {
            Velocity = move * BaseMoveSpeed;
            if (move.LengthSquared() > 0.01f)
            {
                Facing = move.Normalized();
            }
        }

        MoveAndSlide();
        _attackHitbox.Position = Facing * 42f;

        bool moving = Velocity.LengthSquared() > 25f;
        bool attacking = Combat.Phase is CombatPhase.AttackActive or CombatPhase.AttackStartup;
        bool staggered = Combat.Phase == CombatPhase.Staggered;
        bool dashing = Combat.Phase == CombatPhase.Dashing;

        _smoothClock += delta;
        if (staggered) _cast.Loop(CastPose.Hit, delta, 28, Facing.X < 0);
        else if (dashing) _cast.Loop(CastPose.Dash, delta, 48, Facing.X < 0);
        else if (Combat.Phase == CombatPhase.AttackStartup)
            _cast.Charge(CastPose.Attack, Facing, (_windup += delta) / .10);
        else if (!_cast.Recover(delta)) _cast.Move(delta, Facing, moving);

        // 60 FPS 연속 보행 바운스·호흡·공격 예비/돌진·대시 잔상 (선명한 픽셀 유지)
        Vector2 targetScale = Vector2.One;
        Vector2 targetPos = Vector2.Zero;
        float targetRot = 0f;

        if (attacking)
        {
            bool startup = Combat.Phase == CombatPhase.AttackStartup;
            targetScale = startup ? new Vector2(0.92f, 1.07f) : new Vector2(1.12f, 0.90f);
            targetPos = startup ? -Facing * 3f : Facing * 7f;
            targetRot = (Facing.X < 0 ? -1f : 1f) * (startup ? -0.07f : 0.09f);
        }
        else if (dashing)
        {
            targetScale = new Vector2(1.16f, 0.86f);
            targetRot = (Facing.X < 0 ? -1f : 1f) * 0.10f;
            _ghostCooldown -= delta;
            if (_ghostCooldown <= 0f && GetParent() is Node2D parentNode)
            {
                _ghostCooldown = 0.035f;
                var ghost = new Sprite2D
                {
                    Texture = _sprite.Texture,
                    Hframes = _sprite.Hframes,
                    Vframes = _sprite.Vframes,
                    FrameCoords = _sprite.FrameCoords,
                    FlipH = _sprite.FlipH,
                    Offset = _sprite.Offset,
                    TextureFilter = TextureFilterEnum.Nearest,
                    GlobalPosition = GlobalPosition,
                    Modulate = new Color(0.55f, 0.82f, 1.0f, 0.48f),
                    ZIndex = ZIndex - 1
                };
                parentNode.AddChild(ghost);
                var gtw = ghost.CreateTween();
                gtw.TweenProperty(ghost, "modulate:a", 0f, 0.18f);
                gtw.TweenCallback(Callable.From(ghost.QueueFree));
            }
        }
        else if (moving)
        {
            float stride = _smoothClock * 15.0f;
            float bob = -MathF.Abs(MathF.Sin(stride)) * 3.0f;
            float sq = MathF.Cos(stride * 2.0f) * 0.035f;
            targetScale = new Vector2(1f - sq, 1f + sq);
            targetPos = new Vector2(0f, bob);
            targetRot = MathF.Sin(stride) * 0.035f;
        }
        else
        {
            float breath = MathF.Sin(_smoothClock * 3.2f) * 0.025f;
            targetScale = new Vector2(1f - breath * 0.6f, 1f + breath);
        }

        float blend = Mathf.Clamp(delta * 20f, 0f, 1f);
        _sprite.Scale = _sprite.Scale.Lerp(targetScale, blend);
        _sprite.Position = _sprite.Position.Lerp(targetPos, blend);
        _sprite.Rotation = Mathf.Lerp(_sprite.Rotation, targetRot, blend);

        _sprite.Modulate = Swordsmanship.IsBerserkerActive
            ? new Color(1.18f, 0.78f, 0.78f)
            : (Combat.IsInvulnerable ? new Color(0.8f, 0.92f, 1.0f, 0.75f) : Colors.White);

        if (_auraRing is not null)
        {
            float resRatio = (float)Math.Clamp(Swordsmanship.Resonance / 100.0, 0.0, 1.0);
            _auraRing.Rotation += delta * (Swordsmanship.IsBerserkerActive ? 2.6f : 0.9f);
            float pulse = 1.0f + MathF.Sin(_smoothClock * (Swordsmanship.IsBerserkerActive ? 8f : 3f)) * 0.07f;
            float baseScale = Swordsmanship.IsBerserkerActive ? 0.68f : 0.42f + resRatio * 0.16f;
            _auraRing.Scale = new Vector2(baseScale * pulse, baseScale * 0.52f * pulse);
            _auraRing.Modulate = Swordsmanship.IsBerserkerActive
                ? new Color(1.0f, 0.34f, 0.28f, 0.78f)
                : new Color(0.55f, 0.85f, 1.0f, 0.12f + resRatio * 0.42f);
        }
        if (_accessorySprite is not null && _accessorySprite.Visible)
        {
            _accessorySprite.FlipH = _sprite.FlipH;
        }
    }

    private Vector2 ReadMoveInput()
    {
        if (IsTyping) return Vector2.Zero;
        Vector2 v = Input.GetVector("move_left", "move_right", "move_up", "move_down");
        return v.LengthSquared() > 1f ? v.Normalized() : v;
    }

    private void OnRelicProfileUpdated()
    {
        if (_nameplate != null) RefreshNameplate();
        var gs = GameState.Instance;
        var stats = gs?.GetEffectiveCombatStats();
        Swordsmanship.Style = FamilyStyle.For(gs?.Catalog?.FindClass(gs.Progression.ClassKey)?.Family ?? "warrior");
        int level = gs?.Progression.Level ?? 1;
        int baseHp = stats?.MaxHp ?? BaseMaxHp;
        BaseAtk = stats?.Attack ?? BaseAtk;
        BaseMoveSpeed = (float)(245.0 * (stats?.SpeedMultiplier ?? 1.0));

        int prevMax = MaxHp;
        MaxHp = gs?.BuildProfile.MaxHealth(baseHp) ?? baseHp;
        Shield = Math.Min(Shield, MaxHp / 2);
        if (MaxHp > prevMax && CurrentHp > 0 && level > _lastLevel)
        {
            CurrentHp += (MaxHp - prevMax);
        }
        _lastLevel = level;
        CurrentHp = Math.Clamp(CurrentHp, 0, MaxHp);
        _lastStats = null;
        EmitStats();
    }

    private void EmitImpact(int hitstopMs, double trauma, double flashAlpha, double knockback)
    {
        var acc = AccessibilitySettings.Instance?.Current ?? new AccessibilityConfig();
        var fb = Combat.TriggerImpact(hitstopMs, trauma, flashAlpha, knockback, acc);
        EmitSignal(SignalName.ImpactRequested, fb.HitstopMs, fb.CameraTrauma, fb.FlashAlpha);
    }

    internal void ApplyBattleLook(BattleLook look)
    {
        _cast.ChangeSheet(look.Id);
        _lastStats = null;
        EmitStats();
    }

    private void EmitStats()
    {
        var now = (CurrentHp, MaxHp, Shield, Swordsmanship.SwordAura, Swordsmanship.Resonance, Swordsmanship.IsBerserkerActive);
        if (_lastStats == now) return;
        _lastStats = now;
        EmitSignal(
            SignalName.StatsChanged,
            CurrentHp,
            MaxHp,
            Shield,
            Swordsmanship.SwordAura,
            Swordsmanship.Resonance,
            Swordsmanship.IsBerserkerActive
        );
    }

    private void BuildMmoNameplate()
    {
        _nameplate = new Label
        {
            Name = "PlayerNameplate",
            Position = new Vector2(-120, -102),
            Size = new Vector2(240, 36),
            HorizontalAlignment = HorizontalAlignment.Center,
            ZIndex = 5,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _nameplate.AddThemeFontSizeOverride("font_size", 13);
        _nameplate.AddThemeColorOverride("font_color", new Color("fff2b8"));
        _nameplate.AddThemeColorOverride("font_outline_color", new Color("100e1c"));
        _nameplate.AddThemeConstantOverride("outline_size", 4);
        AddChild(_nameplate);

        _speechBubble = new Label
        {
            Visible = false,
            Position = new Vector2(-130, -134),
            Size = new Vector2(260, 28),
            HorizontalAlignment = HorizontalAlignment.Center,
            ZIndex = 7,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _speechBubble.AddThemeFontSizeOverride("font_size", 13);
        _speechBubble.AddThemeColorOverride("font_color", new Color("ffffff"));
        _speechBubble.AddThemeColorOverride("font_outline_color", new Color("0a0a14"));
        _speechBubble.AddThemeConstantOverride("outline_size", 5);
        AddChild(_speechBubble);

        RefreshNameplate();
    }

    public void SetNameplateVisible(bool visible)
    {
        if (_nameplate is not null && _nameplate.Visible != visible) _nameplate.Visible = visible;
    }

    public void RefreshNameplate()
    {
        if (_nameplate is null) return;
        var net = MmoNetworkManager.Instance;
        string guild = net is not null && !string.IsNullOrWhiteSpace(net.GuildName) ? $"<{net.GuildName}>\n" : "";
        string nick = net?.Nickname ?? "하루";
        int lv = GameState.Instance?.Progression.Level ?? 1;
        _nameplate.Text = $"{guild}Lv.{lv} {nick}";
    }

    public void ShowSpeechBubble(string text, float duration = 3.2f)
    {
        if (_speechBubble is null) return;
        _speechBubble.Text = $"「{text}」";
        _speechBubble.Visible = true;
        _speechTimer = duration;
    }

    public void HealAmount(int amount)
    {
        if (CurrentHp <= 0 || amount <= 0) return;
        CurrentHp = Math.Min(MaxHp, CurrentHp + amount);
        EmitStats();
    }

    private void BuildAuraAndAccessory()
    {
        if (ResourceLoader.Exists("res://assets/phaser_fx/aura_ring.webp"))
        {
            _auraRing = new Sprite2D
            {
                Texture = ResourceLoader.Load<Texture2D>("res://assets/phaser_fx/aura_ring.webp"),
                Position = new Vector2(0, 4),
                Scale = new Vector2(0.45f, 0.24f),
                ZIndex = -1,
                ShowBehindParent = true,
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
                Modulate = new Color(0.55f, 0.85f, 1.0f, 0.16f),
            };
            AddChild(_auraRing);
        }

        _accessorySprite = new Sprite2D
        {
            Name = "EquippedAccessory",
            TextureFilter = TextureFilterEnum.Nearest,
            Visible = false,
        };
        AddChild(_accessorySprite);
        // Default to iconic Phaser Crimson Cape
        SetAccessoryIndex(GameState.Instance?.Challenges.Accessory ?? 1);
    }

    public string CycleAccessory()
    {
        int next = (_accessoryIndex + 1) % Accessories.Length;
        if (GameState.Instance is { } gs) gs.Challenges.Accessory = next;
        return SetAccessoryIndex(next);
    }

    public string SetAccessoryIndex(int index)
    {
        _accessoryIndex = Math.Clamp(index, 0, Accessories.Length - 1);
        var acc = Accessories[_accessoryIndex];
        if (_accessorySprite is null) return acc.Name;
        if (string.IsNullOrEmpty(acc.Path) || !ResourceLoader.Exists(acc.Path))
        {
            _accessorySprite.Visible = false;
            return acc.Name;
        }
        _accessorySprite.Texture = ResourceLoader.Load<Texture2D>(acc.Path);
        _accessorySprite.Position = acc.Offset;
        _accessorySprite.Scale = Vector2.One * acc.Scale;
        _accessorySprite.ZIndex = acc.Behind ? -1 : 2;
        _accessorySprite.ShowBehindParent = acc.Behind;
        _accessorySprite.Visible = true;
        return acc.Name;
    }

    private void TriggerOriginAwakeningShockwave()
    {
        AudioManager.Instance?.PlaySfx("res://assets/audio/skl_rage1.ogg", -1f);
        AudioManager.Instance?.PlaySfx("res://assets/audio/skl_iainuki1.ogg", -2f);
        GameState.Instance?.NotifySynergy("★ 각성 — 무명의 고대검 해방!", "9초간 폭주 · 주변 적에게 출혈과 낙인 부여", (int)Math.Round(BaseAtk * 3.2));
        EmitImpact(75, 0.55, 0.60, 260);

        if (GetParent() is Node parent)
        {
            if (ResourceLoader.Exists("res://assets/phaser_fx/aura_circle.webp"))
            {
                var wave = new Sprite2D
                {
                    Texture = ResourceLoader.Load<Texture2D>("res://assets/phaser_fx/aura_circle.webp"),
                    GlobalPosition = GlobalPosition + Vector2.Up * 16f,
                    Scale = Vector2.One * 0.2f,
                    ZIndex = 6,
                    Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
                    Modulate = new Color(1.0f, 0.45f, 0.30f, 0.92f),
                };
                parent.AddChild(wave);
                var tw = wave.CreateTween();
                tw.SetParallel(true);
                tw.TweenProperty(wave, "scale", Vector2.One * 2.4f, 0.42f);
                tw.TweenProperty(wave, "modulate:a", 0f, 0.42f);
                tw.Chain().TweenCallback(Callable.From(wave.QueueFree));
            }
            SpawnHitSparks(GlobalPosition + Vector2.Up * 16f, new Color("ff7b54"), 24, 320f);
        }

        int originDmg = Math.Max(45, (int)Math.Round(BaseAtk * 3.2 * Swordsmanship.CurrentRageMultiplier));
        foreach (var target in GetOverlappingTargets(260f))
        {
            var st = StatusEffects.ApplyStatus(target.CurrentStatuses, StatusKey.Bleed, 2);
            st = StatusEffects.ApplyStatus(st, StatusKey.Mark, 1);
            Vector2 kb = (target.ActorPosition - GlobalPosition).Normalized() * 320f;
            HitEffect(target, true);
            target.ApplyCombatHit(originDmg, kb, st, null, true);
            EmitSignal(SignalName.HitLanded, originDmg, true);
        }
    }
}
