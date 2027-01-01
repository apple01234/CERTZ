namespace Sertz.Core.Ai;

/// <summary>
/// 보스 [디오] 2페이즈 AI 상태머신 (Phase 0 보고서 3절):
/// - Phase 1 (HP 100%~55%): 귀족 검격 · 어둠 찌르기(반격 윈도우) · 사념 파동
/// - Phase 2 (HP ≤ 55%, 다크니스 크리스탈의 힘 해방):
///   전조 단축 + 연쇄 암흑 돌진 · 절벽 낙인 폭발 · 심연 일섬(저스트 회피 시 긴 반격 기회 개방)
/// </summary>
public enum DioPhase
{
    Phase1NobleBlade = 1,
    Phase2DarknessCrystal = 2,
}

public enum DioPatternId
{
    NobleSlash,       // 1페이즈: 근거리 부채꼴 베기
    DarkLunge,        // 1페이즈: 직선 돌진 (후딜 반격 창)
    ThoughtWave,      // 1페이즈: 방사형 사념 탄막
    AbyssChainDash,   // 2페이즈: 2연속 암흑 돌진
    CliffBrandNova,   // 2페이즈: 광역 낙인 장판 폭발
    CrystalExecution, // 2페이즈: 최후의 어둠 일섬 (저스트 회피 시 대형 반격 창 개방)
}

public enum DioActionState
{
    Reposition,
    PhaseTransition,
    Telegraph,
    Executing,
    CounterWindow,
    Recover,
}

public sealed record DioPatternSpec(
    DioPatternId Id,
    string Name,
    DioPhase MinimumPhase,
    double DamageMultiplier,
    int TelegraphMs,
    int ExecuteMs,
    int CounterWindowMs,
    int RecoverMs,
    TelegraphShape Shape,
    double RangePx,
    double RadiusPx
)
{
    public string Warning { get; } = Name + (Shape switch
    {
        TelegraphShape.AreaRing => " · 원 밖으로",
        TelegraphShape.DashLine => " · 옆으로 회피",
        TelegraphShape.ProjectileFan => " · 탄이 닿기 직전에 회피",
        _ => "",
    });
}

public readonly record struct DioTickResult(
    DioPhase Phase,
    DioActionState State,
    DioPatternSpec? ActivePattern,
    bool EnteredPhase2ThisTick,
    bool StartedTelegraph,
    bool ExecutedAttack,
    bool IsCounterWindowOpen,
    double TelegraphProgress01,
    double MoveX,
    double MoveY
);

public sealed class BossDioAi
{
    public const int BaseMaxHp = 1800;
    public const double Phase2HpThresholdRatio = 0.55;
    public const double BaseMoveSpeed = 128.0;

