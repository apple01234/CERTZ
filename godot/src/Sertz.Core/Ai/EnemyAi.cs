namespace Sertz.Core.Ai;

/// <summary>
/// 일반 몬스터 3역할 명확화 + 명확한 전조(Telegraph) 기반 결정론적 AI:
/// 1. 사념체 (Thought): 고속 직선 돌진형
/// 2. 도깨비 (Dokkaebi): 거리 유지 원거리 견제형 (3갈래 탄막)
/// 3. 저주받은 파수꾼 (CursedWarden): 전방 방어·원형 영역 장악형
/// </summary>
public enum EnemyArchetype
{
    Thought,      // 사념체 (돌진형)
    Dokkaebi,     // 도깨비 (원거리 견제형)
    CursedWarden, // 저주받은 파수꾼 (방어/영역장악형)
}

public enum EnemyState
{
    Idle,
    Approach,
    Retreat,
    Telegraph,
    ExecuteAttack,
    Recover,
}

public enum TelegraphShape
{
    None,
    DashLine,
    ProjectileFan,
    AreaRing,
    Annulus,
    CrossBeam,
    GroundSeal,
    TidalWedge,
    TwinLanes,
    Crosscut,
    Petals,
}

// Distances are measured from the attack origin in the locked direction.
// The preview and hit test use the same dimensions, including safe inner space.
public static class AttackZone
{
    public const float RingSafeRadius = 78f;
    public const float ProjectileRadius = 10f;
    public const float ProjectileSpacing = 0.24f;
    public const float TideBase = 24f;
    public const float FlankOffset = 80f;
    public const int PetalCount = 6;

    public static bool Contains(TelegraphShape shape, double forward, double lateral, double radius, double length = 0)
    {
        double distanceSquared = forward * forward + lateral * lateral;
        return shape switch
        {
            TelegraphShape.DashLine => forward >= 0 && forward <= length && Math.Abs(lateral) <= radius,
            TelegraphShape.TidalWedge => forward >= 0 && forward <= length && length > 0 &&
                Math.Abs(lateral) <= TideBase + (radius - TideBase) * forward / length,
            TelegraphShape.TwinLanes => forward >= 0 && forward <= length && Math.Abs(Math.Abs(lateral) - FlankOffset) <= radius,
            TelegraphShape.Crosscut => Math.Abs(forward) <= radius && Math.Abs(lateral) <= length,
            TelegraphShape.Petals => InPetal(forward, lateral, radius, length),
            TelegraphShape.CrossBeam => (Math.Abs(forward) <= length && Math.Abs(lateral) <= radius) ||
                                        (Math.Abs(lateral) <= length && Math.Abs(forward) <= radius),
            TelegraphShape.AreaRing or TelegraphShape.GroundSeal => distanceSquared <= radius * radius,
            TelegraphShape.Annulus => distanceSquared >= RingSafeRadius * RingSafeRadius && distanceSquared <= radius * radius,
            _ => false
        };
    }

    private static bool InPetal(double x, double y, double radius, double reach)
    {
        for (int i = 0; i < PetalCount; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / PetalCount);
            double dx = x - cos * reach, dy = y - sin * reach;
            if (dx * dx + dy * dy <= radius * radius) return true;
        }
        return false;
    }
}

public sealed record EnemySpec(
    EnemyArchetype Archetype,
    string DisplayName,
    string RoleLabel,
    int MaxHp,
    double BaseAtk,
    double MoveSpeed,
    double FlatDefense,
    double DefensePercent,
    double PreferredMinRange,
    double AttackTriggerRange,
    int TelegraphMs,
    int ExecuteMs,
    int RecoverMs,
    int CooldownMs,
    TelegraphShape TelegraphShape,
    double AreaRadiusPx
);

public readonly record struct EnemyAiDecision(
    EnemyState State,
    double MoveX,
    double MoveY,
    bool StartedTelegraph,
    bool ExecutedAttack,
    double TelegraphProgress01,
    TelegraphShape ActiveTelegraph,
    bool IsGuardingFront
);

public sealed class EnemyAiMachine
{
    public static readonly IReadOnlyDictionary<EnemyArchetype, EnemySpec> Specs =
        new Dictionary<EnemyArchetype, EnemySpec>
        {
            [EnemyArchetype.Thought] = new(
                EnemyArchetype.Thought, "사념체", "돌진형",
                MaxHp: 110, BaseAtk: 18, MoveSpeed: 155, FlatDefense: 2, DefensePercent: 0.08,
                PreferredMinRange: 0, AttackTriggerRange: 210,
                TelegraphMs: 550, ExecuteMs: 260, RecoverMs: 520, CooldownMs: 1300,
                TelegraphShape: TelegraphShape.DashLine, AreaRadiusPx: 42
            ),
            [EnemyArchetype.Dokkaebi] = new(
                EnemyArchetype.Dokkaebi, "도깨비", "원거리 견제형",
                MaxHp: 90, BaseAtk: 15, MoveSpeed: 130, FlatDefense: 1, DefensePercent: 0.05,
                PreferredMinRange: 150, AttackTriggerRange: 340,
                TelegraphMs: 620, ExecuteMs: 180, RecoverMs: 480, CooldownMs: 1700,
                TelegraphShape: TelegraphShape.ProjectileFan, AreaRadiusPx: 30
            ),
            [EnemyArchetype.CursedWarden] = new(
                EnemyArchetype.CursedWarden, "저주받은 파수꾼", "방어·영역장악형",
                MaxHp: 185, BaseAtk: 24, MoveSpeed: 88, FlatDefense: 8, DefensePercent: 0.30,
                PreferredMinRange: 0, AttackTriggerRange: 135,
                TelegraphMs: 760, ExecuteMs: 320, RecoverMs: 680, CooldownMs: 1900,
                TelegraphShape: TelegraphShape.AreaRing, AreaRadiusPx: 125
            ),
        };

