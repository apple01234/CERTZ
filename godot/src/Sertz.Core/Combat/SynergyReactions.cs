namespace Sertz.Core.Combat;

/// <summary>
/// 상태이상 간 시너지 반응 5종:
/// 0. 서약 초신성 (OathSupernova): 출혈 + 감전 + 낙인 → 연쇄 폭발 + 기절
/// 1. 혈액 폭발 (BloodBurst): 출혈 + 낙인 → 축적 스택 비례 폭딜 + 공명 회복
/// 2. 연쇄 뇌관 (ChainDetonator): 감전 + 낙인 → 주변 최대 3체 연쇄 전격 + 경직
/// 3. 과부하 (Overload): 냉기 + 감전 → 방어 파쇄 + 쇠약 + 대형 충격파
/// 4. 빙결 파쇄 (ShatterFrost): 냉기 + 출혈 → 방어 관통
/// </summary>
public enum SynergyReactionType
{
    BloodBurst,
    ChainDetonator,
    Overload,
    ShatterFrost,
    OathSupernova,
}

public sealed record SynergyTriggerResult(
    SynergyReactionType Type,
    string DisplayName,
    string Subtitle,
    int BonusDamage,
    int ChainTargets,
    double BlastRadiusPx,
    double ResonanceGain,
    int HitstopMs,
    double CameraTrauma,
    double ArmorShredBonus,
    IReadOnlyList<ActiveStatus> RemainingStatuses
);

public readonly record struct SynergyContext(
    double AttackerAtk,
    double SynergyPowerMultiplier = 1.0,
    bool PreserveOneBleedStack = false,
    int ExtraChainTargets = 0,
    bool ForceDetonateSingleStack = false
);

