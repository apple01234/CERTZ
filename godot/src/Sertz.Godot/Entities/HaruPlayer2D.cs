using Godot;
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
/// - 자체 제작 haru.png (96x96 스프라이트 시트) 사용
/// </summary>
public partial class HaruPlayer2D : CharacterBody2D
{
    [Signal] public delegate void StatsChangedEventHandler(int hp, int maxHp, int shield, double swordAura, double resonance, bool berserker);
    [Signal] public delegate void PerfectDodgedEventHandler();
    [Signal] public delegate void ImpactRequestedEventHandler(int hitstopMs, double cameraTrauma, double flashAlpha);
    [Signal] public delegate void PlayerDefeatedEventHandler();
    [Signal] public delegate void HitLandedEventHandler(int damage, bool isCritical);

    [Export] public float BaseMoveSpeed { get; set; } = 245f;
    [Export] public float DashSpeed { get; set; } = 690f;
    [Export] public int BaseMaxHp { get; set; } = 220;
    [Export] public double BaseAtk { get; set; } = 42.0;

    public ActionCombatController Combat { get; } = new();
    public HaruSwordsmanship Swordsmanship { get; } = new();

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
    private float _animTimer;
    private int _animFrame;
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
        _sprite.Offset = new Vector2(0, -36);
        _sprite.TextureFilter = TextureFilterEnum.Nearest;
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

