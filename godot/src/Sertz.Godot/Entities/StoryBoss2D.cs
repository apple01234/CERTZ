using Godot;
using Sertz.Core.Ai;
using Sertz.Core.Combat;
using Sertz.Core.World;
using Sertz.Godot.Autoload;
using Sertz.Godot.World;

namespace Sertz.Godot.Entities;

/// <summary>
/// WorldData.json의 모든 정본 보스(해롤드·베로딘·라시온·페르온·스칼렛 3국면·데스크니스·그랜드 플레닛·스노리카)를
/// 단일 네이티브 CharacterBody2D로 구동하는 일반화 보스 컨트롤러.
/// </summary>
public partial class StoryBoss2D : CharacterBody2D, IDamageableActor
{
    [Signal] public delegate void BossStatsChangedEventHandler(string bossName, int hp, int maxHp, int phase, string patternName, bool counterOpen);
    [Signal] public delegate void BossPhaseChangedEventHandler(int newPhase);
    [Signal] public delegate void BossSummonRequestedEventHandler(Vector2 spawnPos);
    [Signal] public delegate void BossDefeatedEventHandler(string bossKey, bool repelOnly);

    public BossDefinition Definition { get; private set; } = null!;
    public StoryBossAi Ai { get; private set; } = null!;
    public int MaxHp { get; private set; } = 1200;
    public int CurrentHp { get; private set; } = 1200;
    public double BaseAtk { get; private set; } = 28.0;

    private IReadOnlyList<ActiveStatus> _statuses = [];
    private Sprite2D _sprite = null!;
    private TelegraphRing2D _telegraph = null!;
    private BossStateChartBridge? _stateChart;
    private float _bleedTickAccum;
    private float _flashTimer;
    private CastAnimation _cast = null!;
    private Vector2 _knockbackVel;
    private Vector2 _sealCenter;
    private bool _dying;

    public Vector2 ActorPosition => GlobalPosition;
    public bool IsAlive => CurrentHp > 0 && !_dying;
    public bool IsInCounterWindow => Ai?.State == StoryBossState.Recover;
    public string ActiveStateChartAction => _stateChart?.ActiveActionState ?? "Chase";
    public IReadOnlyList<ActiveStatus> CurrentStatuses => _statuses;
    public DefenderStats CurrentDefenderStats => new(
        FlatDefense: Math.Max(4, Definition is null ? 6 : Definition.Atk / 8),
        DefensePercent: Ai?.Phase >= 2 ? 0.20 : 0.14
    );

    public void Configure(BossDefinition def, int playerLevel, Core.Progression.WorldTierSpec? tier = null)
    {
        Definition = def;
        Ai = new StoryBossAi(def);

        // 액션 RPG 템포에 맞춘 스케일링 (긴 노가다 체력 스펀지 방지, 전조·회피 중심)
        int scaledHp = Math.Clamp(650 + playerLevel * 55 + def.Hp / 28, 720, 4800);
        MaxHp = (int)Math.Round(scaledHp * (tier?.HpMultiplier ?? 1));
        CurrentHp = MaxHp;
        BaseAtk = Math.Clamp(18.0 + playerLevel * 1.4 + def.Atk * 0.25, 20.0, 95.0) * (tier?.DamageMultiplier ?? 1);
    }

    public override void _Ready()
    {
        AddToGroup("enemies");
        MotionMode = MotionModeEnum.Floating;
        CollisionLayer = 1 << 2; // Enemy
        CollisionMask = (1 << 0) | (1 << 1); // World | Player
        _sprite = new Sprite2D();
        // Encounter identity distinguishes all three Scarlet forms and the two former desknis skins.
        _cast = new CastAnimation(_sprite, $"boss-{Definition.Key}", 1.5f);
        _telegraph = new TelegraphRing2D();
        var col = new CollisionShape2D { Shape = new CircleShape2D { Radius = 30f } };

        AddChild(_telegraph);
        StoryWorld.AddShadow(this, new Vector2(0.84f, 0.50f));
        AddChild(_sprite);
        AddChild(col);

        _stateChart = BossStateChartBridge.Attach(this);
        EmitBossStats("");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsAlive || Ai is null) return;

        int deltaMs = Math.Max(1, (int)Math.Round(delta * 1000.0));
        _statuses = StatusEffects.TickStatuses(_statuses, deltaMs);

        _bleedTickAccum += (float)delta;
        if (_bleedTickAccum >= 1.0f)
        {
            _bleedTickAccum -= 1.0f;
            int bleedDmg = StatusEffects.BleedDamagePerSecond(_statuses, 45.0);
            if (bleedDmg > 0) ApplyRawDamage(bleedDmg);
            if (!IsAlive) return;
        }

        var player = GetTree().GetFirstNodeInGroup("player") as HaruPlayer2D;
        if (player is null || player.CurrentHp <= 0) return;

        Vector2 toPlayer = CombatPath.Pursuit(this, player.GlobalPosition);
        bool stunned = _statuses.Any(s => s.Key == StatusKey.Stun);
        var tick = Ai.Tick(delta, (double)CurrentHp / Math.Max(1, MaxHp), toPlayer.X, toPlayer.Y, stunned);

