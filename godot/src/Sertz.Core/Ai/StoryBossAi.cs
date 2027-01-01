using Sertz.Core.World;

namespace Sertz.Core.Ai;

public enum StoryBossState
{
    Idle,
    Chase,
    Telegraph,
    Execute,
    Recover,
    PhaseTransition,
}

public enum StoryBossPattern
{
    None,
    Charge,
    Summon,
    Wall,
    Nova,
    ProjectileBarrage,
    Ring,
    Refraction,
    BloodSeal,
    FrostRing,
    TidalRush,
    ShadowLunge,
    TwinBlades,
    Crosscut,
    GuardRing,
    Corruption,
    OuterRing,
    RoseCore,
    TargetCross,
    SparringJab,
}

public readonly record struct StoryBossDecision(
    int Phase,
    StoryBossState State,
    StoryBossPattern Pattern,
    double MoveDirX,
    double MoveDirY,
    bool TriggerAttackHitbox,
    bool TriggerSummon,
    bool EnteredNewPhase,
    double TelegraphRatio,
    double TelegraphRadius
);

/// <summary>
/// main 웹 게임 BOSS_DEFS의 모든 정본 보스(디오·해롤드·베로딘·라시온·페르온·스칼렛 3국면·데스크니스·그랜드 플레닛·스노리카)를
/// 페이즈·전조·반격 후딜 기준으로 구동하는 순수 C# AI.
/// - 디오: HP 55%에서 2페이즈 진입(사념체의 벽), 돌진 경고 1.2초, 후딜 2.0초, 소환 상한 2 (CANON.md 준수)
/// - 기타 정본 보스: HP 60%/30% 페이즈 전환 및 보스별 패턴 시퀀스 순환 (SYSTEMS.md 준수)
/// </summary>
public sealed class StoryBossAi
{
    public const float ChargeLength = 270f;
    public const float BeamLength = 340f;

    public static float Length(StoryBossPattern pattern) => pattern switch
    {
        StoryBossPattern.Refraction => BeamLength,
        StoryBossPattern.Crosscut => 230,
        StoryBossPattern.TargetCross or StoryBossPattern.SparringJab => 190,
        StoryBossPattern.RoseCore => 150,
        StoryBossPattern.ProjectileBarrage or StoryBossPattern.Wall => 480,
        _ => ChargeLength,
    };

    public static TelegraphShape Shape(StoryBossPattern pattern) => pattern switch
    {
        StoryBossPattern.Charge or StoryBossPattern.ShadowLunge or StoryBossPattern.SparringJab => TelegraphShape.DashLine,
        StoryBossPattern.TidalRush => TelegraphShape.TidalWedge,
        StoryBossPattern.TwinBlades => TelegraphShape.TwinLanes,
        StoryBossPattern.Crosscut => TelegraphShape.Crosscut,
        StoryBossPattern.RoseCore => TelegraphShape.Petals,
        StoryBossPattern.ProjectileBarrage or StoryBossPattern.Wall => TelegraphShape.ProjectileFan,
        StoryBossPattern.Ring or StoryBossPattern.FrostRing or StoryBossPattern.GuardRing or StoryBossPattern.OuterRing => TelegraphShape.Annulus,
        StoryBossPattern.Refraction or StoryBossPattern.TargetCross => TelegraphShape.CrossBeam,
        StoryBossPattern.BloodSeal => TelegraphShape.GroundSeal,
        StoryBossPattern.Nova or StoryBossPattern.Corruption => TelegraphShape.AreaRing,
        _ => TelegraphShape.None
    };

    public static bool AtTarget(StoryBossPattern pattern) =>
        pattern is StoryBossPattern.Crosscut or StoryBossPattern.TargetCross or StoryBossPattern.BloodSeal;

    private bool Lunges => ActivePattern is StoryBossPattern.Charge or StoryBossPattern.TidalRush or StoryBossPattern.SparringJab;

    private double Radius => RadiusFor(ActivePattern);

