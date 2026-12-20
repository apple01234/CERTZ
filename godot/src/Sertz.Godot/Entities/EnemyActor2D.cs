using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Combat;
using Sertz.Godot.Autoload;
using Sertz.Godot.World;

namespace Sertz.Godot.Entities;

/// <summary>
/// 일반 적 3역할 네이티브 Godot CharacterBody2D:
/// 사념체(돌진) / 도깨비(원거리 탄막) / 저주받은 파수꾼(방어·영역장악).
/// </summary>
public partial class EnemyActor2D : CharacterBody2D, IDamageableActor
{
    [Signal] public delegate void DefeatedEventHandler(EnemyActor2D actor);

    [Export] public int ArchetypeIndex { get; set; }

    public EnemyArchetype Archetype { get; private set; }
    public EnemyAiMachine Ai { get; private set; } = null!;
    public int MaxHp { get; private set; }
    public int CurrentHp { get; private set; }
    public bool IsBossSummon { get; private set; }
    public bool TrainingRat { get; set; }
    public bool ThoughtSkin { get; set; }

    private Texture2D[]? _ratFrames;

    private IReadOnlyList<ActiveStatus> _statuses = [];
    private Sprite2D _sprite = null!;
    private TelegraphRing2D _telegraph = null!;
    private Node? _beehaveBridge;
    private ProgressBar _hpBar = null!;
    private Label? _statusLabel;
    private float _bleedTickAccum;
    private float _flashTimer;
    private float _animTimer;
    private float _smoothClock;
    private int _animCol;
    private EnemyState _lastVisualState = EnemyState.Idle;
    private Vector2 _knockbackVel;
    private bool _dying;

    public Vector2 ActorPosition => GlobalPosition;
    public bool IsAlive => CurrentHp > 0 && !_dying;
    public bool IsInCounterWindow => Ai.State == EnemyState.Recover;
    public string ActiveTactic => _beehaveBridge is not null ? _beehaveBridge.Get("active_tactic").AsString() : "PATROL";
    public IReadOnlyList<ActiveStatus> CurrentStatuses => _statuses;

    public DefenderStats CurrentDefenderStats
    {
        get
        {
            double baseDef = Ai.Spec.Archetype == EnemyArchetype.CursedWarden && Ai.State == EnemyState.Approach
                ? Math.Min(0.65, Ai.Spec.DefensePercent + 0.25)
                : Ai.Spec.DefensePercent;
            double tacticBonus = ActiveTactic switch
            {
                "GUARD_ZONE" => 0.12,
                "DESPERATE_PRESS" => -0.05,
                _ => 0.0,
            };
            return new DefenderStats(
                FlatDefense: Ai.Spec.FlatDefense,
                DefensePercent: Math.Clamp(baseDef + tacticBonus, 0.0, 0.72)
            );
        }
    }

    private double _damageScale = 1;

    public void Configure(EnemyArchetype archetype, int stageLevel = 1, bool isBossSummon = false,
        Core.Progression.WorldTierSpec? tier = null)
    {
        Archetype = archetype;
        ArchetypeIndex = (int)archetype;
        IsBossSummon = isBossSummon;
        Ai = new EnemyAiMachine(archetype);
        double levelScale = 1.0 + Math.Max(0, stageLevel - 1) * 0.08;
        _damageScale = tier?.DamageMultiplier ?? 1;
        MaxHp = Math.Max(45, (int)Math.Round(Ai.Spec.MaxHp * levelScale * (tier?.HpMultiplier ?? 1)));
        CurrentHp = MaxHp;
    }