        if (tick.EnteredNewPhase)
        {
            AudioManager.Instance?.PlaySfx("res://assets/audio/sfx_roar.ogg", -1f);
            if (GetParent() is Node phaseParent)
            {
                CombatSlashTrail2D.SpawnShockwave(phaseParent, GlobalPosition, new Color(0.96f, 0.36f, 0.48f, 0.92f), 30f, 4.0f, 0.40f);
            }
            EmitSignal(SignalName.BossPhaseChanged, tick.Phase);
        }

        double speedMult = StatusEffects.MoveSpeedMultiplier(_statuses);
        float moveSpeed = Math.Clamp(Definition.Speed * 1.55f, 110f, 220f);
        _knockbackVel = _knockbackVel.MoveToward(Vector2.Zero, 780f * (float)delta);
        Velocity = new Vector2((float)(tick.MoveDirX * moveSpeed * speedMult), (float)(tick.MoveDirY * moveSpeed * speedMult)) + _knockbackVel;
        bool casting = tick.State == StoryBossState.Telegraph;
        if (!tick.TriggerAttackHitbox && !casting) MoveAndSlide();

        var lockDir = new Vector2((float)Ai.LockedDirX, (float)Ai.LockedDirY);
        var shape = casting ? StoryBossAi.Shape(tick.Pattern) : TelegraphShape.None;
        // A seal stays where the player stood at the first warning, even if either actor moves.
        if (shape == TelegraphShape.GroundSeal && tick.TelegraphRatio == 0) _sealCenter = player.GlobalPosition;
        _telegraph.GlobalPosition = shape == TelegraphShape.GroundSeal ? _sealCenter : GlobalPosition;
        double progress = IsInCounterWindow ? Ai.StateTimer / Ai.PatternDuration : tick.TelegraphRatio;
        _telegraph.UpdateTelegraph(shape, progress, (float)tick.TelegraphRadius, lockDir,
            IsInCounterWindow, StoryBossAi.Length(tick.Pattern), tick.Pattern == StoryBossPattern.Wall ? 2 : 1);

        if (tick.TriggerAttackHitbox && CombatPath.Clear(this, player.GlobalPosition))
        {
            ExecutePattern(player, tick.Pattern, lockDir, (float)tick.TelegraphRadius);
        }
        if (tick.TriggerSummon && CombatPath.Clear(this, player.GlobalPosition))
        {
            Ai.SummonedAlive++;
            EmitSignal(SignalName.BossSummonRequested, GlobalPosition + new Vector2(85f, 40f));
        }

