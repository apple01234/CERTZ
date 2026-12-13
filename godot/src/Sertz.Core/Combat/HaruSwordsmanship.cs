namespace Sertz.Core.Combat;

/// <summary>
/// 하루의 검술 계보 (전사 → 버서커):
/// 양보다 질 원칙에 따라 단일 계보의 고유 자원(검기·공명)과
/// 4스킬 연계 루프(출혈 → 낙인 → 기폭 → 일섬)를 완성한다.
/// </summary>
public enum HaruJobTier
{
    Warrior,   // 1차: 무명의 고대검을 깨운 전사
    Berserker, // 2차 각성: 공명 폭주 버서커
}

public enum HaruSkillId
{
    CrimsonSlash,       // 1: 열상 베기 — 출혈 부여 + 검기 수급
    StarlightBrand,     // 2: 별빛 낙인 — 낙인 부여 + 출혈 대상 적중 시 공명 급증
    ResonanceDetonate,  // 3: 공명 기폭 — 상태이상 시너지 강제 폭발
    Issen,              // 4: 일섬 — 검기·공명 연계 고속 발도, 낙인/출혈 시 확정 치명타
}

public sealed record HaruSkillSpec(
    HaruSkillId Id,
    string Name,
    string RoleTag,
    double BaseMultiplier,
    double SwordAuraCost,
    double SwordAuraGain,
    double ResonanceGain,
    int CooldownMs,
    StatusKey? InflictedStatus,
    int InflictedStacks,
    bool ForcesSynergyDetonation,
    bool GuaranteedCritOnMarkedOrBleeding
);

public sealed record SkillCastOutcome(
    bool Succeeded,
    string? FailureReason,
    HaruSkillSpec Spec,
    DamageResult? Damage,
    SynergyTriggerResult? Synergy,
    IReadOnlyList<ActiveStatus> UpdatedTargetStatuses,
    bool BerserkerAutoAwakened
);

public sealed class HaruSwordsmanship
{
    public const double MaxSwordAura = 100.0;
    public const double MaxResonance = 100.0;
    public const int BerserkerDurationMs = 9000;

    public static readonly IReadOnlyDictionary<HaruSkillId, HaruSkillSpec> Skills =
        new Dictionary<HaruSkillId, HaruSkillSpec>
        {
            [HaruSkillId.CrimsonSlash] = new(
                HaruSkillId.CrimsonSlash, "열상 베기", "출혈",
                BaseMultiplier: 1.25, SwordAuraCost: 0, SwordAuraGain: 18, ResonanceGain: 10,
                CooldownMs: 2200, InflictedStatus: StatusKey.Bleed, InflictedStacks: 2,
                ForcesSynergyDetonation: false, GuaranteedCritOnMarkedOrBleeding: false
            ),
            [HaruSkillId.StarlightBrand] = new(
                HaruSkillId.StarlightBrand, "별빛 낙인", "낙인",
                BaseMultiplier: 1.35, SwordAuraCost: 15, SwordAuraGain: 0, ResonanceGain: 16,
                CooldownMs: 3200, InflictedStatus: StatusKey.Mark, InflictedStacks: 2,
                ForcesSynergyDetonation: false, GuaranteedCritOnMarkedOrBleeding: false
            ),
            [HaruSkillId.ResonanceDetonate] = new(
                HaruSkillId.ResonanceDetonate, "공명 기폭", "기폭",
                BaseMultiplier: 1.60, SwordAuraCost: 25, SwordAuraGain: 0, ResonanceGain: 12,
                CooldownMs: 4500, InflictedStatus: StatusKey.Shock, InflictedStacks: 1,
                ForcesSynergyDetonation: true, GuaranteedCritOnMarkedOrBleeding: false
            ),
            [HaruSkillId.Issen] = new(
                HaruSkillId.Issen, "일섬", "일섬",
                BaseMultiplier: 2.65, SwordAuraCost: 40, SwordAuraGain: 0, ResonanceGain: 0,
                CooldownMs: 7000, InflictedStatus: StatusKey.Bleed, InflictedStacks: 1,
                ForcesSynergyDetonation: true, GuaranteedCritOnMarkedOrBleeding: true
            ),
        };

    public HaruJobTier JobTier { get; private set; } = HaruJobTier.Warrior;
    public double SwordAura { get; private set; }
    public double Resonance { get; private set; }
    public int BerserkerRemainingMs { get; private set; }

    private readonly Dictionary<HaruSkillId, int> _cooldowns = new()
    {
        [HaruSkillId.CrimsonSlash] = 0,
        [HaruSkillId.StarlightBrand] = 0,
        [HaruSkillId.ResonanceDetonate] = 0,
        [HaruSkillId.Issen] = 0,
    };

    public bool IsBerserkerActive => BerserkerRemainingMs > 0;
    public double CurrentAttackSpeedBonus => IsBerserkerActive ? 0.25 : 0.0;
    public double CurrentRageMultiplier => IsBerserkerActive ? 1.45 : 1.0;

    public int GetCooldownMs(HaruSkillId id) => _cooldowns[id];

    public void AddResources(double auraDelta, double resonanceDelta)
    {
        SwordAura = Math.Clamp(SwordAura + auraDelta, 0.0, MaxSwordAura);
        Resonance = Math.Clamp(Resonance + resonanceDelta, 0.0, MaxResonance);
    }

    public void Tick(int deltaMs)
    {
        if (deltaMs <= 0) return;

        foreach (var id in _cooldowns.Keys.ToArray())
        {
            if (_cooldowns[id] > 0)
            {
                _cooldowns[id] = Math.Max(0, _cooldowns[id] - deltaMs);
            }
        }

        if (BerserkerRemainingMs > 0)
        {
            BerserkerRemainingMs = Math.Max(0, BerserkerRemainingMs - deltaMs);
            if (BerserkerRemainingMs == 0)
            {
                JobTier = HaruJobTier.Warrior;
            }
        }
    }