    private static double RadiusFor(StoryBossPattern pattern) => pattern switch
    {
        StoryBossPattern.Nova => 165,
        StoryBossPattern.Ring or StoryBossPattern.FrostRing or StoryBossPattern.GuardRing => 210,
        StoryBossPattern.Refraction or StoryBossPattern.TargetCross or StoryBossPattern.SparringJab => 32,
        StoryBossPattern.BloodSeal => 96,
        StoryBossPattern.Charge => 48,
        StoryBossPattern.TidalRush => 156,
        StoryBossPattern.ShadowLunge => 42,
        StoryBossPattern.TwinBlades => 36,
        StoryBossPattern.Crosscut => 40,
        StoryBossPattern.Corruption => 185,
        StoryBossPattern.OuterRing => 260,
        StoryBossPattern.RoseCore => 60,
        _ => 115
    };

    private static double Reach(StoryBossPattern pattern) => Shape(pattern) switch
    {
        _ when AtTarget(pattern) => 320,
        TelegraphShape.AreaRing or TelegraphShape.Annulus => RadiusFor(pattern),
        TelegraphShape.Petals => Length(pattern) + RadiusFor(pattern),
        TelegraphShape.None => 480,
        _ => Length(pattern),
    };

    public BossDefinition Definition { get; }
    public int Phase { get; private set; } = 1;
    public StoryBossState State { get; private set; } = StoryBossState.Idle;
    public StoryBossPattern ActivePattern { get; private set; } = StoryBossPattern.None;
    public double StateTimer { get; private set; }
    public double PatternDuration { get; private set; } = 1.0;
    public double LockedDirX { get; private set; } = 1.0;
    public double LockedDirY { get; private set; }
    public int SummonedAlive { get; set; }
    public bool SecondBeat { get; private set; }
    public bool HasSecondBeat => _followup != StoryBossPattern.None;

    private int _patternCursor;
    private StoryBossPattern _nextPattern;
    private StoryBossPattern _followup;

    public StoryBossAi(BossDefinition definition)
    {
        Definition = definition;
    }

    public int MaxSummonCap => Definition.Key == "dio" ? 2 : 3;

    // Guard reacts to direct hits, not bleed ticks. The reprisal gets its own full warning.
    public void OnStruck()
    {
        if (State == StoryBossState.Telegraph && ActivePattern == StoryBossPattern.GuardRing)
            _followup = StoryBossPattern.Nova;
    }

    // A perfect dodge breaks the sequence instead of granting a buff while
    // the boss dashes out of reach or prepares a second hit.
    public void OnPlayerPerfectDodged()
    {
        if (State is StoryBossState.Execute or StoryBossState.Recover) Recover(HasSecondBeat ? .70 : .45);
    }

    private void Recover(double bonusSeconds = 0)
    {
        State = StoryBossState.Recover;
        _followup = StoryBossPattern.None;
        double duration = Definition.Key == "dio"
            ? (Phase == 1 ? 2.0 : 1.35)
            : Math.Max(0.9, 1.55 - (Phase - 1) * 0.25);
        if (SecondBeat || ActivePattern == StoryBossPattern.TidalRush) duration += .35;
        else if (ActivePattern == StoryBossPattern.Crosscut) duration -= .20;
        StateTimer = PatternDuration = duration + bonusSeconds;
    }