    public static readonly IReadOnlyDictionary<DioPatternId, DioPatternSpec> Patterns =
        new Dictionary<DioPatternId, DioPatternSpec>
        {
            [DioPatternId.NobleSlash] = new(
                DioPatternId.NobleSlash, "데스크니스 검격", DioPhase.Phase1NobleBlade,
                1.10, TelegraphMs: 560, ExecuteMs: 220, CounterWindowMs: 420, RecoverMs: 420,
                TelegraphShape.AreaRing, RangePx: 145, RadiusPx: 145
            ),
            [DioPatternId.DarkLunge] = new(
                DioPatternId.DarkLunge, "어둠 찌르기", DioPhase.Phase1NobleBlade,
                1.35, TelegraphMs: 650, ExecuteMs: 260, CounterWindowMs: 950, RecoverMs: 380,
                TelegraphShape.DashLine, RangePx: 290, RadiusPx: 54
            ),
            [DioPatternId.ThoughtWave] = new(
                DioPatternId.ThoughtWave, "사념 파동", DioPhase.Phase1NobleBlade,
                1.00, TelegraphMs: 700, ExecuteMs: 240, CounterWindowMs: 500, RecoverMs: 460,
                TelegraphShape.ProjectileFan, RangePx: 380, RadiusPx: 40
            ),
            [DioPatternId.AbyssChainDash] = new(
                DioPatternId.AbyssChainDash, "암흑 연쇄 돌진", DioPhase.Phase2DarknessCrystal,
                1.50, TelegraphMs: 520, ExecuteMs: 320, CounterWindowMs: 1100, RecoverMs: 350,
                TelegraphShape.DashLine, RangePx: 330, RadiusPx: 62
            ),
            [DioPatternId.CliffBrandNova] = new(
                DioPatternId.CliffBrandNova, "절벽의 어둠 폭발", DioPhase.Phase2DarknessCrystal,
                1.65, TelegraphMs: 780, ExecuteMs: 300, CounterWindowMs: 900, RecoverMs: 400,
                TelegraphShape.AreaRing, RangePx: 240, RadiusPx: 165
            ),
            [DioPatternId.CrystalExecution] = new(
                DioPatternId.CrystalExecution, "다크니스 크리스탈 일섬", DioPhase.Phase2DarknessCrystal,
                1.95, TelegraphMs: 820, ExecuteMs: 240, CounterWindowMs: 1550, RecoverMs: 450,
                TelegraphShape.DashLine, RangePx: 360, RadiusPx: 70
            ),
        };

    private static readonly DioPatternId[] Phase1Rotation =
        [DioPatternId.NobleSlash, DioPatternId.DarkLunge, DioPatternId.ThoughtWave];

    private static readonly DioPatternId[] Phase2Rotation =
        [DioPatternId.AbyssChainDash, DioPatternId.CliffBrandNova, DioPatternId.CrystalExecution];

    public DioPhase Phase { get; private set; } = DioPhase.Phase1NobleBlade;
    public DioActionState State { get; private set; } = DioActionState.Reposition;
    public DioPatternSpec? ActivePattern { get; private set; }
    public int StateTimerMs { get; private set; }
    public int CounterDurationMs { get; private set; }
    public int PatternCooldownMs { get; private set; } = 600;
    public double LockedDirX { get; private set; } = -1.0;
    public double LockedDirY { get; private set; }

    private int _rotationIndex;

