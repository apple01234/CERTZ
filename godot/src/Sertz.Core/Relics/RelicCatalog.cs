namespace Sertz.Core.Relics;

using Sertz.Core.Combat;

/// <summary>
/// Balatro 철학 기반 유물 시스템:
/// - "+5% 공격력"류 단순 스탯 아이템·스타포스 하락·큐브 RNG 전면 폐기.
/// - 모든 유물은 플레이 방식을 바꾸는 [고유 규칙]과 [트레이드오프]를 동시에 가진다.
/// - 동일 시너지 태그를 조합하면 곱연산(×) 증폭으로 기하급수적 빌드가 형성된다.
/// </summary>
public enum RelicTag
{
    Bleed,
    Mark,
    Shock,
    Chill,
    Dodge,
    Berserker,
    GlassCannon,
}

public enum RelicRarity
{
    Oath,     // 서약 (기본 빌드 축)
    Resonant, // 공명 (규칙 변형)
    Ancient,  // 고대 (극적 트레이드오프 + 곱연산 증폭)
}

public sealed record RelicDefinition(
    string Id,
    string Name,
    RelicRarity Rarity,
    IReadOnlyList<RelicTag> Tags,
    string RuleSummary,
    string TradeoffSummary,
    double AdditiveSkillBonus = 0.0,
    double MultiplicativeDamage = 1.0,
    double SynergyPowerMult = 1.0,
    double MaxHpMultiplier = 1.0,
    double DefensePenaltyPercent = 0.0,
    double CritDamageBonus = 0.0,
    double AttackSpeedBonus = 0.0,
    int ExtraPerfectDodgeWindowMs = 0,
    int ExtraChainTargets = 0,
    bool PreserveOneBleedOnDetonate = false,
    bool BasicComboAppliesBleed = false,
    bool DashAppliesShock = false,
    bool PerfectDodgeGrantsShield = false,
    double MarkedMultiplier = 1.0,
    double DodgeCounterMultiplier = 1.0,
    bool ChillOnComboFinisher = false
);

public sealed record RelicBuildProfile(
    IReadOnlyList<RelicDefinition> Equipped,
    double AdditiveSkillBonus,
    double MultiplicativeDamage,
    double SynergyPowerMultiplier,
    double MaxHpMultiplier,
    double IncomingDamageTakenMultiplier,
    double CritDamageBonus,
    double AttackSpeedBonus,
    int ExtraPerfectDodgeWindowMs,
    int ExtraChainTargets,
    bool PreserveOneBleedOnDetonate,
    bool BasicComboAppliesBleed,
    bool DashAppliesShock,
    bool PerfectDodgeGrantsShield,
    bool ChillOnComboFinisher,
    IReadOnlyDictionary<RelicTag, int> TagCounts,
    IReadOnlyList<string> ActiveSynergyNotes,
    double MarkedMultiplier,
    double DodgeCounterMultiplier
)
{
    public int MaxHealth(int baseHp) => Math.Max(80, (int)Math.Round(baseHp * MaxHpMultiplier));

    public double DamageAgainst(IReadOnlyList<ActiveStatus> beforeHit, bool afterPerfectDodge)
    {
        double mult = MultiplicativeDamage;
        if (afterPerfectDodge) mult *= DodgeCounterMultiplier;
        if (MarkedMultiplier != 1 && beforeHit.Any(s => s.Key == StatusKey.Mark && s.Stacks > 0 && s.RemainingMs > 0))
            mult *= MarkedMultiplier;
        return Math.Min(DamageModel.MaxRelicMultiplicative, mult);
    }
}

