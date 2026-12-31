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
        StoryBossPattern.ProjectileBarrage or StoryBossPattern.Wall => 480,
        _ => ChargeLength,
    };

    public static TelegraphShape Shape(StoryBossPattern pattern) => pattern switch
    {
        StoryBossPattern.Charge => TelegraphShape.DashLine,
        StoryBossPattern.ProjectileBarrage or StoryBossPattern.Wall => TelegraphShape.ProjectileFan,
        StoryBossPattern.Ring or StoryBossPattern.FrostRing => TelegraphShape.Annulus,
        StoryBossPattern.Refraction => TelegraphShape.CrossBeam,
        StoryBossPattern.BloodSeal => TelegraphShape.GroundSeal,
        StoryBossPattern.Nova => TelegraphShape.AreaRing,
        _ => TelegraphShape.None
    };

    private double Radius => RadiusFor(ActivePattern);

    private static double RadiusFor(StoryBossPattern pattern) => pattern switch
    {
        StoryBossPattern.Nova => 165,
        StoryBossPattern.Ring or StoryBossPattern.FrostRing => 210,
        StoryBossPattern.Refraction => 32,
        StoryBossPattern.BloodSeal => 96,
        StoryBossPattern.Charge => 48,
        _ => 115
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
    public bool HasSecondBeat => !SecondBeat && Phase >= 2 &&
        (ActivePattern == StoryBossPattern.FrostRing ||
         ActivePattern == StoryBossPattern.Refraction && Definition.Key == "jade");

    private int _patternCursor;
    private StoryBossPattern _nextPattern;

    public StoryBossAi(BossDefinition definition)
    {
        Definition = definition;
    }

    public int MaxSummonCap => Definition.Key == "dio" ? 2 : 3;

    // A perfect dodge breaks the sequence instead of granting a buff while
    // the boss dashes out of reach or prepares a second hit.
    public void OnPlayerPerfectDodged()
    {
        if (State is StoryBossState.Execute or StoryBossState.Recover) Recover(.45);
    }

    private void Recover(double bonusSeconds = 0)
    {
        State = StoryBossState.Recover;
        double duration = Definition.Key == "dio"
            ? (Phase == 1 ? 2.0 : 1.35)
            : Math.Max(0.9, 1.55 - (Phase - 1) * 0.25);
        StateTimer = PatternDuration = duration + bonusSeconds;
    }

    public StoryBossDecision Tick(
        double dt,
        double hpRatio,
        double dxToPlayer,
        double dyToPlayer,
        bool isStunned)
    {
        if (isStunned)
        {
            State = StoryBossState.Recover;
            return new StoryBossDecision(Phase, State, ActivePattern, 0, 0, false, false, false, 0, 0);
        }

        int targetPhase = ResolvePhase(hpRatio);
        if (targetPhase > Phase)
        {
            Phase = targetPhase;
            State = StoryBossState.PhaseTransition;
            StateTimer = 0.75;
            PatternDuration = 0.75;
            ActivePattern = _nextPattern = StoryBossPattern.None;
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
                    double reach = pattern switch
                    {
                        StoryBossPattern.Charge or StoryBossPattern.Refraction => Length(pattern),
                        StoryBossPattern.Nova or StoryBossPattern.Ring or StoryBossPattern.FrostRing => RadiusFor(pattern),
                        StoryBossPattern.BloodSeal => 320,
                        _ => 480
                    };
                    if (dist <= reach)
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
                    StateTimer = ActivePattern == StoryBossPattern.Charge ? 0.36 : 0.25;
                    PatternDuration = StateTimer;
                    // Resolve once at the last advertised position, before the dash moves the origin.
                    bool summon = ActivePattern == StoryBossPattern.Summon;
                    return new StoryBossDecision(Phase, State, ActivePattern, 0, 0, !summon,
                        summon && SummonedAlive < MaxSummonCap, false, 1, Radius);
                }
                return new StoryBossDecision(Phase, State, ActivePattern, 0, 0, false, false, false, ratio, Radius);

            case StoryBossState.Execute:
                double mx = ActivePattern == StoryBossPattern.Charge ? LockedDirX * 2.5 : 0;
                double my = ActivePattern == StoryBossPattern.Charge ? LockedDirY * 2.5 : 0;
                if (StateTimer <= 0.0)
                {
                    if (HasSecondBeat)
                    {
                        // The second warning is a fresh, fixed footprint, never a re-aim.
                        SecondBeat = true;
                        State = StoryBossState.Telegraph;
                        if (ActivePattern == StoryBossPattern.Refraction)
                        {
                            double cos = Math.Sqrt(.5);
                            (LockedDirX, LockedDirY) = ((LockedDirX - LockedDirY) * cos, (LockedDirX + LockedDirY) * cos);
                        }
                        else ActivePattern = StoryBossPattern.Nova;
                        StateTimer = PatternDuration = ActivePattern == StoryBossPattern.Nova ? 1.05 : .85;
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

        LockedDirX = nx;
        LockedDirY = ny;
        State = StoryBossState.Telegraph;

        // CANON.md: 디오 돌진 경고 1.2초 기준
        PatternDuration = Definition.Key == "dio" && ActivePattern == StoryBossPattern.Charge
            ? (Phase == 1 ? 1.20 : 0.85)
            : Math.Max(0.55, 0.95 - (Phase - 1) * 0.14);
        if (pattern is StoryBossPattern.BloodSeal or StoryBossPattern.FrostRing or StoryBossPattern.Refraction)
            PatternDuration = Math.Max(.85, PatternDuration);
        StateTimer = PatternDuration;
    }

    private static StoryBossPattern MapPattern(string raw)
    {
        string key = raw.ToLowerInvariant();
        if (key == "beam") return StoryBossPattern.Refraction;
        if (key == "bloodseal") return StoryBossPattern.BloodSeal;
        if (key == "frostnova") return StoryBossPattern.FrostRing;
        if (key is "ring" or "ringpush" or "rosecore" or "shieldcast" or "counter") return StoryBossPattern.Ring;
        if (key is "volley" or "inkflood") return StoryBossPattern.ProjectileBarrage;
        if (key is "slam" or "tentacleslam" or "quake" or "corruption" or "cursefield") return StoryBossPattern.Nova;
        if (key is "shadowcopies") return StoryBossPattern.Summon;
        if (key.Contains("summon") || key.Contains("spawn") || key.Contains("clone")) return StoryBossPattern.Summon;
        if (key.Contains("wall") || key.Contains("seal") || key.Contains("zone")) return StoryBossPattern.Wall;
        if (key.Contains("nova") || key.Contains("aoe") || key.Contains("burst") || key.Contains("wave")) return StoryBossPattern.Nova;
        if (key.Contains("shot") || key.Contains("beam") || key.Contains("orb") || key.Contains("barrage")) return StoryBossPattern.ProjectileBarrage;
        return StoryBossPattern.Charge;
    }
}