public static class SynergyReactions
{
    /// <summary>
    /// 현재 대상의 상태이상 목록에서 발동 가능한 시너지 폭발을 우선순위대로 검사해 적용한다.
    /// 우선순위: 서약 초신성 → 혈액 폭발 → 연쇄 뇌관 → 과부하 → 빙결 파쇄.
    /// </summary>
    public static SynergyTriggerResult? TryTrigger(
        IReadOnlyList<ActiveStatus> currentStatuses,
        in SynergyContext context)
    {
        var agg = StatusEffects.Aggregate(currentStatuses);
        double power = Math.Max(0.5, context.SynergyPowerMultiplier);
        int bleed = agg.GetValueOrDefault(StatusKey.Bleed, 0);
        int mark = agg.GetValueOrDefault(StatusKey.Mark, 0);
        int shock = agg.GetValueOrDefault(StatusKey.Shock, 0);
        int chill = agg.GetValueOrDefault(StatusKey.Chill, 0);

        int requiredBleed = context.ForceDetonateSingleStack ? 1 : 2;

        // 0. 서약 초신성 (3중 수렴): 출혈 + 감전 + 낙인 → 전장 연쇄 폭발 + 공명 대폭 회복
        if (bleed >= 1 && shock >= 1 && mark >= 1)
        {
            double scale = 2.15 + (bleed * 0.35) + (shock * 0.35) + (mark * 0.30);
            int dmg = Math.Max(1, (int)Math.Round(context.AttackerAtk * scale * power, MidpointRounding.AwayFromZero));

            var next = StatusEffects.RemoveStatuses(currentStatuses, StatusKey.Bleed, StatusKey.Shock, StatusKey.Mark);
            if (context.PreserveOneBleedStack)
                next = StatusEffects.ApplyStatus(next, StatusKey.Bleed, 1, 4000);
            next = StatusEffects.ApplyStatus(next, StatusKey.Stun, 1, 650);

            return new SynergyTriggerResult(
                Type: SynergyReactionType.OathSupernova,
                DisplayName: "서약 초신성",
                Subtitle: $"출혈 {bleed} × 감전 {shock} × 낙인 {mark} 3원 공명 폭발!",
                BonusDamage: dmg,
                ChainTargets: 4 + Math.Max(0, context.ExtraChainTargets),
                BlastRadiusPx: 230.0,
                ResonanceGain: 32.0 + (bleed + shock) * 2.5,
                HitstopMs: 85,
                CameraTrauma: 0.65,
                ArmorShredBonus: 0.30,
                RemainingStatuses: next
            );
        }

        // 1. 혈액 폭발: 출혈 + 낙인
        if (bleed >= requiredBleed && mark >= 1)
        {
            double scale = 1.35 + (bleed * 0.35) + (mark * 0.25);
            int dmg = Math.Max(1, (int)Math.Round(context.AttackerAtk * scale * power, MidpointRounding.AwayFromZero));

            var next = StatusEffects.RemoveStatuses(currentStatuses, StatusKey.Bleed, StatusKey.Mark);
            if (context.PreserveOneBleedStack)
            {
                next = StatusEffects.ApplyStatus(next, StatusKey.Bleed, 1, 4000);
            }

            return new SynergyTriggerResult(
                Type: SynergyReactionType.BloodBurst,
                DisplayName: "혈액 폭발",
                Subtitle: $"출혈 {bleed} × 낙인 {mark} 기폭",
                BonusDamage: dmg,
                ChainTargets: 0,
                BlastRadiusPx: 120.0,
                ResonanceGain: 18.0 + bleed * 3.0,
                HitstopMs: 55,
                CameraTrauma: 0.42,
                ArmorShredBonus: 0.10,
                RemainingStatuses: next
            );
        }

        // 2. 연쇄 뇌관: 감전 + 낙인
        if (shock >= 1 && mark >= 1)
        {
            double scale = 1.15 + (shock * 0.40) + (mark * 0.20);
            int dmg = Math.Max(1, (int)Math.Round(context.AttackerAtk * scale * power, MidpointRounding.AwayFromZero));

            var next = StatusEffects.RemoveStatuses(currentStatuses, StatusKey.Shock, StatusKey.Mark);
            next = StatusEffects.ApplyStatus(next, StatusKey.Stun, 1, 450);

            return new SynergyTriggerResult(
                Type: SynergyReactionType.ChainDetonator,
                DisplayName: "연쇄 뇌관",
                Subtitle: $"감전 {shock} × 낙인 {mark} 연쇄 전격",
                BonusDamage: dmg,
                ChainTargets: 3 + Math.Max(0, context.ExtraChainTargets),
                BlastRadiusPx: 180.0,
                ResonanceGain: 16.0,
                HitstopMs: 45,
                CameraTrauma: 0.34,
                ArmorShredBonus: 0.0,
                RemainingStatuses: next
            );
        }

        // 3. 과부하: 냉기 + 감전
        if (chill >= 1 && shock >= 1)
        {
            double scale = 1.45 + (chill * 0.25) + (shock * 0.35);
            int dmg = Math.Max(1, (int)Math.Round(context.AttackerAtk * scale * power, MidpointRounding.AwayFromZero));

            var next = StatusEffects.RemoveStatuses(currentStatuses, StatusKey.Chill, StatusKey.Shock);
            next = StatusEffects.ApplyStatus(next, StatusKey.Weaken, 2, 4000);

            return new SynergyTriggerResult(
                Type: SynergyReactionType.Overload,
                DisplayName: "과부하",
                Subtitle: $"냉기 {chill} × 감전 {shock} 충격파",
                BonusDamage: dmg,
                ChainTargets: 1 + Math.Max(0, context.ExtraChainTargets),
                BlastRadiusPx: 155.0,
                ResonanceGain: 20.0,
                HitstopMs: 65,
                CameraTrauma: 0.50,
                ArmorShredBonus: 0.25,
                RemainingStatuses: next
            );
        }

        // 4. 빙결 파쇄: 냉기 + 출혈 → 얼어붙은 출혈이 산산조각 나며 방어 관통 폭딜
        if (chill >= 1 && bleed >= 1)
        {
            double scale = 1.50 + (chill * 0.30) + (bleed * 0.32);
            int dmg = Math.Max(1, (int)Math.Round(context.AttackerAtk * scale * power, MidpointRounding.AwayFromZero));

            var next = StatusEffects.RemoveStatuses(currentStatuses, StatusKey.Chill, StatusKey.Bleed);
            if (context.PreserveOneBleedStack)
                next = StatusEffects.ApplyStatus(next, StatusKey.Bleed, 1, 4000);

            return new SynergyTriggerResult(
                Type: SynergyReactionType.ShatterFrost,
                DisplayName: "빙결 파쇄",
                Subtitle: $"냉기 {chill} × 출혈 {bleed} 혈빙 산산조각",
                BonusDamage: dmg,
                ChainTargets: 2 + Math.Max(0, context.ExtraChainTargets),
                BlastRadiusPx: 145.0,
                ResonanceGain: 22.0,
                HitstopMs: 60,
                CameraTrauma: 0.46,
                ArmorShredBonus: 0.20,
                RemainingStatuses: next
            );
        }

        return null;
    }
}