    public EnemySpec Spec { get; }
    public EnemyState State { get; private set; } = EnemyState.Idle;
    public int StateTimerMs { get; private set; }
    public int CooldownTimerMs { get; private set; }

    public double LockedDirX { get; private set; } = 1.0;
    public double LockedDirY { get; private set; }

    public EnemyAiMachine(EnemyArchetype archetype)
    {
        Spec = Specs[archetype];
    }

    public EnemyAiDecision Tick(int deltaMs, double dxToPlayer, double dyToPlayer, bool isStunned = false)
    {
        if (deltaMs <= 0)
        {
            return new EnemyAiDecision(State, 0, 0, false, false, 0, TelegraphShape.None, false);
        }

        if (isStunned)
        {
            State = EnemyState.Recover;
            StateTimerMs = Math.Max(StateTimerMs, 250);
            return new EnemyAiDecision(State, 0, 0, false, false, 0, TelegraphShape.None, false);
        }

        CooldownTimerMs = Math.Max(0, CooldownTimerMs - deltaMs);

        double dist = double.Hypot(dxToPlayer, dyToPlayer);
        double nx = dist > 0.001 ? dxToPlayer / dist : 1.0;
        double ny = dist > 0.001 ? dyToPlayer / dist : 0.0;

        bool startedTelegraph = false;
        bool executedAttack = false;

        switch (State)
        {
            case EnemyState.Idle:
            case EnemyState.Approach:
            case EnemyState.Retreat:
                if (CooldownTimerMs <= 0 && dist <= Spec.AttackTriggerRange && dist >= Spec.PreferredMinRange * 0.6)
                {
                    State = EnemyState.Telegraph;
                    StateTimerMs = Spec.TelegraphMs;
                    LockedDirX = nx;
                    LockedDirY = ny;
                    startedTelegraph = true;
                }
                else if (Spec.PreferredMinRange > 0 && dist < Spec.PreferredMinRange)
                {
                    State = EnemyState.Retreat;
                }
                else
                {
                    State = EnemyState.Approach;
                }
                break;

            case EnemyState.Telegraph:
                StateTimerMs -= deltaMs;
                if (StateTimerMs <= 0)
                {
                    State = EnemyState.ExecuteAttack;
                    StateTimerMs = Spec.ExecuteMs;
                    executedAttack = true;
                }
                break;

            case EnemyState.ExecuteAttack:
                StateTimerMs -= deltaMs;
                if (StateTimerMs <= 0)
                {
                    State = EnemyState.Recover;
                    StateTimerMs = Spec.RecoverMs;
                    CooldownTimerMs = Spec.CooldownMs;
                }
                break;

            case EnemyState.Recover:
                StateTimerMs -= deltaMs;
                if (StateTimerMs <= 0)
                {
                    State = EnemyState.Approach;
                    StateTimerMs = 0;
                }
                break;
        }

        double moveX = 0, moveY = 0;
        if (State == EnemyState.Approach)
        {
            moveX = nx * Spec.MoveSpeed;
            moveY = ny * Spec.MoveSpeed;
        }
        else if (State == EnemyState.Retreat)
        {
            moveX = -nx * Spec.MoveSpeed * 0.9;
            moveY = -ny * Spec.MoveSpeed * 0.9;
        }
        else if (!executedAttack && State == EnemyState.ExecuteAttack && Spec.Archetype == EnemyArchetype.Thought)
        {
            // 사념체 돌진 실행
            moveX = LockedDirX * Spec.MoveSpeed * 3.1;
            moveY = LockedDirY * Spec.MoveSpeed * 3.1;
        }

        double telegraphProgress = State == EnemyState.Telegraph
            ? Math.Clamp(1.0 - (double)StateTimerMs / Spec.TelegraphMs, 0.0, 1.0)
            : 0.0;

        bool guarding = Spec.Archetype == EnemyArchetype.CursedWarden &&
                        State is EnemyState.Approach or EnemyState.Idle;

        return new EnemyAiDecision(
            State: State,
            MoveX: moveX,
            MoveY: moveY,
            StartedTelegraph: startedTelegraph,
            ExecutedAttack: executedAttack,
            TelegraphProgress01: telegraphProgress,
            ActiveTelegraph: State == EnemyState.Telegraph ? Spec.TelegraphShape : TelegraphShape.None,
            IsGuardingFront: guarding
        );
    }
}