    public override void _Ready()
    {
        AddToGroup("enemies");
        MotionMode = MotionModeEnum.Floating;
        SafeMargin = 0.08f;
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _sprite.Position = Vector2.Zero;
        _sprite.Offset = new Vector2(0, -26);
        _sprite.TextureFilter = TextureFilterEnum.Nearest;
        StoryWorld.AddShadow(this);
        _telegraph = GetNode<TelegraphRing2D>("TelegraphRing2D");
        _hpBar = GetNode<ProgressBar>("HpBar");

        if (Ai is null)
        {
            Configure((EnemyArchetype)Math.Clamp(ArchetypeIndex, 0, 2));
        }

        string texPath = (ThoughtSkin ? EnemyArchetype.Thought : Archetype) switch
        {
            EnemyArchetype.Thought => "res://assets/sprites/thought.png",
            EnemyArchetype.Dokkaebi => "res://assets/sprites/dokkaebi.png",
            _ => "res://assets/sprites/deckhand.png",
        };
        if (TrainingRat)
        {
            CurrentHp = MaxHp = 45;
            _sprite.Hframes = _sprite.Vframes = 1;
            _sprite.Offset = new Vector2(0, -24);
            _ratFrames = new[] { "idle0", "idle1", "run0", "run1", "atk0", "atk0", "run2", "run3" }
                .Select(frame => GD.Load<Texture2D>($"res://assets/story/lil_rat_{frame}.png")).ToArray();
            _sprite.Texture = _ratFrames[0];
        }
        else if (ResourceLoader.Exists(texPath))
        {
            _sprite.Texture = ResourceLoader.Load<Texture2D>(texPath);
        }

        _hpBar.OffsetTop = -76;
        _hpBar.OffsetBottom = -68;
        _hpBar.MaxValue = MaxHp;
        _hpBar.Value = CurrentHp;
        _statusLabel = new Label
        {
            Position = new Vector2(-90, -96),
            Size = new Vector2(180, 18),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 5,
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 11);
        _statusLabel.AddThemeColorOverride("font_color", new Color("ffd166"));
        _statusLabel.AddThemeColorOverride("font_outline_color", new Color("100c18"));
        _statusLabel.AddThemeConstantOverride("outline_size", 4);
        AddChild(_statusLabel);
        const string btPath = "res://src/Sertz.Godot/Ai/SertzEnemyBehaviorTree.gd";
        if (ResourceLoader.Exists(btPath) && ResourceLoader.Load<GDScript>(btPath) is { } btScript)
        {
            _beehaveBridge = new Node { Name = "BeehaveBridge" };
            _beehaveBridge.SetScript(btScript);
            AddChild(_beehaveBridge);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsAlive) return;

        int deltaMs = Math.Max(1, (int)Math.Round(delta * 1000.0));
        _statuses = StatusEffects.TickStatuses(_statuses, deltaMs);

        // 출혈 지속 피해
        _bleedTickAccum += (float)delta;
        if (_bleedTickAccum >= 1.0f)
        {
            _bleedTickAccum -= 1.0f;
            int bleedDmg = StatusEffects.BleedDamagePerSecond(_statuses, 42.0);
            if (bleedDmg > 0) ApplyRawDamage(bleedDmg);
            if (!IsAlive) return;
        }

        var player = GetTree().GetFirstNodeInGroup("player") as HaruPlayer2D;
        if (player is null || player.CurrentHp <= 0) return;

        Vector2 toPlayer = CombatPath.Pursuit(this, player.GlobalPosition);
        bool isStunned = StatusEffects.Aggregate(_statuses).GetValueOrDefault(StatusKey.Stun, 0) > 0;
        var decision = Ai.Tick(deltaMs, toPlayer.X, toPlayer.Y, isStunned);
        _beehaveBridge?.Call(
            "sync_blackboard",
            (float)CurrentHp / Math.Max(1, MaxHp),
            toPlayer.Length(),
            isStunned,
            (int)Archetype
        );

        double speedMult = StatusEffects.MoveSpeedMultiplier(_statuses);
        string tactic = ActiveTactic;
        double tacticSpeedMult = tactic switch
        {
            "DESPERATE_PRESS" => 1.18,
            "AGGRO_CHARGE" => 1.10,
            "GUARD_ZONE" => 0.85,
            _ => 1.0,
        };
        Vector2 tacticalSteer = Vector2.Zero;
        if (tactic == "KITE_VOLLEY" && decision.State is EnemyState.Approach or EnemyState.Idle && toPlayer.LengthSquared() > 1f)
        {
            Vector2 dir = toPlayer.Normalized();
            Vector2 perp = new(-dir.Y, dir.X);
            float strafeSign = (GetInstanceId() % 2 == 0) ? 1f : -1f;
            tacticalSteer = (-dir * 58f) + (perp * strafeSign * 42f);
        }
        _knockbackVel = _knockbackVel.MoveToward(Vector2.Zero, 950f * (float)delta);
        Velocity = new Vector2(
            (float)(decision.MoveX * speedMult * tacticSpeedMult),
            (float)(decision.MoveY * speedMult * tacticSpeedMult)
        ) + tacticalSteer + _knockbackVel;
        if (!decision.ExecutedAttack) MoveAndSlide();

        var lockDir = new Vector2((float)Ai.LockedDirX, (float)Ai.LockedDirY);
        _telegraph.UpdateTelegraph(
            decision.ActiveTelegraph,
            IsInCounterWindow ? (double)Ai.StateTimerMs / Ai.Spec.RecoverMs : decision.TelegraphProgress01,
            (float)Ai.Spec.AreaRadiusPx,
            lockDir,
            decision.State == EnemyState.Recover, (float)Ai.Spec.AttackTriggerRange
        );

        if (decision.ExecutedAttack && CombatPath.Clear(this, player.GlobalPosition))
        {
            ExecuteArchetypeAttack(player, lockDir);
        }

        UpdateStatusBadge();
        UpdateVisuals((float)delta, toPlayer);
    }

