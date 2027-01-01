namespace Sertz.Core.Combat;

/// <summary>
/// DDD 최우선 과제: 전투 조작·타격감·히트스톱 순수 상태 머신.
/// - 3단 콤보 (각 단계별 고유 선딜·활성·후딜·배율·넉백·히트스톱)
/// - 150ms 입력 버퍼 (공격·대시·스킬 선입력 보존)
/// - 대시 캔슬 (공격 후딜을 대시로 즉시 절단)
/// - 저스트 회피(Perfect Dodge) 140ms 윈도우 + 반격 강화 버프
/// - 접근성 흔들림/섬광 강도 설정 반영
/// </summary>
public enum CombatActionType
{
    None,
    Attack,
    Dash,
    Skill1,
    Skill2,
    Skill3,
    Skill4,
}

public enum CombatPhase
{
    Idle,
    AttackStartup,
    AttackActive,
    AttackRecovery,
    Dashing,
    Staggered,
}

public sealed record AccessibilityConfig(
    double ScreenShakeScale = 1.0,
    double FlashIntensityScale = 1.0,
    bool HitstopEnabled = true
)
{
    public double ClampedShake => Math.Clamp(ScreenShakeScale, 0.0, 1.0);
    public double ClampedFlash => Math.Clamp(FlashIntensityScale, 0.0, 1.0);
}

public sealed record ComboHitSpec(
    int Step,
    string Name,
    double DamageMultiplier,
    int StartupMs,
    int ActiveMs,
    int RecoveryMs,
    double KnockbackForce,
    int HitstopMs,
    double CameraTrauma,
    double SwordAuraGain
);

public readonly record struct CombatStepEvent(
    bool AttackStarted,
    ComboHitSpec? ActiveComboHit,
    bool DashStarted,
    bool DashCancelledRecovery,
    CombatActionType TriggeredSkill
);

public readonly record struct PerfectDodgeResult(
    bool Triggered,
    int ExtendedInvulnMs,
    int SlowMoMs,
    double SwordAuraGain,
    double ResonanceGain,
    int CounterBuffDurationMs
);

public readonly record struct ImpactFeedback(
    int HitstopMs,
    double CameraTrauma,
    double FlashAlpha,
    double KnockbackForce
);

public sealed class ActionCombatController
{
    public const int InputBufferWindowMs = 150;
    public const int ComboResetWindowMs = 750;
    public const int DashDurationMs = 180;
    public const int DashInvulnMs = 360;
    public const int DashCooldownMs = 850;
    public const int PerfectDodgeWindowMs = 140;

    public static readonly IReadOnlyList<ComboHitSpec> ComboSpecs =
    [
        new(1, "1단: 가로 베기", 1.00, 65, 95, 160, 140.0, 28, 0.14, 8.0),
        new(2, "2단: 역검 베기", 1.18, 75, 100, 180, 175.0, 36, 0.20, 10.0),
        new(3, "3단: 고대검 일격", 1.55, 105, 120, 240, 290.0, 60, 0.34, 16.0),
    ];

    public CombatPhase Phase { get; private set; } = CombatPhase.Idle;
    public int ComboStep { get; private set; }
    public int PhaseTimerMs { get; private set; }
    public int ComboExpireTimerMs { get; private set; }
    public int DashCooldownTimerMs { get; private set; }
    public int InvulnTimerMs { get; private set; }
    public int PerfectDodgeTimerMs { get; private set; }
    public int CounterEmpowerTimerMs { get; private set; }
    public int HitstopTimerMs { get; private set; }

    private CombatActionType _bufferedAction = CombatActionType.None;
    private int _bufferRemainingMs;
    private int _skillWaitMs;
    private bool _perfectDodgeConsumedThisDash;

    public bool IsInvulnerable => InvulnTimerMs > 0;
    public bool IsCounterEmpowered => CounterEmpowerTimerMs > 0;
    public bool IsInHitstop => HitstopTimerMs > 0;
    public CombatActionType BufferedAction => _bufferRemainingMs > 0 ? _bufferedAction : CombatActionType.None;

    public void QueueInput(CombatActionType action, int skillCooldownMs = 0)
    {
        if (action == CombatActionType.None || skillCooldownMs >= InputBufferWindowMs) return;
        // A held attack must not replace the player's dodge or queued skill.
        if (BufferedAction == CombatActionType.Dash && DashCooldownTimerMs < _bufferRemainingMs) return;
        if (action == CombatActionType.Attack && BufferedAction is >= CombatActionType.Skill1) return;
        if (action == CombatActionType.Dash && DashCooldownTimerMs >= InputBufferWindowMs) return;
        _bufferedAction = action;
        _bufferRemainingMs = InputBufferWindowMs;
        _skillWaitMs = skillCooldownMs;
    }

