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
    private ProgressBar _hpBar = null!;
    private float _bleedTickAccum;
    private float _flashTimer;
    private float _animTimer;
    private int _animCol;
    private EnemyState _lastVisualState = EnemyState.Idle;

    public Vector2 ActorPosition => GlobalPosition;
    public bool IsAlive => CurrentHp > 0;
    public bool IsInCounterWindow => Ai.State == EnemyState.Recover;
    public IReadOnlyList<ActiveStatus> CurrentStatuses => _statuses;

    public DefenderStats CurrentDefenderStats => new(
        FlatDefense: Ai.Spec.FlatDefense,
        DefensePercent: Ai.Spec.Archetype == EnemyArchetype.CursedWarden && Ai.State == EnemyState.Approach
            ? Math.Min(0.65, Ai.Spec.DefensePercent + 0.25)
            : Ai.Spec.DefensePercent
    );

    public void Configure(EnemyArchetype archetype, int stageLevel = 1, bool isBossSummon = false)
    {
        Archetype = archetype;
        ArchetypeIndex = (int)archetype;
        IsBossSummon = isBossSummon;
        Ai = new EnemyAiMachine(archetype);
        double levelScale = 1.0 + Math.Max(0, stageLevel - 1) * 0.08;
        MaxHp = Math.Max(45, (int)Math.Round(Ai.Spec.MaxHp * levelScale));
        CurrentHp = MaxHp;
    }

    public override void _Ready()
    {
        AddToGroup("enemies");
        MotionMode = MotionModeEnum.Floating;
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

        double speedMult = StatusEffects.MoveSpeedMultiplier(_statuses);
        Velocity = new Vector2((float)(decision.MoveX * speedMult), (float)(decision.MoveY * speedMult));
        MoveAndSlide();

        var lockDir = new Vector2((float)Ai.LockedDirX, (float)Ai.LockedDirY);
        _telegraph.UpdateTelegraph(
            decision.ActiveTelegraph,
            decision.TelegraphProgress01,
            (float)Ai.Spec.AreaRadiusPx,
            lockDir,
            decision.State == EnemyState.Recover
        );

        if (decision.ExecutedAttack && CombatPath.Clear(this, player.GlobalPosition))
        {
            ExecuteArchetypeAttack(player, lockDir);
        }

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
        Velocity = knockback * 0.45f;
        MoveAndSlide();
        _flashTimer = 0.12f;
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
    /// 언더테일 감성 교감/자비(ACT · MERCY):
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
                pacified ? "♥ 화해!" : $"♥ 교감 ({EmpathyLevel}/2)",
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
        int dmg = TrainingRat ? 1 : Math.Max(1, (int)Math.Round(Ai.Spec.BaseAtk * atkMult));

        if (Archetype == EnemyArchetype.Dokkaebi)
        {
            for (int i = -1; i <= 1; i++)
            {
                var proj = new Projectile2D
                {
                    GlobalPosition = GlobalPosition,
                    Velocity = lockDir.Rotated(i * 0.28f) * 290f,
                    Damage = dmg,
                    CoreColor = new Color(0.55f, 0.90f, 0.45f),
                };
                GetParent()?.AddChild(proj);
            }
            return;
        }

        float hitRadius = Archetype == EnemyArchetype.CursedWarden ? (float)Ai.Spec.AreaRadiusPx : 78f;
        if (player.GlobalPosition.DistanceTo(GlobalPosition) <= hitRadius)
        {
            player.ReceiveThreat(dmg, lockDir * 190f, this);
        }
    }

    private void ApplyRawDamage(int amount)
    {
        CurrentHp = Math.Max(0, CurrentHp - Math.Max(1, amount));
        _hpBar.Value = CurrentHp;
        if (CurrentHp <= 0)
        {
            AudioManager.Instance?.PlaySfx("res://assets/audio/sfx_die.ogg", -5f);
            EmitSignal(SignalName.Defeated, this);
            QueueFree();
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

        if (Ai.State == EnemyState.ExecuteAttack)
        {
            _sprite.Scale = new Vector2(1.36f, 1.16f);
            _sprite.Position = Vector2.Zero;
        }
        else if (Ai.State is EnemyState.Approach or EnemyState.Retreat)
        {
            _sprite.Scale = new Vector2(1.25f, 1.25f);
            _sprite.Position = new Vector2(0f, (_animCol % 2 == 1) ? -2.2f : 0f);
        }
        else
        {
            _sprite.Scale = new Vector2(1.25f, 1.25f);
            _sprite.Position = Vector2.Zero;
        }

        if (_flashTimer > 0f)
        {
            _flashTimer -= delta;
            _sprite.Modulate = new Color(1.6f, 0.85f, 0.85f);
        }
        else
        {
            _sprite.Modulate = Colors.White;
        }
    }
}