    public void ApplyCombatHit(
        int damage,
        Vector2 knockback,
        IReadOnlyList<ActiveStatus> updatedStatuses,
        SynergyTriggerResult? synergy,
        bool isCritical)
    {
        if (!IsAlive) return;
        _statuses = updatedStatuses;
        int totalDamage = damage + (synergy?.BonusDamage ?? 0);
        _knockbackVel = knockback * 0.85f;
        _sprite.Scale = new Vector2(1.42f, 1.04f);
        _flashTimer = 0.10f;
        if (GetParent() is Node p)
        {
            FloatingPopup2D.Spawn(
                p,
                GlobalPosition,
                isCritical ? $"{totalDamage}!" : totalDamage.ToString(),
                isCritical ? new Color("ffe168") : new Color("ffffff"),
                isCritical ? 22 : 17
            );
        }
        ApplyRawDamage(totalDamage);
    }

    public int EmpathyLevel { get; private set; }

    /// <summary>
    /// 공명/교감 시스템:
    /// 2회 교감 또는 HP 45% 이하에서 교감 시 적과 화해하고 전투를 평화롭게 종료한다.
    /// </summary>
    public bool TryResonate()
    {
        if (!IsAlive) return false;
        EmpathyLevel++;
        _flashTimer = 0.22f;
        bool pacified = EmpathyLevel >= 2 || CurrentHp <= MaxHp * 0.45f;
        if (GetParent() is Node parent)
        {
            FloatingPopup2D.Spawn(
                parent,
                GlobalPosition,
                pacified ? "✦ 화해!" : $"✦ 교감 ({EmpathyLevel}/2)",
                new Color("ffe478"),
                pacified ? 22 : 17
            );
        }
        if (pacified)
        {
            CurrentHp = 0;
            _hpBar.Value = 0;
            AudioManager.Instance?.PlaySaveStarChime();
            EmitSignal(SignalName.Defeated, this);
            QueueFree();
            return true;
        }
        return false;
    }

    public void NotifyPerfectDodged()
    {
        // 반격 기회 연출 강조
        _flashTimer = 0.16f;
    }

    private void ExecuteArchetypeAttack(HaruPlayer2D player, Vector2 lockDir)
    {
        double atkMult = StatusEffects.AttackMultiplierFromStatuses(_statuses);
        double tacticAtkMult = ActiveTactic switch
        {
            "DESPERATE_PRESS" => 1.20,
            "GUARD_ZONE" => 0.90,
            _ => 1.0,
        };
        int dmg = TrainingRat ? 1 : Math.Max(1, (int)Math.Round(Ai.Spec.BaseAtk * atkMult * tacticAtkMult * _damageScale));

        if (Archetype == EnemyArchetype.Dokkaebi)
        {
            for (int i = -1; i <= 1; i++)
            {
                var proj = new Projectile2D
                {
                    GlobalPosition = GlobalPosition,
                    Velocity = lockDir.Rotated(i * AttackZone.ProjectileSpacing) * 290f,
                    Damage = dmg,
                    CoreColor = new Color(0.55f, 0.90f, 0.45f),
                };
                GetParent()?.AddChild(proj);
            }
            return;
        }

        var delta = player.GlobalPosition - GlobalPosition;
        if (AttackZone.Contains(Ai.Spec.TelegraphShape, lockDir.Dot(delta), lockDir.Cross(delta),
            Ai.Spec.AreaRadiusPx, Ai.Spec.AttackTriggerRange))
        {
            player.ReceiveThreat(dmg, lockDir * 190f, this, Ai.Spec.TelegraphShape);
        }
    }

    private void ApplyRawDamage(int amount)
    {
        CurrentHp = Math.Max(0, CurrentHp - Math.Max(1, amount));
        _hpBar.Value = CurrentHp;
        if (CurrentHp <= 0 && !_dying)
        {
            _dying = true;
            CollisionLayer = 0;
            CollisionMask = 0;
            AudioManager.Instance?.PlaySfx("res://assets/audio/sfx_die.ogg", -5f);
            EmitSignal(SignalName.Defeated, this);
            SpawnDeathBurst();
            var tw = CreateTween();
            tw.SetParallel(true);
            tw.TweenProperty(this, "scale", Vector2.One * 0.2f, 0.18f);
            tw.TweenProperty(this, "modulate:a", 0f, 0.18f);
            tw.Chain().TweenCallback(Callable.From(QueueFree));
        }
    }