    public CombatStepEvent Tick(int deltaMs, double attackSpeedMultiplier = 1.0)
    {
        if (deltaMs <= 0)
        {
            return new CombatStepEvent(false, null, false, false, CombatActionType.None);
        }

        // Skill timers, unlike the input window, also advance during hitstop.
        bool becomesReady = _skillWaitMs > 0 && _skillWaitMs <= deltaMs;
        _skillWaitMs = Math.Max(0, _skillWaitMs - deltaMs);
        // 히트스톱 중에도 입력 버퍼는 유지하되 만료시키지 않는다 (손맛 보장)
        if (HitstopTimerMs > 0)
        {
            HitstopTimerMs = Math.Max(0, HitstopTimerMs - deltaMs);
            return new CombatStepEvent(false, null, false, false, CombatActionType.None);
        }

        double speed = Math.Clamp(attackSpeedMultiplier, 0.5, 2.2);
        int scaledAttackDelta = Math.Max(1, (int)Math.Round(deltaMs * speed));

        DashCooldownTimerMs = Math.Max(0, DashCooldownTimerMs - deltaMs);
        InvulnTimerMs = Math.Max(0, InvulnTimerMs - deltaMs);
        PerfectDodgeTimerMs = Math.Max(0, PerfectDodgeTimerMs - deltaMs);
        CounterEmpowerTimerMs = Math.Max(0, CounterEmpowerTimerMs - deltaMs);

        if (_bufferRemainingMs > 0)
        {
            // Preserve the first usable tick when cooldown and buffer end in the same frame.
            _bufferRemainingMs = Math.Max(becomesReady ? 1 : 0, _bufferRemainingMs - deltaMs);
            if (_bufferRemainingMs == 0)
            {
                _bufferedAction = CombatActionType.None;
            }
        }

        if (Phase == CombatPhase.Idle && ComboExpireTimerMs > 0)
        {
            ComboExpireTimerMs = Math.Max(0, ComboExpireTimerMs - deltaMs);
            if (ComboExpireTimerMs == 0)
            {
                ComboStep = 0;
            }
        }

        // 상태 타이머 진행
        if (Phase is CombatPhase.AttackStartup or CombatPhase.AttackActive or CombatPhase.AttackRecovery)
        {
            PhaseTimerMs -= scaledAttackDelta;
            if (PhaseTimerMs <= 0)
            {
                AdvanceAttackPhase();
            }
        }
        else if (Phase is CombatPhase.Dashing or CombatPhase.Staggered)
        {
            PhaseTimerMs -= deltaMs;
            if (PhaseTimerMs <= 0)
            {
                Phase = CombatPhase.Idle;
                PhaseTimerMs = 0;
            }
        }

        // 대시 캔슬: 공격 선딜/후딜에서도 즉시 대시 가능
        if (_bufferRemainingMs > 0 && _bufferedAction == CombatActionType.Dash && CanStartDash())
        {
            bool cancelledRecovery = Phase is CombatPhase.AttackRecovery or CombatPhase.AttackStartup;
            StartDash();
            ConsumeBuffer();
            return new CombatStepEvent(false, null, true, cancelledRecovery, CombatActionType.None);
        }

        // 콤보 연결 및 Idle 상태 입력 소비
        if (_bufferRemainingMs > 0 && _skillWaitMs == 0 && CanConsumeOffenseAction())
        {
            var action = _bufferedAction;
            if (action == CombatActionType.Attack)
            {
                var hit = StartNextComboHit();
                ConsumeBuffer();
                return new CombatStepEvent(true, hit, false, false, CombatActionType.None);
            }

            if (action is CombatActionType.Skill1 or CombatActionType.Skill2 or CombatActionType.Skill3 or CombatActionType.Skill4)
            {
                // Recovery starts only after a successful cast.
                ConsumeBuffer();
                return new CombatStepEvent(false, null, false, false, action);
            }
        }

        return new CombatStepEvent(false, null, false, false, CombatActionType.None);
    }