public static class RelicCatalog
{
    public static readonly IReadOnlyList<RelicDefinition> All =
    [
        new(
            Id: "oath_crimson_circulation",
            Name: "혈액 순환의 서약",
            Rarity: RelicRarity.Oath,
            Tags: [RelicTag.Bleed, RelicTag.Mark],
            RuleSummary: "출혈을 쓰는 기폭 후에도 출혈 1스택 유지. 시너지 피해 ×1.30.",
            TradeoffSummary: "최대 체력이 15% 감소한다.",
            SynergyPowerMult: 1.30,
            MaxHpMultiplier: 0.85,
            PreserveOneBleedOnDetonate: true
        ),
        new(
            Id: "oath_serrated_ancient_edge",
            Name: "톱니 고대검의 각인",
            Rarity: RelicRarity.Oath,
            Tags: [RelicTag.Bleed],
            RuleSummary: "기본 3단 콤보가 출혈을 부여하고 공격 속도가 18% 빨라진다.",
            TradeoffSummary: "받는 피해가 15% 증가한다.",
            DefensePenaltyPercent: 0.15,
            AttackSpeedBonus: 0.18,
            BasicComboAppliesBleed: true
        ),
        new(
            Id: "oath_starlight_pendant_echo",
            Name: "별빛 펜던트의 잔향",
            Rarity: RelicRarity.Oath,
            Tags: [RelicTag.Dodge, RelicTag.Mark],
            RuleSummary: "저스트 회피 판정이 +60ms 넓어지고 성공 시 보호막을 생성하며 시너지 피해 ×1.25.",
            TradeoffSummary: "일반 피격 시 받는 피해가 20% 증가한다.",
            SynergyPowerMult: 1.25,
            DefensePenaltyPercent: 0.20,
            ExtraPerfectDodgeWindowMs: 60,
            PerfectDodgeGrantsShield: true
        ),
        new(
            Id: "oath_volt_dash_coil",
            Name: "과전류 질주 코일",
            Rarity: RelicRarity.Oath,
            Tags: [RelicTag.Shock, RelicTag.Dodge],
            RuleSummary: "대시로 스친 적에게 감전을 부여하고 연쇄 뇌관 전이 대상이 +2 증가한다.",
            TradeoffSummary: "최대 체력이 12% 감소한다.",
            MaxHpMultiplier: 0.88,
            ExtraChainTargets: 2,
            DashAppliesShock: true
        ),
        new(
            Id: "oath_frost_finisher_seal",
            Name: "서리 종결 인장",
            Rarity: RelicRarity.Oath,
            Tags: [RelicTag.Chill, RelicTag.Shock],
            RuleSummary: "3단 콤보 막타가 냉기 2스택을 부여해 과부하 시너지를 연다. 시너지 피해 ×1.25.",
            TradeoffSummary: "기본 공격 속도가 8% 느려진다.",
            SynergyPowerMult: 1.25,
            AttackSpeedBonus: -0.08,
            ChillOnComboFinisher: true
        ),
        new(
            Id: "resonant_glass_vow",
            Name: "유리 검사의 맹세",
            Rarity: RelicRarity.Ancient,
            Tags: [RelicTag.GlassCannon, RelicTag.Mark],
            RuleSummary: "모든 최종 피해가 ×1.55 증폭되고 치명타 피해가 +45% 증가한다.",
            TradeoffSummary: "최대 체력이 40% 감소하고 받는 피해가 25% 증가한다.",
            MultiplicativeDamage: 1.55,
            MaxHpMultiplier: 0.60,
            DefensePenaltyPercent: 0.25,
            CritDamageBonus: 0.45
        ),
        new(
            Id: "resonant_berserker_heart",
            Name: "폭주하는 공명심",
            Rarity: RelicRarity.Resonant,
            Tags: [RelicTag.Berserker, RelicTag.Bleed],
            RuleSummary: "스킬 피해 +40%, 최종 피해 ×1.25, 공격 속도 +15%로 몰아친다.",
            TradeoffSummary: "최대 체력이 20% 감소한다.",
            AdditiveSkillBonus: 0.40,
            MultiplicativeDamage: 1.25,
            MaxHpMultiplier: 0.80,
            AttackSpeedBonus: 0.15
        ),
        new(
            Id: "resonant_chain_capacitor",
            Name: "연쇄 뇌관 축전기",
            Rarity: RelicRarity.Resonant,
            Tags: [RelicTag.Shock, RelicTag.Mark],
            RuleSummary: "연쇄 뇌관·과부하 대상이 +3 늘어나고 시너지 피해 ×1.40.",
            TradeoffSummary: "받는 피해가 18% 증가한다.",
            SynergyPowerMult: 1.40,
            DefensePenaltyPercent: 0.18,
            ExtraChainTargets: 3
        ),
        new(
            Id: "resonant_executioner_brand",
            Name: "처형자의 별빛 낙인",
            Rarity: RelicRarity.Resonant,
            Tags: [RelicTag.Mark, RelicTag.GlassCannon],
            RuleSummary: "치명타 피해가 +60% 뛰고 낙인 기반 최종 피해가 ×1.30 증폭된다.",
            TradeoffSummary: "최대 체력이 22% 감소한다.",
            MarkedMultiplier: 1.30,
            MaxHpMultiplier: 0.78,
            CritDamageBonus: 0.60
        ),
        new(
            Id: "ancient_nameless_resonance",
            Name: "무명의 고대검 공명핵",
            Rarity: RelicRarity.Ancient,
            Tags: [RelicTag.Berserker, RelicTag.Mark, RelicTag.Bleed],
            RuleSummary: "시너지 폭발 피해 ×1.45, 최종 피해 ×1.35로 모든 검술 연계를 극대화한다.",
            TradeoffSummary: "최대 체력이 30% 감소하고 받는 피해가 20% 증가한다.",
            MultiplicativeDamage: 1.35,
            SynergyPowerMult: 1.45,
            MaxHpMultiplier: 0.70,
            DefensePenaltyPercent: 0.20
        ),
        new(
            Id: "resonant_mirror_step",
            Name: "거울 발걸음의 서약",
            Rarity: RelicRarity.Resonant,
            Tags: [RelicTag.Dodge, RelicTag.GlassCannon],
            RuleSummary: "저스트 회피 판정 +80ms, 성공 시 보호막을 얻고 2.4초간 반격 피해 ×1.35.",
            TradeoffSummary: "최대 체력이 25% 감소한다.",
            DodgeCounterMultiplier: 1.35,
            MaxHpMultiplier: 0.75,
            ExtraPerfectDodgeWindowMs: 80,
            PerfectDodgeGrantsShield: true
        ),
        new(
            Id: "ancient_storm_overload_prism",
            Name: "폭풍 과부하 프리즘",
            Rarity: RelicRarity.Ancient,
            Tags: [RelicTag.Chill, RelicTag.Shock, RelicTag.Berserker],
            RuleSummary: "콤보 막타 냉기 + 대시 감전을 동시에 열고 시너지 폭발 ×1.50.",
            TradeoffSummary: "최대 체력이 28% 감소한다.",
            SynergyPowerMult: 1.50,
            MaxHpMultiplier: 0.72,
            ExtraChainTargets: 1,
            DashAppliesShock: true,
            ChillOnComboFinisher: true
        ),
        new(
            Id: "resonant_frostblood_prism",
            Name: "서리피 프리즘",
            Rarity: RelicRarity.Resonant,
            Tags: [RelicTag.Chill, RelicTag.Bleed],
            RuleSummary: "콤보 피니셔가 냉기를 부여하고, 기폭 후에도 출혈 1스택을 유지해 빙결 파쇄를 연쇄 발동한다.",
            TradeoffSummary: "최대 체력 -15%",
            SynergyPowerMult: 1.25,
            MaxHpMultiplier: 0.85,
            PreserveOneBleedOnDetonate: true,
            ChillOnComboFinisher: true
        ),
        new(
            Id: "ancient_twin_oath_blade",
            Name: "쌍격의 맹세 검",
            Rarity: RelicRarity.Ancient,
            Tags: [RelicTag.GlassCannon, RelicTag.Berserker],
            RuleSummary: "일격이 묵직하게 증폭(×1.55)되며 시너지 연쇄 대상이 +2 늘어난다.",
            TradeoffSummary: "공격 속도 -18%, 피격 피해 +12%",
            MultiplicativeDamage: 1.55,
            SynergyPowerMult: 1.35,
            DefensePenaltyPercent: 0.12,
            AttackSpeedBonus: -0.18,
            ExtraChainTargets: 2
        ),
        new(
            Id: "ancient_trinity_catalyst",
            Name: "삼원 공명 촉매",
            Rarity: RelicRarity.Ancient,
            Tags: [RelicTag.Bleed, RelicTag.Shock, RelicTag.Mark],
            RuleSummary: "기본 콤보 출혈·대시 감전·피니셔 냉기를 동시 개방해 [서약 초신성] 3원 폭발을 유도한다.",
            TradeoffSummary: "최대 체력 -25%, 피격 피해 +15%",
            MultiplicativeDamage: 1.25,
            SynergyPowerMult: 1.40,
            MaxHpMultiplier: 0.75,
            DefensePenaltyPercent: 0.15,
            ExtraChainTargets: 1,
            BasicComboAppliesBleed: true,
            DashAppliesShock: true,
            ChillOnComboFinisher: true
        ),
    ];