    private void UpdateVisuals(float delta, Vector2 toPlayer)
    {
        if (Ai.State != _lastVisualState)
        {
            _lastVisualState = Ai.State;
            _animCol = 0;
            _animTimer = 0f;
        }

        float stepDur = Ai.State is EnemyState.Approach or EnemyState.Retreat ? 0.14f : 0.24f;
        _animTimer += delta;
        if (_animTimer >= stepDur)
        {
            _animTimer = 0f;
            _animCol = (_animCol + 1) % 4;
        }

        _sprite.FlipH = TrainingRat ? toPlayer.X > 0 : toPlayer.X < 0;
        // thought/dokkaebi/deckhand: idle 0–1, run 2–3 / 6–7, telegraph 4, strike 5.
        int frame = Ai.State switch
        {
            EnemyState.Telegraph => 4,
            EnemyState.ExecuteAttack => 5,
            EnemyState.Approach or EnemyState.Retreat => _animCol < 2 ? 2 + _animCol : 4 + _animCol,
            _ => _animCol % 2,
        };

        if (_ratFrames != null) _sprite.Texture = _ratFrames[frame];
        else _sprite.Frame = frame;

        _smoothClock += delta;
        Vector2 targetScale = new Vector2(1.25f, 1.25f);
        Vector2 targetPos = Vector2.Zero;

        if (Ai.State == EnemyState.ExecuteAttack)
        {
            targetScale = new Vector2(1.40f, 1.12f);
            targetPos = toPlayer.Normalized() * 5f;
        }
        else if (Ai.State == EnemyState.Telegraph)
        {
            float pulse = MathF.Sin(_smoothClock * 24f) * 0.08f;
            targetScale = new Vector2(1.18f - pulse, 1.32f + pulse);
        }
        else if (Ai.State is EnemyState.Approach or EnemyState.Retreat)
        {
            float stride = _smoothClock * 13.5f;
            float bob = -MathF.Abs(MathF.Sin(stride)) * 3.0f;
            float sq = MathF.Cos(stride * 2.0f) * 0.04f;
            targetScale = new Vector2(1.25f - sq, 1.25f + sq);
            targetPos = new Vector2(0f, bob);
        }
        else
        {
            float breath = MathF.Sin(_smoothClock * 3.0f) * 0.025f;
            targetScale = new Vector2(1.25f - breath, 1.25f + breath);
        }

        float blend = Mathf.Clamp(delta * 18f, 0f, 1f);
        _sprite.Scale = _sprite.Scale.Lerp(targetScale, blend);
        _sprite.Position = _sprite.Position.Lerp(targetPos, blend);

        if (_flashTimer > 0f)
        {
            _flashTimer -= delta;
            _sprite.Modulate = new Color(3.2f, 3.2f, 3.2f);
        }
        else
        {
            _sprite.Modulate = Colors.White;
        }
    }

    private void SpawnDeathBurst()
    {
        if (GetParent() is not Node parent) return;
        var burst = new CpuParticles2D
        {
            Position = GlobalPosition + Vector2.Up * 20f,
            Emitting = true,
            OneShot = true,
            Explosiveness = 1.0f,
            Amount = 14,
            Lifetime = 0.34f,
            Spread = 180f,
            InitialVelocityMin = 70f,
            InitialVelocityMax = 190f,
            Gravity = new Vector2(0f, 120f),
            ScaleAmountMin = 3f,
            ScaleAmountMax = 6f,
            Color = new Color("ff8fa3"),
            ZIndex = 6,
        };
        parent.AddChild(burst);
        GetTree().CreateTimer(0.55f).Timeout += () => { if (GodotObject.IsInstanceValid(burst)) burst.QueueFree(); };
    }

    private void UpdateStatusBadge()
    {
        if (_statusLabel is null) return;
        if (_statuses.Count == 0)
        {
            _statusLabel.Text = "";
            return;
        }
        var agg = StatusEffects.Aggregate(_statuses);
        var tags = new List<string>(4);
        if (agg.TryGetValue(StatusKey.Bleed, out int bleed) && bleed > 0) tags.Add($"출혈×{bleed}");
        if (agg.TryGetValue(StatusKey.Mark, out int mark) && mark > 0) tags.Add($"낙인×{mark}");
        if (agg.TryGetValue(StatusKey.Shock, out int shock) && shock > 0) tags.Add($"감전×{shock}");
        if (agg.TryGetValue(StatusKey.Chill, out int chill) && chill > 0) tags.Add($"냉기×{chill}");
        if (agg.TryGetValue(StatusKey.Stun, out int stun) && stun > 0) tags.Add("기절");
        _statusLabel.Text = string.Join(" · ", tags);
    }
}