    /// <summary>
    /// 적의 공격이 플레이어 판정에 스쳤을 때 저스트 회피(Perfect Dodge)를 판정한다.
    /// </summary>
    public PerfectDodgeResult EvaluateIncomingThreat(int extraWindowMs = 0)
    {
        if (InvulnTimerMs == 0 || _perfectDodgeConsumedThisDash)
        {
            return new PerfectDodgeResult(false, 0, 0, 0, 0, 0);
        }

        int elapsed = DashInvulnMs - InvulnTimerMs;
        bool inWindow = elapsed < PerfectDodgeWindowMs + Math.Max(0, extraWindowMs);
        if (!inWindow)
        {
            return new PerfectDodgeResult(false, 0, 0, 0, 0, 0);
        }

        _perfectDodgeConsumedThisDash = true;
        InvulnTimerMs = Math.Max(InvulnTimerMs, 520);
        CounterEmpowerTimerMs = 2400;
        DashCooldownTimerMs = Math.Max(0, DashCooldownTimerMs - 350);

        return new PerfectDodgeResult(
            Triggered: true,
            ExtendedInvulnMs: 520,
            SlowMoMs: 140,
            SwordAuraGain: 25.0,
            ResonanceGain: 20.0,
            CounterBuffDurationMs: 2400
        );
    }

    public ImpactFeedback TriggerImpact(
        int baseHitstopMs,
        double baseTrauma,
        double baseFlashAlpha,
        double knockbackForce,
        AccessibilityConfig accessibility)
    {
        int hitstop = accessibility.HitstopEnabled ? Math.Clamp(baseHitstopMs, 0, 120) : 0;
        if (hitstop > HitstopTimerMs)
        {
            HitstopTimerMs = hitstop;
        }

        return new ImpactFeedback(
            HitstopMs: hitstop,
            CameraTrauma: DamageModel.Clean(Math.Clamp(baseTrauma, 0.0, 1.0) * accessibility.ClampedShake),
            FlashAlpha: DamageModel.Clean(Math.Clamp(baseFlashAlpha, 0.0, 1.0) * accessibility.ClampedFlash),
            KnockbackForce: Math.Max(0.0, knockbackForce)
        );
    }

    public void ApplyStagger(int durationMs)
    {
        if (IsInvulnerable) return;
        Phase = CombatPhase.Staggered;
        PhaseTimerMs = Math.Max(100, durationMs);
        ComboStep = 0;
        ComboExpireTimerMs = 0;
    }

    public ComboHitSpec? CurrentComboSpec => ComboStep is >= 1 and <= 3 ? ComboSpecs[ComboStep - 1] : null;

    public void StartSkillRecovery()
    {
        Phase = CombatPhase.AttackRecovery;
        PhaseTimerMs = 150;
        ComboExpireTimerMs = ComboResetWindowMs;
    }

    private bool CanStartDash() =>
        DashCooldownTimerMs <= 0 &&
        Phase is CombatPhase.Idle or CombatPhase.AttackRecovery or CombatPhase.AttackStartup;

    private bool CanConsumeOffenseAction() =>
        Phase == CombatPhase.Idle ||
        (Phase == CombatPhase.AttackRecovery && PhaseTimerMs <= 70);

    private void StartDash()
    {
        Phase = CombatPhase.Dashing;
        PhaseTimerMs = DashDurationMs;
        DashCooldownTimerMs = DashCooldownMs;
        InvulnTimerMs = DashInvulnMs;
        PerfectDodgeTimerMs = PerfectDodgeWindowMs;
        _perfectDodgeConsumedThisDash = false;
    }

    private ComboHitSpec StartNextComboHit()
    {
        ComboStep = ComboStep >= 3 ? 1 : ComboStep + 1;
        var spec = ComboSpecs[ComboStep - 1];
        Phase = CombatPhase.AttackStartup;
        PhaseTimerMs = spec.StartupMs;
        ComboExpireTimerMs = ComboResetWindowMs;
        return spec;
    }

    private void AdvanceAttackPhase()
    {
        var spec = CurrentComboSpec;
        if (spec is null)
        {
            Phase = CombatPhase.Idle;
            PhaseTimerMs = 0;
            return;
        }

        if (Phase == CombatPhase.AttackStartup)
        {
            Phase = CombatPhase.AttackActive;
            PhaseTimerMs = spec.ActiveMs;
        }
        else if (Phase == CombatPhase.AttackActive)
        {
            Phase = CombatPhase.AttackRecovery;
            PhaseTimerMs = spec.RecoveryMs;
        }
        else
        {
            Phase = CombatPhase.Idle;
            PhaseTimerMs = 0;
            ComboExpireTimerMs = ComboResetWindowMs;
        }
    }

    private void ConsumeBuffer()
    {
        _bufferedAction = CombatActionType.None;
        _bufferRemainingMs = 0;
    }
}