        _stateChart?.Sync(
            tick.Phase,
            MapStateChartAction(Ai.State),
            (double)CurrentHp / Math.Max(1, MaxHp),
            IsInCounterWindow,
            FormatPatternName(tick.Pattern)
        );
        var attack = tick.Pattern switch
        {
            StoryBossPattern.Charge => CastPose.Attack,
            StoryBossPattern.Ring or StoryBossPattern.Nova => CastPose.Skill1,
            _ => CastPose.Skill2,
        };
        _cast.TickEnemy(delta, toPlayer, tick.State == StoryBossState.Chase, attack, lockDir,
            tick.State == StoryBossState.Telegraph, tick.TelegraphRatio,
            tick.TriggerAttackHitbox || tick.TriggerSummon, _flashTimer > 0);
        UpdateVisuals((float)delta);
        EmitBossStats(FormatPatternName(tick.Pattern));
    }

    public void NotifySummonDefeated()
    {
        if (Ai is not null) Ai.SummonedAlive = Math.Max(0, Ai.SummonedAlive - 1);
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
        _knockbackVel = knockback * 0.25f;
        _flashTimer = 0.09f;
        if (GetParent() is Node parent)
        {
            bool big = isCritical || synergy is not null;
            FloatingPopup2D.Spawn(
                parent,
                GlobalPosition + Vector2.Up * 36f,
                big ? $"{totalDamage}!" : totalDamage.ToString(),
                synergy is not null ? new Color("ff9ff3") : (isCritical ? new Color("ffe168") : new Color("ffffff")),
                big ? 24 : 18
            );
        }
        ApplyRawDamage(totalDamage);
    }

    public void NotifyPerfectDodged()
    {
        Ai.OnPlayerPerfectDodged();
        if (!IsInCounterWindow) return;
        _telegraph.Position = Vector2.Zero;
        _telegraph.UpdateTelegraph(TelegraphShape.None, 1, 48, Vector2.Right, true);
        EmitBossStats("");
    }

    private void ExecutePattern(HaruPlayer2D player, StoryBossPattern pattern, Vector2 lockDir, float radius)
    {
        double atkMult = StatusEffects.AttackMultiplierFromStatuses(_statuses);
        int dmg = Math.Max(1, (int)Math.Round(BaseAtk * (Ai.Phase >= 2 ? 1.22 : 1.0) * atkMult));

        if (pattern is StoryBossPattern.ProjectileBarrage or StoryBossPattern.Wall)
        {
            Projectile2D.FireFan(this, lockDir, pattern == StoryBossPattern.Wall ? 2 : 1, 350, dmg, new Color(0.86f, 0.34f, 0.96f), StoryBossAi.Length(pattern));
            AudioManager.Instance?.PlaySfx("res://assets/audio/skl_dark1.ogg", -3f);
            return;
        }

        var delta = player.GlobalPosition - (pattern == StoryBossPattern.BloodSeal ? _sealCenter : GlobalPosition);
        if (AttackZone.Contains(StoryBossAi.Shape(pattern), lockDir.Dot(delta), lockDir.Cross(delta), radius, StoryBossAi.Length(pattern)))
        {
            player.ReceiveThreat(dmg, lockDir * 240f, this, StoryBossAi.Shape(pattern));
        }
        AudioManager.Instance?.PlaySfx("res://assets/audio/skl_heavydash1.ogg", -2f);
    }

    private void ApplyRawDamage(int amount)
    {
        CurrentHp = Math.Max(0, CurrentHp - Math.Max(1, amount));
        EmitBossStats(FormatPatternName(Ai.ActivePattern));

        if (CurrentHp <= 0 && !_dying)
        {
            _dying = true;
            CollisionLayer = 0;
            CollisionMask = 0;
            AudioManager.Instance?.PlaySfx("res://assets/audio/sfx_bossdie.ogg", 0f);
            EmitSignal(SignalName.BossDefeated, Definition.Key, Definition.RepelOnly);
            if (GetParent() is Node parent)
            {
                var burst = new CpuParticles2D
                {
                    Position = GlobalPosition + Vector2.Up * 40f,
                    Emitting = true,
                    OneShot = true,
                    Explosiveness = 1.0f,
                    Amount = 26,
                    Lifetime = 0.5f,
                    Spread = 180f,
                    InitialVelocityMin = 90f,
                    InitialVelocityMax = 260f,
                    Gravity = new Vector2(0f, 80f),
                    ScaleAmountMin = 4f,
                    ScaleAmountMax = 8f,
                    Color = new Color("ffd166"),
                    ZIndex = 7,
                };
                parent.AddChild(burst);
                GetTree().CreateTimer(0.7f).Timeout += () => { if (GodotObject.IsInstanceValid(burst)) burst.QueueFree(); };
            }
            var tw = CreateTween();
            tw.SetParallel(true);
            _cast.Fall(tw, .32f);
            tw.TweenProperty(this, "modulate:a", 0f, 0.32f);
            tw.Chain().TweenCallback(Callable.From(QueueFree));
        }
    }

    private void UpdateVisuals(float dt)
    {
        if (_flashTimer > 0f)
        {
            _flashTimer -= dt;
            _sprite.Modulate = new Color(2.8f, 2.8f, 2.8f);
        }
        else if (Ai.Phase >= 2)
        {
            _sprite.Modulate = new Color(1.1f, 0.82f, 1.2f);
        }
        else
        {
            _sprite.Modulate = Colors.White;
        }

    }

    private void EmitBossStats(string patternName)
    {
        EmitSignal(
            SignalName.BossStatsChanged,
            Definition.Name,
            CurrentHp,
            MaxHp,
            Ai?.Phase ?? 1,
            Ai?.State == StoryBossState.Telegraph ? patternName : "",
            IsInCounterWindow
        );
    }

    private static string MapStateChartAction(StoryBossState state) => state switch
    {
        StoryBossState.Telegraph => "Telegraph",
        StoryBossState.Execute => "Executing",
        StoryBossState.Recover => "CounterWindow",
        StoryBossState.PhaseTransition => "PhaseTransition",
        _ => "Chase",
    };

    private string FormatPatternName(StoryBossPattern p) => p switch
    {
        StoryBossPattern.Charge => "돌진 강습 · 옆으로 회피",
        StoryBossPattern.Ring => "공명 고리 · 안쪽 안전",
        StoryBossPattern.Refraction when Ai.SecondBeat => "굴절 2타 · 처음 빛났던 선으로",
        StoryBossPattern.Refraction when Ai.HasSecondBeat => "수정 십자 → 회전 · 저스트 회피로 2타 차단",
        StoryBossPattern.Refraction => "수정 십자 · 빛줄기 사이로",
        StoryBossPattern.BloodSeal => "핏빛 각인 · 발밑의 원 밖으로",
        StoryBossPattern.FrostRing when Ai.HasSecondBeat => "서리 고리 → 폭발 · 저스트 회피로 2타 차단",
        StoryBossPattern.FrostRing => "서리 고리 · 안쪽 안전",
        StoryBossPattern.Nova when Ai.SecondBeat => "빙결 폭발 · 원 밖으로",
        StoryBossPattern.Summon => "사념체 소환",
        StoryBossPattern.Wall => "결계 탄막 · 다섯 갈래 사이로",
        StoryBossPattern.Nova => "충격파 · 원 밖으로",
        StoryBossPattern.ProjectileBarrage => "원거리 탄막 · 세 갈래 사이로",
        _ => "",
    };
}