    public static RelicDefinition? FindById(string id) =>
        All.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// 장착 유물 목록에서 곱연산 시너지와 트레이드오프를 합산·계산한다.
    /// 동일 시너지 태그가 2개 이상 모이면 세트당 ×1.20 기하급수 시너지 보너스가 추가된다.
    /// </summary>
    public static RelicBuildProfile BuildProfile(IEnumerable<RelicDefinition> equipped)
    {
        var list = equipped.DistinctBy(r => r.Id).ToList();
        var tagCounts = new Dictionary<RelicTag, int>();

        double addSkill = 0.0;
        double multDamage = 1.0;
        double synPower = 1.0;
        double hpMult = 1.0;
        double dmgTakenPenalty = 0.0;
        double critDmgBonus = 0.0;
        double atkSpeedBonus = 0.0;
        int extraDodge = 0;
        int extraChains = 0;
        bool preserveBleed = false;
        bool comboBleed = false;
        bool dashShock = false;
        bool dodgeShield = false;
        bool chillFinisher = false;

        foreach (var relic in list)
        {
            addSkill += relic.AdditiveSkillBonus;
            multDamage *= relic.MultiplicativeDamage;
            synPower *= relic.SynergyPowerMult;
            hpMult *= relic.MaxHpMultiplier;
            dmgTakenPenalty += relic.DefensePenaltyPercent;
            critDmgBonus += relic.CritDamageBonus;
            atkSpeedBonus += relic.AttackSpeedBonus;
            extraDodge += relic.ExtraPerfectDodgeWindowMs;
            extraChains += relic.ExtraChainTargets;
            preserveBleed |= relic.PreserveOneBleedOnDetonate;
            comboBleed |= relic.BasicComboAppliesBleed;
            dashShock |= relic.DashAppliesShock;
            dodgeShield |= relic.PerfectDodgeGrantsShield;
            chillFinisher |= relic.ChillOnComboFinisher;

            foreach (var tag in relic.Tags)
            {
                tagCounts.TryGetValue(tag, out int c);
                tagCounts[tag] = c + 1;
            }
        }

        // Balatro식 태그 공명 곱연산: 같은 태그 2개 이상이면 초과분마다 ×1.20 증폭
        var notes = new List<string>();
        foreach (var (tag, count) in tagCounts.OrderByDescending(kv => kv.Value))
        {
            if (count < 2) continue;
            double tagBonus = Math.Pow(1.20, count - 1);
            multDamage *= tagBonus;
            synPower *= 1.0 + (0.15 * (count - 1));
            notes.Add($"{TagDisplayName(tag)} 공명 ({count}) → ×{tagBonus:0.00}");
        }

        return new RelicBuildProfile(
            Equipped: list,
            AdditiveSkillBonus: DamageModel.Clean(addSkill),
            MultiplicativeDamage: Math.Min(DamageModel.MaxRelicMultiplicative, DamageModel.Clean(multDamage)),
            SynergyPowerMultiplier: Math.Min(8.0, DamageModel.Clean(synPower)),
            MaxHpMultiplier: Math.Max(0.25, DamageModel.Clean(hpMult)),
            IncomingDamageTakenMultiplier: DamageModel.Clean(1.0 + Math.Max(0.0, dmgTakenPenalty)),
            CritDamageBonus: DamageModel.Clean(critDmgBonus),
            AttackSpeedBonus: Math.Clamp(DamageModel.Clean(atkSpeedBonus), -0.25, 1.0),
            ExtraPerfectDodgeWindowMs: extraDodge,
            ExtraChainTargets: extraChains,
            PreserveOneBleedOnDetonate: preserveBleed,
            BasicComboAppliesBleed: comboBleed,
            DashAppliesShock: dashShock,
            PerfectDodgeGrantsShield: dodgeShield,
            ChillOnComboFinisher: chillFinisher,
            TagCounts: tagCounts,
            ActiveSynergyNotes: notes,
            MarkedMultiplier: list.Aggregate(1.0, (m, r) => m * r.MarkedMultiplier),
            DodgeCounterMultiplier: list.Aggregate(1.0, (m, r) => m * r.DodgeCounterMultiplier)
        );
    }

    public static string TagDisplayName(RelicTag tag) => tag switch
    {
        RelicTag.Bleed => "출혈",
        RelicTag.Mark => "낙인",
        RelicTag.Shock => "감전",
        RelicTag.Chill => "냉기",
        RelicTag.Dodge => "저스트 회피",
        RelicTag.Berserker => "공명 폭주",
        RelicTag.GlassCannon => "유리 대포",
        _ => tag.ToString(),
    };
}