    public DioTickResult Tick(int deltaMs, int currentHp, int maxHp, double dxToPlayer, double dyToPlayer,
        bool volleyInFlight = false)
    {
        if (deltaMs <= 0)
        {
            return new DioTickResult(Phase, State, ActivePattern, false, false, false, State == DioActionState.CounterWindow, 0, 0, 0);
        }

        bool enteredPhase2 = false;
        double hpRatio = maxHp > 0 ? (double)currentHp / maxHp : 0.0;
        if (Phase == DioPhase.Phase1NobleBlade && hpRatio <= Phase2HpThresholdRatio)
        {
            Phase = DioPhase.Phase2DarknessCrystal;
            State = DioActionState.PhaseTransition;
            ActivePattern = null;
            StateTimerMs = 1100;
            _rotationIndex = 0;
            enteredPhase2 = true;
            return new DioTickResult(Phase, State, null, true, false, false, false, 0, 0, 0);
        }

        double dist = double.Hypot(dxToPlayer, dyToPlayer);
        double nx = dist > 0.001 ? dxToPlayer / dist : -1.0;
        double ny = dist > 0.001 ? dyToPlayer / dist : 0.0;

        PatternCooldownMs = Math.Max(0, PatternCooldownMs - deltaMs);
        bool startedTelegraph = false;
        bool executedAttack = false;

        switch (State)
        {
            case DioActionState.PhaseTransition:
                StateTimerMs -= deltaMs;
                if (StateTimerMs <= 0)
                {
                    State = DioActionState.Reposition;
                    PatternCooldownMs = 350;
                }
                break;

            case DioActionState.Reposition:
                if (PatternCooldownMs <= 0)
                {
                    var next = SelectNextPattern();
                    if (dist <= (next.Shape == TelegraphShape.AreaRing ? next.RadiusPx : next.RangePx))
                    {
                        _rotationIndex++;
                        ActivePattern = next;
                        State = DioActionState.Telegraph;
                        StateTimerMs = next.TelegraphMs;
                        LockedDirX = nx;
                        LockedDirY = ny;
                        startedTelegraph = true;
                    }
                }
                break;

            case DioActionState.Telegraph:
                StateTimerMs -= deltaMs;
                if (StateTimerMs <= 0 && ActivePattern is not null)
                {
                    State = DioActionState.Executing;
                    StateTimerMs = ActivePattern.ExecuteMs;
                    executedAttack = true;
                }
                break;

            case DioActionState.Executing:
                StateTimerMs = Math.Max(0, StateTimerMs - deltaMs);
                if (StateTimerMs == 0 && !volleyInFlight && ActivePattern is not null)
                {
                    State = DioActionState.CounterWindow;
                    StateTimerMs = CounterDurationMs = ActivePattern.CounterWindowMs;
                }
                break;

            case DioActionState.CounterWindow:
                StateTimerMs -= deltaMs;
                if (StateTimerMs <= 0 && ActivePattern is not null)
                {
                    State = DioActionState.Recover;
                    StateTimerMs = ActivePattern.RecoverMs;
                }
                break;

            case DioActionState.Recover:
                StateTimerMs -= deltaMs;
                if (StateTimerMs <= 0)
                {
                    ActivePattern = null;
                    State = DioActionState.Reposition;
                    PatternCooldownMs = Phase == DioPhase.Phase2DarknessCrystal ? 500 : 820;
                }
                break;
        }

        double speedScale = Phase == DioPhase.Phase2DarknessCrystal ? 1.25 : 1.0;
        double moveX = 0, moveY = 0;

        if (State == DioActionState.Reposition)
        {
            moveX = nx * BaseMoveSpeed * speedScale;
            moveY = ny * BaseMoveSpeed * speedScale;
        }
        else if (!executedAttack && State == DioActionState.Executing && ActivePattern?.Shape == TelegraphShape.DashLine)
        {
            moveX = LockedDirX * BaseMoveSpeed * 3.6 * speedScale;
            moveY = LockedDirY * BaseMoveSpeed * 3.6 * speedScale;
        }

        double telegraphProgress = State == DioActionState.Telegraph && ActivePattern is not null
            ? Math.Clamp(1.0 - (double)StateTimerMs / ActivePattern.TelegraphMs, 0.0, 1.0)
            : 0.0;

        return new DioTickResult(
            Phase: Phase,
            State: State,
            ActivePattern: ActivePattern,
            EnteredPhase2ThisTick: enteredPhase2,
            StartedTelegraph: startedTelegraph,
            ExecutedAttack: executedAttack,
            IsCounterWindowOpen: State == DioActionState.CounterWindow,
            TelegraphProgress01: telegraphProgress,
            MoveX: moveX,
            MoveY: moveY
        );
    }

    /// <summary>
    /// 플레이어가 디오의 공격을 저스트 회피했을 때 반격 윈도우를 즉시 개방/연장한다.
    /// </summary>
    public void OnPlayerPerfectDodged(int bonusCounterMs = 450)
    {
        if (State is DioActionState.Executing or DioActionState.CounterWindow)
        {
            State = DioActionState.CounterWindow;
            StateTimerMs = CounterDurationMs = Math.Max(StateTimerMs, 950) + Math.Max(0, bonusCounterMs);
        }
    }

    private DioPatternSpec SelectNextPattern()
    {
        var rotation = Phase == DioPhase.Phase2DarknessCrystal ? Phase2Rotation : Phase1Rotation;
        var id = rotation[_rotationIndex % rotation.Length];
        return Patterns[id];
    }
}