    public StoryBossDecision Tick(
        double dt,
        double hpRatio,
        double dxToPlayer,
        double dyToPlayer,
        bool isStunned,
        bool volleyInFlight = false)
    {
        if (isStunned)
        {
            if (State != StoryBossState.Recover) Recover();
            return new StoryBossDecision(Phase, State, ActivePattern, 0, 0, false, false, false, 0, 0);
        }

        int targetPhase = ResolvePhase(hpRatio);
        if (targetPhase > Phase)
        {
            Phase = targetPhase;
            State = StoryBossState.PhaseTransition;
            StateTimer = 0.75;
            PatternDuration = 0.75;
            ActivePattern = _nextPattern = _followup = StoryBossPattern.None;
            SecondBeat = false;
            return new StoryBossDecision(Phase, State, ActivePattern, 0, 0, false, false, true, 0, 0);
        }

        StateTimer = Math.Max(0.0, StateTimer - dt);
        double dist = Math.Sqrt(dxToPlayer * dxToPlayer + dyToPlayer * dyToPlayer);
        double nx = dist > 0.001 ? dxToPlayer / dist : 1.0;
        double ny = dist > 0.001 ? dyToPlayer / dist : 0.0;

        switch (State)
        {
            case StoryBossState.PhaseTransition:
                if (StateTimer <= 0.0)
                {
                    State = StoryBossState.Chase;
                    StateTimer = 0.55;
                }
                return new StoryBossDecision(Phase, State, ActivePattern, 0, 0, false, false, false, 0, 0);

            case StoryBossState.Idle:
            case StoryBossState.Chase:
                if (StateTimer <= 0.0 && dist <= 480.0)
                {
                    if (_nextPattern == StoryBossPattern.None) _nextPattern = PeekPattern();
                    var pattern = _nextPattern == StoryBossPattern.Summon && SummonedAlive >= MaxSummonCap
                        ? StoryBossPattern.Charge : _nextPattern;
                    if (dist <= Reach(pattern))
                    {
                        BeginPattern(pattern, nx, ny);
                        return new StoryBossDecision(Phase, State, pattern, 0, 0, false, false, false, 0, Radius);
                    }
                }
                return new StoryBossDecision(Phase, StoryBossState.Chase, StoryBossPattern.None, nx * 0.85, ny * 0.85, false, false, false, 0, 0);

            case StoryBossState.Telegraph:
                double ratio = PatternDuration > 0.001 ? Math.Clamp(1.0 - StateTimer / PatternDuration, 0.0, 1.0) : 1.0;
                if (StateTimer <= 0.0)
                {
                    State = StoryBossState.Execute;
                    StateTimer = Lunges ? 0.36 : 0.25;
                    PatternDuration = StateTimer;
                    // Resolve once at the last advertised position, before the dash moves the origin.
                    bool summon = ActivePattern == StoryBossPattern.Summon;
                    return new StoryBossDecision(Phase, State, ActivePattern, 0, 0, !summon,
                        summon && SummonedAlive < MaxSummonCap, false, 1, Radius);
                }
                return new StoryBossDecision(Phase, State, ActivePattern, 0, 0, false, false, false, ratio, Radius);

            case StoryBossState.Execute:
                double mx = Lunges ? LockedDirX * 2.5 : 0;
                double my = Lunges ? LockedDirY * 2.5 : 0;
                // An airborne ray is still a threat even after the firing animation ends.
                if (StateTimer <= 0.0 && !volleyInFlight)
                {
                    if (HasSecondBeat)
                    {
                        // Keep the first aim even if the player has moved behind the boss.
                        SecondBeat = true;
                        State = StoryBossState.Telegraph;
                        ActivePattern = _followup;
                        _followup = StoryBossPattern.None;
                        if (ActivePattern is StoryBossPattern.Refraction or StoryBossPattern.RoseCore)
                        {
                            var (sin, cos) = Math.SinCos(ActivePattern == StoryBossPattern.Refraction ? Math.PI / 4 : Math.PI / AttackZone.PetalCount);
                            (LockedDirX, LockedDirY) = (LockedDirX * cos - LockedDirY * sin, LockedDirX * sin + LockedDirY * cos);
                        }
                        StateTimer = PatternDuration = ActivePattern switch
                        {
                            StoryBossPattern.Nova or StoryBossPattern.OuterRing => 1.05,
                            StoryBossPattern.TwinBlades => .75,
                            _ => .85,
                        };
                    }
                    else Recover();
                    return new StoryBossDecision(Phase, State, ActivePattern, 0, 0, false, false, false, 0, Radius);
                }
                return new StoryBossDecision(Phase, State, ActivePattern, mx, my, false, false, false, 0, Radius);

            case StoryBossState.Recover:
                if (StateTimer <= 0.0)
                {
                    State = StoryBossState.Chase;
                    StateTimer = 0.65;
                }
                return new StoryBossDecision(Phase, State, StoryBossPattern.None, 0, 0, false, false, false, 0, 0);

            default:
                State = StoryBossState.Chase;
                return new StoryBossDecision(Phase, State, StoryBossPattern.None, nx, ny, false, false, false, 0, 0);
        }
    }

    private int ResolvePhase(double hpRatio)
    {
        if (Definition.Key == "dio")
        {
            return hpRatio <= 0.55 ? 2 : 1;
        }
        if (hpRatio <= 0.30) return 3;
        if (hpRatio <= 0.60) return 2;
        return 1;
    }

    private StoryBossPattern PeekPattern()
    {
        var list = Phase switch
        {
            1 => Definition.P1Patterns,
            2 => Definition.P2Patterns,
            _ => Definition.P3Patterns,
        };
        string raw = list.Count > 0 ? list[_patternCursor % list.Count] : "charge";
        return MapPattern(raw);
    }

