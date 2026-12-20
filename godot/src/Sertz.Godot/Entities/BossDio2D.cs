using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Combat;
using Sertz.Godot.Autoload;
using Sertz.Godot.World;

namespace Sertz.Godot.Entities;

/// <summary>
/// 보스 [디오] 2페이즈 네이티브 Godot CharacterBody2D 컨트롤러.
/// - dio.png (256x256, 4x4 스프라이트 시트) 사용
/// - Phase 1 (데스크니스 검술) → Phase 2 (다크니스 크리스탈 해방)
/// - 저스트 회피 성공 시 반격 윈도우가 확장되고 황금 링으로 시각화된다.
/// </summary>
public partial class BossDio2D : CharacterBody2D, IDamageableActor
{
    [Signal] public delegate void BossStatsChangedEventHandler(string bossName, int hp, int maxHp, int phase, string patternName, bool counterOpen);
    [Signal] public delegate void Phase2EnteredEventHandler();
    [Signal] public delegate void BossDefeatedEventHandler();

    public BossDioAi Ai { get; } = new();
    public int MaxHp { get; } = BossDioAi.BaseMaxHp;
    public int CurrentHp { get; private set; } = BossDioAi.BaseMaxHp;
    public double BaseAtk { get; } = 28.0;

    private IReadOnlyList<ActiveStatus> _statuses = [];
    private Sprite2D _sprite = null!;
    private TelegraphRing2D _telegraph = null!;
    private BossStateChartBridge? _stateChart;
    private float _bleedTickAccum;
    private float _flashTimer;
    private float _animTimer;
    private int _animCol;
    private DioActionState _lastVisualState = DioActionState.Reposition;

    public Vector2 ActorPosition => GlobalPosition;
    public bool IsAlive => CurrentHp > 0;
    public bool IsInCounterWindow => Ai.State == DioActionState.CounterWindow;
    public string ActiveStateChartAction => _stateChart?.ActiveActionState ?? "Chase";
    public IReadOnlyList<ActiveStatus> CurrentStatuses => _statuses;
    public DefenderStats CurrentDefenderStats => new(FlatDefense: 6, DefensePercent: Ai.Phase == DioPhase.Phase2DarknessCrystal ? 0.22 : 0.16);

    public override void _Ready()
    {
        AddToGroup("enemies");
        MotionMode = MotionModeEnum.Floating;
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _sprite.Position = Vector2.Zero;
        _sprite.Offset = new Vector2(0, -86);
        _sprite.Scale = Vector2.One * 0.65f;
        _sprite.TextureFilter = TextureFilterEnum.Nearest;
        StoryWorld.AddShadow(this, new Vector2(0.84f, 0.50f));
        if (GameState.Instance?.RunMode == GameRunMode.StoryCampaign)
            GetNode<CollisionShape2D>("CollisionShape2D").Shape = new CircleShape2D { Radius = 30 };
        _telegraph = GetNode<TelegraphRing2D>("TelegraphRing2D");
        _stateChart = BossStateChartBridge.Attach(this);
        EmitBossStats("");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsAlive) return;

        int deltaMs = Math.Max(1, (int)Math.Round(delta * 1000.0));
        _statuses = StatusEffects.TickStatuses(_statuses, deltaMs);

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
        var tick = Ai.Tick(deltaMs, CurrentHp, MaxHp, toPlayer.X, toPlayer.Y);

        if (tick.EnteredPhase2ThisTick)
        {
            AudioManager.Instance?.PlaySfx("res://assets/audio/sfx_roar.ogg", -1f);
            if (GetParent() is Node p2Parent)
            {
                CombatSlashTrail2D.SpawnShockwave(p2Parent, GlobalPosition, new Color(0.88f, 0.28f, 0.72f, 0.92f), 32f, 4.2f, 0.42f);
            }
            EmitSignal(SignalName.Phase2Entered);
        }

        double speedMult = StatusEffects.MoveSpeedMultiplier(_statuses);
        Velocity = new Vector2((float)(tick.MoveX * speedMult), (float)(tick.MoveY * speedMult));
        MoveAndSlide();

        var lockDir = new Vector2((float)Ai.LockedDirX, (float)Ai.LockedDirY);
        var activeShape = tick.State == DioActionState.Telegraph && tick.ActivePattern is not null
            ? tick.ActivePattern.Shape
            : TelegraphShape.None;

        _telegraph.UpdateTelegraph(
            activeShape,
            tick.IsCounterWindowOpen ? (double)Ai.StateTimerMs / Ai.CounterDurationMs : tick.TelegraphProgress01,
            (float)(tick.ActivePattern?.RadiusPx ?? 110.0),
            lockDir,
            tick.IsCounterWindowOpen, (float)(tick.ActivePattern?.RangePx ?? 0), fanHalf: 2
        );

        if (tick.ExecutedAttack && tick.ActivePattern is not null && CombatPath.Clear(this, player.GlobalPosition))
        {
            ExecuteBossPattern(player, tick.ActivePattern, lockDir);
        }