    public bool TryAwakenBerserker()
    {
        if (Resonance < MaxResonance) return false;
        Resonance = 0.0;
        JobTier = HaruJobTier.Berserker;
        BerserkerRemainingMs = BerserkerDurationMs;
        SwordAura = Math.Min(MaxSwordAura, SwordAura + 35.0);
        return true;
    }

    public SkillCastOutcome TryCastSkill(
        HaruSkillId id,
        double attackerAtk,
        double baseCritChance,
        double critDamageMult,
        IReadOnlyList<ActiveStatus> targetStatuses,
        in DefenderStats defender,
        double relicAdditiveBonus = 0.0,
        double relicMultiplicativeBonus = 1.0,
        double synergyPowerMultiplier = 1.0,
        bool preserveOneBleed = false,
        int extraChainTargets = 0,
        bool isCounterWindow = false,
        double critRoll01 = 0.5)
    {
        var spec = Skills[id];
        if (_cooldowns[id] > 0)
        {
            return new SkillCastOutcome(false, "재사용 대기 중", spec, null, null, targetStatuses, false);
        }

        double effectiveAuraCost = IsBerserkerActive ? Math.Floor(spec.SwordAuraCost * 0.75) : spec.SwordAuraCost;
        if (SwordAura < effectiveAuraCost)
        {
            return new SkillCastOutcome(false, "검기 부족", spec, null, null, targetStatuses, false);
        }

        SwordAura = Math.Clamp(SwordAura - effectiveAuraCost + spec.SwordAuraGain, 0.0, MaxSwordAura);
        _cooldowns[id] = IsBerserkerActive ? (int)Math.Round(spec.CooldownMs * 0.8) : spec.CooldownMs;

        var updatedStatuses = targetStatuses;
        var beforeAgg = StatusEffects.Aggregate(updatedStatuses);

        if (spec.InflictedStatus is StatusKey inflicted)
        {
            int stacks = IsBerserkerActive && inflicted == StatusKey.Bleed
                ? spec.InflictedStacks + 1
                : spec.InflictedStacks;
            updatedStatuses = StatusEffects.ApplyStatus(updatedStatuses, inflicted, stacks);
        }

        // 연계 보너스: 출혈 상태 대상에게 별빛 낙인 적중 시 공명 추가 수급
        double bonusResonance = spec.ResonanceGain;
        if (id == HaruSkillId.StarlightBrand && beforeAgg.GetValueOrDefault(StatusKey.Bleed, 0) > 0)
        {
            bonusResonance += 14.0;
        }

        var afterAgg = StatusEffects.Aggregate(updatedStatuses);
        bool markedOrBleeding = afterAgg.GetValueOrDefault(StatusKey.Mark, 0) > 0 ||
                                afterAgg.GetValueOrDefault(StatusKey.Bleed, 0) > 0;
        double effectiveCritChance = Math.Clamp(baseCritChance + StatusEffects.CritChanceBonus(updatedStatuses), 0.0, 1.0);
        bool isCrit = (spec.GuaranteedCritOnMarkedOrBleeding && markedOrBleeding) || critRoll01 < effectiveCritChance;

        double statusMult = StatusEffects.ReceivedDamageMultiplier(updatedStatuses);
        var dmgInput = new DamageInput(
            AtkTotal: attackerAtk,
            SkillMultiplier: spec.BaseMultiplier,
            IsSkill: true,
            ClassSkillMultiplier: JobTier == HaruJobTier.Berserker ? 1.15 : 1.0,
            IsAwakened: IsBerserkerActive,
            SkillTier: id == HaruSkillId.Issen ? 3 : 1,
            RageMultiplier: CurrentRageMultiplier,
            ResonanceBonus: (Resonance / MaxResonance) * 0.35,
            RelicAdditiveBonus: relicAdditiveBonus,
            RelicMultiplicativeBonus: relicMultiplicativeBonus,
            StatusReceivedMultiplier: statusMult,
            IsCritical: isCrit,
            CriticalDamageMultiplier: critDamageMult,
            IsCounterWindow: isCounterWindow
        );

        var damageResult = DamageModel.Resolve(in dmgInput, in defender);

        SynergyTriggerResult? synergy = null;
        if (spec.ForcesSynergyDetonation)
        {
            var synCtx = new SynergyContext(
                AttackerAtk: attackerAtk,
                SynergyPowerMultiplier: synergyPowerMultiplier * (IsBerserkerActive ? 1.25 : 1.0),
                PreserveOneBleedStack: preserveOneBleed,
                ExtraChainTargets: extraChainTargets,
                ForceDetonateSingleStack: id == HaruSkillId.ResonanceDetonate
            );
            synergy = SynergyReactions.TryTrigger(updatedStatuses, in synCtx);
            if (synergy is not null)
            {
                updatedStatuses = synergy.RemainingStatuses;
                bonusResonance += synergy.ResonanceGain;
            }
        }

        Resonance = Math.Clamp(Resonance + bonusResonance, 0.0, MaxResonance);
        bool autoAwakened = !IsBerserkerActive && Resonance >= MaxResonance && TryAwakenBerserker();

        return new SkillCastOutcome(
            Succeeded: true,
            FailureReason: null,
            Spec: spec,
            Damage: damageResult,
            Synergy: synergy,
            UpdatedTargetStatuses: updatedStatuses,
            BerserkerAutoAwakened: autoAwakened
        );
    }
}