    private void BeginPattern(StoryBossPattern pattern, double nx, double ny)
    {
        _patternCursor++;
        _nextPattern = StoryBossPattern.None;
        ActivePattern = pattern;
        SecondBeat = false;
        _followup = pattern switch
        {
            StoryBossPattern.ShadowLunge => StoryBossPattern.TwinBlades,
            StoryBossPattern.SparringJab => StoryBossPattern.Nova,
            StoryBossPattern.Corruption => StoryBossPattern.OuterRing,
            _ when Phase < 2 => StoryBossPattern.None,
            StoryBossPattern.FrostRing => StoryBossPattern.Nova,
            StoryBossPattern.Charge when Definition.Key == "rasion" => StoryBossPattern.Nova,
            StoryBossPattern.Refraction when Definition.Key == "jade" => StoryBossPattern.Refraction,
            StoryBossPattern.RoseCore => StoryBossPattern.RoseCore,
            StoryBossPattern.TargetCross => StoryBossPattern.BloodSeal,
            StoryBossPattern.Nova when Definition.Key == "desknis" => StoryBossPattern.TargetCross,
            _ => StoryBossPattern.None,
        };

        LockedDirX = nx;
        LockedDirY = ny;
        State = StoryBossState.Telegraph;

        // CANON.md: 디오 돌진 경고 1.2초 기준
        PatternDuration = Definition.Key == "dio" && ActivePattern == StoryBossPattern.Charge
            ? (Phase == 1 ? 1.20 : 0.85)
            : Math.Max(0.55, 0.95 - (Phase - 1) * 0.14);
        if (pattern == StoryBossPattern.TidalRush) PatternDuration += .20;
        if (pattern == StoryBossPattern.SparringJab) PatternDuration = .70;
        if (pattern is StoryBossPattern.Corruption or StoryBossPattern.GuardRing) PatternDuration = 1.05;
        if (AtTarget(pattern) || pattern is StoryBossPattern.FrostRing or StoryBossPattern.Refraction or StoryBossPattern.RoseCore)
            PatternDuration = Math.Max(.85, PatternDuration);
        StateTimer = PatternDuration;
    }

    private StoryBossPattern MapPattern(string raw)
    {
        string key = raw.ToLowerInvariant();
        if (key == "charge") return Definition.Key switch
        {
            "harold" => StoryBossPattern.TidalRush,
            "feron" => StoryBossPattern.ShadowLunge,
            "fabian" => StoryBossPattern.SparringJab,
            _ => StoryBossPattern.Charge,
        };
        if (key is "blinkslash" or "tentacleslam") return StoryBossPattern.Crosscut;
        if (key is "cursefield" or "portalteleport") return StoryBossPattern.TargetCross;
        if (key == "corruption" && Definition.Key == "scarlet_dark") return StoryBossPattern.Corruption;
        if (key == "rosecore") return StoryBossPattern.RoseCore;
        if (key is "counter" or "shieldcast") return StoryBossPattern.GuardRing;
        if (key == "beam") return StoryBossPattern.Refraction;
        if (key == "bloodseal") return StoryBossPattern.BloodSeal;
        if (key == "frostnova") return StoryBossPattern.FrostRing;
        if (key is "ring" or "ringpush") return StoryBossPattern.Ring;
        if (key == "volley") return StoryBossPattern.ProjectileBarrage;
        if (key == "inkflood") return StoryBossPattern.Wall;
        if (key is "slam" or "quake" or "corruption") return StoryBossPattern.Nova;
        if (key is "shadowcopies") return StoryBossPattern.Summon;
        if (key.Contains("summon") || key.Contains("spawn") || key.Contains("clone")) return StoryBossPattern.Summon;
        if (key.Contains("wall") || key.Contains("seal") || key.Contains("zone")) return StoryBossPattern.Wall;
        if (key.Contains("nova") || key.Contains("aoe") || key.Contains("burst") || key.Contains("wave")) return StoryBossPattern.Nova;
        if (key.Contains("shot") || key.Contains("beam") || key.Contains("orb") || key.Contains("barrage")) return StoryBossPattern.ProjectileBarrage;
        return StoryBossPattern.Charge;
    }
}