        _stateChart?.Sync(
            (int)Ai.Phase,
            MapStateChartAction(tick.State),
            (double)CurrentHp / Math.Max(1, MaxHp),
            tick.IsCounterWindowOpen,
            tick.ActivePattern?.Name ?? ""
        );
        UpdateVisuals((float)delta, toPlayer, tick.State);
        EmitBossStats(tick.ActivePattern?.Name ?? "");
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
        Velocity = knockback * 0.15f;
        MoveAndSlide();
        _flashTimer = 0.10f;
        if (GetParent() is Node p)
        {
            FloatingPopup2D.Spawn(
                p,
                GlobalPosition + new Vector2((float)GD.RandRange(-24.0, 24.0), -64f),
                isCritical ? $"{totalDamage}!" : $"{totalDamage}",
                isCritical ? new Color("ffe169") : new Color("fff4e8"),
                isCritical ? 24 : 18);
        }
        ApplyRawDamage(totalDamage);
    }

    public void NotifyPerfectDodged()
    {
        Ai.OnPlayerPerfectDodged(500);
        if (GetParent() is Node counterParent)
        {
            CombatSlashTrail2D.SpawnShockwave(counterParent, GlobalPosition, new Color(0.95f, 0.80f, 0.36f, 0.90f), 26f, 3.0f, 0.28f);
        }
        EmitBossStats(Ai.ActivePattern?.Name ?? "반격 기회!");
    }

    private void ExecuteBossPattern(HaruPlayer2D player, DioPatternSpec pattern, Vector2 lockDir)
    {
        double atkMult = StatusEffects.AttackMultiplierFromStatuses(_statuses);
        int dmg = Math.Max(1, (int)Math.Round(BaseAtk * pattern.DamageMultiplier * atkMult));

        if (pattern.Id == DioPatternId.ThoughtWave)
        {
            for (int i = -2; i <= 2; i++)
            {
                var proj = new Projectile2D
                {
                    GlobalPosition = GlobalPosition,
                    Velocity = lockDir.Rotated(i * AttackZone.ProjectileSpacing) * 320f,
                    Damage = dmg,
                    CoreColor = new Color(0.85f, 0.22f, 0.45f),
                };
                GetParent()?.AddChild(proj);
            }
            return;
        }

        var delta = player.GlobalPosition - GlobalPosition;
        if (AttackZone.Contains(pattern.Shape, lockDir.Dot(delta), lockDir.Cross(delta), pattern.RadiusPx, pattern.RangePx))
        {
            player.ReceiveThreat(dmg, lockDir * 260f, this, pattern.Shape);
        }
    }

    private void ApplyRawDamage(int amount)
    {
        CurrentHp = Math.Max(0, CurrentHp - Math.Max(1, amount));
        EmitBossStats(Ai.ActivePattern?.Name ?? "");
        if (CurrentHp <= 0)
        {
            _stateChart?.NotifyDefeated();
            AudioManager.Instance?.PlaySfx("res://assets/audio/sfx_bossdie.ogg", -1f);
            EmitSignal(SignalName.BossDefeated);
            QueueFree();
        }
    }

    private void UpdateVisuals(float delta, Vector2 toPlayer, DioActionState state)
    {
        if (state != _lastVisualState)
        {
            _lastVisualState = state;
            _animCol = 0;
            _animTimer = 0f;
        }

        float stepDur = state is DioActionState.Executing or DioActionState.Telegraph ? 0.11f : 0.18f;
        _animTimer += delta;
        if (_animTimer >= stepDur)
        {
            _animTimer = 0f;
            if (state is DioActionState.Executing or DioActionState.Telegraph)
                _animCol = Math.Min(3, _animCol + 1);
            else
                _animCol = (_animCol + 1) % 4;
        }

        int row = state switch
        {
            DioActionState.Reposition => 1,
            DioActionState.Executing => 2,
            DioActionState.Telegraph or DioActionState.PhaseTransition => 3,
            _ => 0,
        };

        _sprite.FlipH = toPlayer.X < 0;
        _sprite.FrameCoords = new Vector2I(_animCol, row);
        _sprite.Position = state == DioActionState.Reposition
            ? new Vector2(0f, (_animCol % 2 == 1) ? -2.5f : 0f)
            : Vector2.Zero;

        if (_flashTimer > 0f)
        {
            _flashTimer -= delta;
            _sprite.Modulate = new Color(1.7f, 0.9f, 0.9f);
        }
        else if (Ai.Phase == DioPhase.Phase2DarknessCrystal)
        {
            _sprite.Modulate = new Color(1.05f, 0.72f, 1.15f);
        }
        else
        {
            _sprite.Modulate = Colors.White;
        }
    }

    private static string MapStateChartAction(DioActionState state) => state switch
    {
        DioActionState.Telegraph => "Telegraph",
        DioActionState.Executing => "Executing",
        DioActionState.CounterWindow => "CounterWindow",
        DioActionState.PhaseTransition => "PhaseTransition",
        _ => "Chase",
    };

    private void EmitBossStats(string patternName)
    {
        EmitSignal(
            SignalName.BossStatsChanged,
            "디오 — 다크니스 크리스탈의 계약자",
            CurrentHp,
            MaxHp,
            (int)Ai.Phase,
            Ai.State == DioActionState.Telegraph ? patternName : "",
            Ai.State == DioActionState.CounterWindow
        );
    }
}
