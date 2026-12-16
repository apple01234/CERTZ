namespace Sertz.Core.Combat;

/// <summary>
/// SERTZ 순수 피해·방어 수학 모델.
/// 기존 damageModel.ts(합연산 버프 캡 2.0)와 defense.ts(최대 감면 75%, 최소 피해 1)를
/// Godot 런타임 비의존 순수 C# 모듈로 이식하고, 유물 곱연산(희귀 시너지)과
/// 상태이상 받는 피해 배율을 일관된 단일 파이프라인으로 통합한다.
/// </summary>
public readonly record struct DamageInput(
    double AtkTotal,
    double SkillMultiplier,
    bool IsSkill,
    double ClassSkillMultiplier = 1.0,
    bool IsAwakened = false,
    int SkillTier = 1,
    int UltimateSlot = 0,
    double UltimateBurst = 1.0,
    double RageMultiplier = 1.0,
    double ResonanceBonus = 0.0,
    double RelicAdditiveBonus = 0.0,
    double RelicMultiplicativeBonus = 1.0,
    double StatusReceivedMultiplier = 1.0,
    bool IsCritical = false,
    double CriticalDamageMultiplier = 1.65,
    bool IsCounterWindow = false,
    double CounterBonusMultiplier = 1.35
);

public readonly record struct DefenderStats(
    double FlatDefense = 0.0,
    double DefensePercent = 0.0,
    double ArmorShredPercent = 0.0
);

public readonly record struct DamageResult(
    int FinalDamage,
    int RawBeforeDefense,
    double AppliedMultiplier,
    double EffectiveReductionPercent,
    bool IsCritical,
    bool HitCounterWindow
);

public static class DamageModel
{
    public const double AwakenedSkillMult = 1.12;
    public const double FirstUltimateMult = 3.0;
    public const double SecondUltimateMult = 5.0;
    public const double SkillBasePower = 1.25;
    public const double TierLadderStep = 0.22;

    /// <summary>
    /// 합연산 버프 레이어 상한 (2.0 → 최대 ×3.0).
    /// 기본공격과 버프 중첩 간 격차 폭주를 막는다.
    /// </summary>
    public const double BuffSumCap = 2.0;

    /// <summary>
    /// 방어 비율 감소율 상한 (75%). 보스 무적화를 차단한다.
    /// </summary>
    public const double MaxDefenseReduction = 0.75;

    /// <summary>
    /// 유물 희귀 곱연산 상한 — Balatro식 기하급수 시너지를 허용하되 오버플로를 방지한다.
    /// </summary>
    public const double MaxRelicMultiplicative = 12.0;

    public static double ComputeMultiplier(in DamageInput input)
    {
        bool isUlt = input.UltimateSlot is 1 or 2;
        double awakened = input.IsSkill && input.IsAwakened && !isUlt ? AwakenedSkillMult : 1.0;
        double burst = isUlt ? Math.Max(0.5, input.UltimateBurst) : 1.0;
        double ultMult = (input.UltimateSlot switch
        {
            1 => FirstUltimateMult,
            2 => SecondUltimateMult,
            _ => 1.0,
        }) * burst;

        double tierScale = input.IsSkill && !isUlt
            ? (1.0 + TierLadderStep * Math.Max(0, input.SkillTier - 1)) * SkillBasePower
            : 1.0;

        // 버프 레이어: 합산 + BUFF_SUM_CAP(2.0) 고정
        double rageAdd = Math.Max(0.0, (input.RageMultiplier <= 0 ? 1.0 : input.RageMultiplier) - 1.0);
        double resonanceAdd = Math.Max(0.0, input.ResonanceBonus);
        double relicAdd = input.IsSkill ? Math.Max(0.0, input.RelicAdditiveBonus) : Math.Max(0.0, input.RelicAdditiveBonus * 0.5);
        double buffSum = Math.Min(BuffSumCap, rageAdd + resonanceAdd + relicAdd);

        double skillBase = input.IsSkill
            ? Math.Max(0.05, input.SkillMultiplier) * Math.Max(0.1, input.ClassSkillMultiplier) * awakened * tierScale * ultMult
            : Math.Max(0.05, input.SkillMultiplier);

        double relicMult = Math.Clamp(input.RelicMultiplicativeBonus <= 0 ? 1.0 : input.RelicMultiplicativeBonus, 0.25, MaxRelicMultiplicative);
        double statusMult = Math.Clamp(input.StatusReceivedMultiplier <= 0 ? 1.0 : input.StatusReceivedMultiplier, 0.5, StatusEffects.MaxReceivedMultiplier * 1.5);
        double counterMult = input.IsCounterWindow ? Math.Max(1.0, input.CounterBonusMultiplier) : 1.0;

        return Clean(skillBase * (1.0 + buffSum) * relicMult * statusMult * counterMult);
    }

    // Diminishing returns keep early armour useful without making small hits disappear.
    public static int IncomingDamage(int raw, int defense, double takenMultiplier)
    {
        double reduction = Math.Min(MaxDefenseReduction, Math.Max(0, defense) / (100.0 + Math.Max(0, defense)));
        return Math.Max(1, (int)Math.Round(raw * (1 - reduction) * takenMultiplier, MidpointRounding.AwayFromZero));
    }

    public static int MitigateEnemyDamage(double rawDamage, in DefenderStats defender, out double effectiveReductionPct)
    {
        double flat = Math.Max(0.0, defender.FlatDefense);
        double shred = Math.Clamp(defender.ArmorShredPercent, 0.0, 0.65);
        double pct = Math.Min(MaxDefenseReduction, Math.Max(0.0, defender.DefensePercent * (1.0 - shred)));
        effectiveReductionPct = pct;

        if (flat <= 0.0 && pct <= 0.0)
        {
            return Math.Max(1, (int)Math.Round(rawDamage, MidpointRounding.AwayFromZero));
        }

        double afterFlat = rawDamage - flat;
        if (afterFlat <= 0.0)
        {
            return 1;
        }

        return Math.Max(1, (int)Math.Round(afterFlat * (1.0 - pct), MidpointRounding.AwayFromZero));
    }

    public static DamageResult Resolve(in DamageInput input, in DefenderStats defender)
    {
        double mult = ComputeMultiplier(in input);
        double critMult = input.IsCritical ? Math.Max(1.0, input.CriticalDamageMultiplier) : 1.0;
        double raw = Math.Max(1.0, input.AtkTotal) * mult * critMult;
        int rawInt = Math.Max(1, (int)Math.Round(raw, MidpointRounding.AwayFromZero));
        int finalDamage = MitigateEnemyDamage(raw, in defender, out double reductionPct);

        return new DamageResult(
            FinalDamage: finalDamage,
            RawBeforeDefense: rawInt,
            AppliedMultiplier: mult,
            EffectiveReductionPercent: Clean(reductionPct),
            IsCritical: input.IsCritical,
            HitCounterWindow: input.IsCounterWindow
        );
    }

    internal static double Clean(double value) => Math.Round(value * 1_000_000.0) / 1_000_000.0;
}
