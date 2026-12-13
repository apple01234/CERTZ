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

    private IReadOnlyList<ActiveStatus> _statuses = [];
    private Sprite2D _sprite = null!;
    private TelegraphRing2D _telegraph = null!;
    private ProgressBar _hpBar = null!;
    private float _bleedTickAccum;
    private float _flashTimer;
    private float _animTimer;
    private int _animCol;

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
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _telegraph = GetNode<TelegraphRing2D>("TelegraphRing2D");
        _hpBar = GetNode<ProgressBar>("HpBar");

        if (Ai is null)
        {
            Configure((EnemyArchetype)Math.Clamp(ArchetypeIndex, 0, 2));
        }

        string texPath = Archetype switch
        {
            EnemyArchetype.Thought => "res://assets/sprites/thought.png",
            EnemyArchetype.Dokkaebi => "res://assets/sprites/dokkaebi.png",
            _ => "res://assets/sprites/deckhand.png",
        };
        if (ResourceLoader.Exists(texPath))
        {
            _sprite.Texture = ResourceLoader.Load<Texture2D>(texPath);
        }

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
        }

        var player = GetTree().GetFirstNodeInGroup("player") as HaruPlayer2D;
        if (player is null || player.CurrentHp <= 0) return;

        Vector2 toPlayer = player.GlobalPosition - GlobalPosition;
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

        if (decision.ExecutedAttack)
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
        ApplyRawDamage(totalDamage);
    }

    public void NotifyPerfectDodged()
    {
        // 반격 기회 연출 강조
        _flashTimer = 0.16f;
    }

    private void ExecuteArchetypeAttack(HaruPlayer2D player, Vector2 lockDir)
    {
        double atkMult = StatusEffects.AttackMultiplierFromStatuses(_statuses);
        int dmg = Math.Max(1, (int)Math.Round(Ai.Spec.BaseAtk * atkMult));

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
        _animTimer += delta;
        if (_animTimer >= 0.18f)
        {
            _animTimer = 0f;
            _animCol = (_animCol + 1) % 4;
        }

        _sprite.FlipH = toPlayer.X < 0;
        _sprite.FrameCoords = new Vector2I(_animCol, Ai.State == EnemyState.ExecuteAttack ? 1 : 0);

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