            if (profile?.DashAppliesShock == true)
            {
                ApplyDashShockToNearbyEnemies();
            }
        }

        if (step.AttackStarted && step.ActiveComboHit is not null)
        {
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
            _hitAppliedThisSwing = true;
            PerformComboHitCheck(Combat.CurrentComboSpec);
        }

        UpdateMovementAndSprite((float)delta);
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

    public void ReceiveThreat(int rawDamage, Vector2 knockback, IDamageableActor? attacker = null)
    {
        if (CurrentHp <= 0) return;

        var profile = GameState.Instance?.BuildProfile;
        var perfect = Combat.EvaluateIncomingThreat(profile?.ExtraPerfectDodgeWindowMs ?? 0);
        if (perfect.Triggered)
        {
            Swordsmanship.AddResources(perfect.SwordAuraGain, perfect.ResonanceGain);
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
        int dmg = Math.Max(1, (int)Math.Round(rawDamage * takenMult, MidpointRounding.AwayFromZero));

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

    private void PollInputs()
    {
        if (Input.IsActionJustPressed("attack"))
        {
            if (Input.IsMouseButtonPressed(MouseButton.Left) && !OS.HasFeature("android") && !OS.HasFeature("ios"))
            {
                Vector2 toMouse = GetGlobalMousePosition() - GlobalPosition;
                if (toMouse.LengthSquared() > 144f)
                {
                    Facing = toMouse.Normalized();
                }
            }
            Combat.QueueInput(CombatActionType.Attack);
        }
        if (Input.IsActionJustPressed("dash")) Combat.QueueInput(CombatActionType.Dash);
        if (Input.IsActionJustPressed("skill_1")) Combat.QueueInput(CombatActionType.Skill1);
        if (Input.IsActionJustPressed("skill_2")) Combat.QueueInput(CombatActionType.Skill2);
        if (Input.IsActionJustPressed("skill_3")) Combat.QueueInput(CombatActionType.Skill3);
        if (Input.IsActionJustPressed("skill_4")) Combat.QueueInput(CombatActionType.Skill4);

        if (Input.IsActionJustPressed("awaken") && Swordsmanship.TryAwakenBerserker())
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

        foreach (var target in targets)
        {
            var statuses = target.CurrentStatuses;
            if (profile?.BasicComboAppliesBleed == true)
            {
                statuses = StatusEffects.ApplyStatus(statuses, StatusKey.Bleed, 1);
            }
            if (spec.Step == 3 && profile?.ChillOnComboFinisher == true)
            {
                statuses = StatusEffects.ApplyStatus(statuses, StatusKey.Chill, 2);
            }

            var stats = GameState.Instance?.GetEffectiveCombatStats();
            double baseCrit = stats?.CritRate ?? 0.15;
            double critChance = baseCrit + StatusEffects.CritChanceBonus(statuses) + (Combat.IsCounterEmpowered ? 0.35 : 0.0);
            bool isCrit = GD.Randf() < critChance;

            var input = new DamageInput(
                AtkTotal: BaseAtk,
                SkillMultiplier: spec.DamageMultiplier,
                IsSkill: false,
                RageMultiplier: Swordsmanship.CurrentRageMultiplier,
                RelicAdditiveBonus: profile?.AdditiveSkillBonus ?? 0.0,
                RelicMultiplicativeBonus: profile?.MultiplicativeDamage ?? 1.0,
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

        Swordsmanship.AddResources(spec.SwordAuraGain, 4.0 * targets.Count);
        EmitImpact(spec.HitstopMs, spec.CameraTrauma, 0.20, spec.KnockbackForce);
    }

    private void ExecuteSkill(CombatActionType action)
    {
        var skillId = action switch
        {
            CombatActionType.Skill1 => HaruSkillId.CrimsonSlash,
            CombatActionType.Skill2 => HaruSkillId.StarlightBrand,
            CombatActionType.Skill3 => HaruSkillId.ResonanceDetonate,
            _ => HaruSkillId.Issen,
        };

        float reach = skillId == HaruSkillId.Issen ? 220f : 145f;
        var targets = GetOverlappingTargets(reach);
        var profile = GameState.Instance?.BuildProfile;

        if (targets.Count == 0) return;

        bool first = true;
        foreach (var target in targets)
        {
            var outcome = first
                ? Swordsmanship.TryCastSkill(
                    id: skillId,
                    attackerAtk: BaseAtk,
                    baseCritChance: 0.18 + (Combat.IsCounterEmpowered ? 0.35 : 0.0),
                    critDamageMult: 1.75 + (profile?.CritDamageBonus ?? 0.0),
                    targetStatuses: target.CurrentStatuses,
                    defender: target.CurrentDefenderStats,
                    relicAdditiveBonus: profile?.AdditiveSkillBonus ?? 0.0,
                    relicMultiplicativeBonus: profile?.MultiplicativeDamage ?? 1.0,
                    synergyPowerMultiplier: profile?.SynergyPowerMultiplier ?? 1.0,
                    preserveOneBleed: profile?.PreserveOneBleedOnDetonate ?? false,
                    extraChainTargets: profile?.ExtraChainTargets ?? 0,
                    isCounterWindow: target.IsInCounterWindow || Combat.IsCounterEmpowered,
                    critRoll01: GD.Randf())
                : null;

            if (first && (outcome is null || !outcome.Succeeded))
            {
                return;
            }

            if (first)
            {
                // Spend aura and start the cooldown before moving or playing the cue.
                bool issen = skillId == HaruSkillId.Issen;
                if (issen) MoveAndCollide(Facing * 120f);
                AudioManager.Instance?.PlaySfx(issen ? "res://assets/audio/skl_iainuki1.ogg" : "res://assets/audio/skl_dark1.ogg", -3f);
                StrikeEffect("double-slash", GlobalPosition + Facing * 56 + Vector2.Up * 22, 164, 108, 25, 175, .28);
                first = false;
            }
            var dmg = outcome?.Damage?.FinalDamage ?? (int)Math.Round(BaseAtk * 1.4);
            var statuses = outcome?.UpdatedTargetStatuses ?? target.CurrentStatuses;
            var syn = outcome?.Synergy;
            Vector2 kb = (target.ActorPosition - GlobalPosition).Normalized() * 240f;

            HitEffect(target, syn != null || outcome?.Damage?.IsCritical == true);
            target.ApplyCombatHit(dmg, kb, statuses, syn, outcome?.Damage?.IsCritical ?? false);
            EmitSignal(SignalName.HitLanded, dmg + (syn?.BonusDamage ?? 0), (outcome?.Damage?.IsCritical ?? false) || syn is not null);

            if (syn is not null)
            {
                GameState.Instance?.NotifySynergy(syn.DisplayName, syn.Subtitle, syn.BonusDamage);
                EmitImpact(syn.HitstopMs, syn.CameraTrauma, 0.55, 260);
            }
            else
            {
                EmitImpact(45, 0.28, 0.30, 220);
            }
        }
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
        foreach (var target in GetOverlappingTargets(130f))
        {
            var shocked = StatusEffects.ApplyStatus(target.CurrentStatuses, StatusKey.Shock, 1);
            target.ApplyCombatHit(4, Vector2.Zero, shocked, null, false);
        }
    }

    private List<IDamageableActor> GetOverlappingTargets(float maxDistancePx)
    {
        var results = new List<IDamageableActor>();
        foreach (var node in GetTree().GetNodesInGroup("enemies"))
        {
            if (node is IDamageableActor actor && actor.IsAlive)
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

        // haru.png 4x4 (96x96) 스프라이트 시트: 4스텝 자연 보행 + 호흡 + 공격/대시/경직 포즈
        bool moving = Velocity.LengthSquared() > 25f;
        bool attacking = Combat.Phase is CombatPhase.AttackActive or CombatPhase.AttackStartup;
        bool staggered = Combat.Phase == CombatPhase.Staggered;
        bool dashing = Combat.Phase == CombatPhase.Dashing;

        _smoothClock += delta;
        float frameInterval = moving ? 0.085f : 0.28f;
        _animTimer += delta;
        if (_animTimer >= frameInterval)
        {
            _animTimer = 0f;
            _animFrame = (_animFrame + 1) % 4;
        }

        int row = Math.Abs(Facing.X) >= Math.Abs(Facing.Y) ? 1 : (Facing.Y < 0 ? 2 : 0);
        int col = moving
            ? (_animFrame switch { 0 => 0, 1 => 2, 2 => 1, _ => 3 })
            : (_animFrame % 2);

        if (staggered)
        {
            row = 3;
            col = 2;
        }
        else if (attacking)
        {
            row = 3;
            col = Combat.Phase == CombatPhase.AttackStartup ? 1 : 3;
        }

        _sprite.FlipH = (row == 1 || row == 3) && Facing.X < 0;
        _sprite.FrameCoords = new Vector2I(col, row);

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

    private static Vector2 ReadMoveInput()
    {
        Vector2 v = Input.GetVector("move_left", "move_right", "move_up", "move_down");
        return v.LengthSquared() > 1f ? v.Normalized() : v;
    }

    private void OnRelicProfileUpdated()
    {
        if (_nameplate != null) RefreshNameplate();
        var gs = GameState.Instance;
        var stats = gs?.GetEffectiveCombatStats();
        int baseHp = stats?.MaxHp ?? BaseMaxHp;
        BaseAtk = stats?.Attack ?? BaseAtk;
        BaseMoveSpeed = (float)(245.0 * (stats?.SpeedMultiplier ?? 1.0));

        double mult = gs?.BuildProfile.MaxHpMultiplier ?? 1.0;
        int prevMax = MaxHp;
        MaxHp = Math.Max(80, (int)Math.Round(baseHp * mult));
        if (MaxHp > prevMax && CurrentHp > 0)
        {
            CurrentHp += (MaxHp - prevMax);
        }
        CurrentHp = Math.Clamp(CurrentHp, 0, MaxHp);
        EmitStats();
    }

    private void EmitImpact(int hitstopMs, double trauma, double flashAlpha, double knockback)
    {
        var acc = AccessibilitySettings.Instance?.Current ?? new AccessibilityConfig();
        var fb = Combat.TriggerImpact(hitstopMs, trauma, flashAlpha, knockback, acc);
        EmitSignal(SignalName.ImpactRequested, fb.HitstopMs, fb.CameraTrauma, fb.FlashAlpha);
    }

    private void EmitStats()
    {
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
        GameState.Instance?.NotifySynergy("★ 각성 — 무명의 고대검 해방!", "6차 오리진 공명 파동 · 주변 적 출혈+낙인 동시 부여", (int)Math.Round(BaseAtk * 3.2));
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
