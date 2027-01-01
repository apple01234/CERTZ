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

public enum SkillAim { Around, Single, Pierce, Burst }

public sealed record HaruSkillSpec(
    HaruSkillId Id,
    string Name,
    string Label,
    string RoleTag,
    double BaseMultiplier,
    double SwordAuraCost,
    double SwordAuraGain,
    double ResonanceGain,
    int CooldownMs,
    StatusKey? InflictedStatus,
    int InflictedStacks,
    bool ForcesSynergyDetonation,
    bool GuaranteedCritOnMarkedOrBleeding,
    float Reach = 145,
    SkillAim Aim = SkillAim.Around,
    float Step = 0
)
{
    public const float BurstRadius = 96;
}

public sealed record SkillCastOutcome(
    bool Succeeded,
    string? FailureReason,
    HaruSkillSpec Spec,
    DamageResult? Damage,
    SynergyTriggerResult? Synergy,
    IReadOnlyList<ActiveStatus> UpdatedTargetStatuses
);

public readonly record struct SkillTarget(
    IReadOnlyList<ActiveStatus> Statuses,
    DefenderStats Defense,
    bool CounterWindow = false,
    double CritRoll = 0.5,
    double DamageMultiplier = 1.0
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
                HaruSkillId.CrimsonSlash, "열상 베기", "열상", "출혈 +2",
                BaseMultiplier: 1.25, SwordAuraCost: 0, SwordAuraGain: 18, ResonanceGain: 10,
                CooldownMs: 2200, InflictedStatus: StatusKey.Bleed, InflictedStacks: 2,
                ForcesSynergyDetonation: false, GuaranteedCritOnMarkedOrBleeding: false
            ),
            [HaruSkillId.StarlightBrand] = new(
                HaruSkillId.StarlightBrand, "별빛 낙인", "낙인", "출혈 연계",
                BaseMultiplier: 1.35, SwordAuraCost: 15, SwordAuraGain: 0, ResonanceGain: 16,
                CooldownMs: 3200, InflictedStatus: StatusKey.Mark, InflictedStacks: 2,
                ForcesSynergyDetonation: false, GuaranteedCritOnMarkedOrBleeding: false
            ),
            [HaruSkillId.ResonanceDetonate] = new(
                HaruSkillId.ResonanceDetonate, "공명 기폭", "기폭", "반격 연계",
                BaseMultiplier: 1.60, SwordAuraCost: 25, SwordAuraGain: 0, ResonanceGain: 12,
                CooldownMs: 4500, InflictedStatus: StatusKey.Shock, InflictedStacks: 1,
                ForcesSynergyDetonation: true, GuaranteedCritOnMarkedOrBleeding: false
            ),
            [HaruSkillId.Issen] = new(
                HaruSkillId.Issen, "일섬", "일섬", "출혈·낙인",
                BaseMultiplier: 2.65, SwordAuraCost: 40, SwordAuraGain: 0, ResonanceGain: 0,
                CooldownMs: 7000, InflictedStatus: StatusKey.Bleed, InflictedStacks: 1,
                ForcesSynergyDetonation: true, GuaranteedCritOnMarkedOrBleeding: true, Reach: 220, Step: 120
            ),
        };

    public FamilyStyle Style { get; set; } = FamilyStyle.For("warrior");
    public string? LinkNotice { get; private set; }

    public void RewardDodge(PerfectDodgeResult dodge, bool hasSword)
    {
        if (!dodge.Triggered) return;
        AddResources(dodge.SwordAuraGain + (hasSword ? 15 : 0), dodge.ResonanceGain);
        if (hasSword) _cooldowns[HaruSkillId.Issen] = 0;
    }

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

        foreach (var id in Skills.Keys)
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
        if (IsBerserkerActive || Resonance < MaxResonance) return false;
        Resonance = 0.0;
        JobTier = HaruJobTier.Berserker;
        BerserkerRemainingMs = BerserkerDurationMs;
        SwordAura = Math.Min(MaxSwordAura, SwordAura + 35.0);
        return true;
    }

    public int AuraCost(HaruSkillId id) =>
        (int)Math.Floor(Style.Skill(id).SwordAuraCost * (IsBerserkerActive ? 0.75 : 1));

    public SkillCastOutcome TryCastSkill(
        HaruSkillId id, double attackerAtk, double baseCritChance, double critDamageMult,
        IReadOnlyList<ActiveStatus> targetStatuses, in DefenderStats defender,
        double relicAdditiveBonus = 0.0, double relicMultiplicativeBonus = 1.0,
        double synergyPowerMultiplier = 1.0, bool preserveOneBleed = false,
        int extraChainTargets = 0, bool isCounterWindow = false, double critRoll01 = 0.5) =>
        TryCastGroup(id, attackerAtk, baseCritChance, critDamageMult,
            [new(targetStatuses, defender, isCounterWindow, critRoll01, relicMultiplicativeBonus)],
            relicAdditiveBonus, synergyPowerMultiplier, preserveOneBleed, extraChainTargets)[0];

    // Every target sees the same pre-cast resources. Only the largest reaction restores
    // resonance, so changing group order or adding weak summons cannot multiply the payout.
    public SkillCastOutcome[] TryCastGroup(
        HaruSkillId id, double attackerAtk, double baseCritChance, double critDamageMult,
        IReadOnlyList<SkillTarget> targets, double relicAdditiveBonus = 0,
        double synergyPowerMultiplier = 1, bool preserveOneBleed = false,
        int extraChainTargets = 0, double classSkillMultiplier = 1, double cooldownMultiplier = 1)
    {
        LinkNotice = null;
        if (targets.Count == 0) return [];
        var spec = Style.Skill(id);
        int cost = AuraCost(id);
        string? failure = _cooldowns[id] > 0 ? "재사용 대기 중" : SwordAura < cost ? "검기 부족" : null;
        if (failure != null) return [new(false, failure, spec, null, null, targets[0].Statuses)];

        _cooldowns[id] = Math.Max(1, (int)Math.Round(spec.CooldownMs * cooldownMultiplier * (IsBerserkerActive ? 0.8 : 1)));
        var hits = new SkillCastOutcome[targets.Count];
        double bestReaction = 0;
        bool brandOnBleed = false;
        int refund = 0;
        bool refreshFrost = false;
        for (int i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            var before = StatusEffects.Aggregate(target.Statuses);
            bool bleeding = before.ContainsKey(StatusKey.Bleed);
            brandOnBleed |= id == HaruSkillId.StarlightBrand && bleeding;
            bool marked = before.ContainsKey(StatusKey.Mark);
            bool ambush = Style.DashShock && id == HaruSkillId.CrimsonSlash && before.ContainsKey(StatusKey.Shock);
            if (ambush) target = target with { Statuses = StatusEffects.ApplyStatus(target.Statuses, StatusKey.Mark) };
            hits[i] = ResolveHit(spec, target, bleeding || marked,
                attackerAtk, baseCritChance, critDamageMult, relicAdditiveBonus, synergyPowerMultiplier,
                preserveOneBleed, extraChainTargets, classSkillMultiplier);
            bestReaction = Math.Max(bestReaction, hits[i].Synergy?.ResonanceGain ?? 0);
            var reaction = hits[i].Synergy?.Type;
            // A setup and its payoff must belong to the same enemy; pay only once per cast.
            refund = Math.Max(refund, (Style.Family, id) switch
            {
                ("warrior", HaruSkillId.ResonanceDetonate) when target.CounterWindow && reaction == SynergyReactionType.OathSupernova => 22,
                ("ranger", HaruSkillId.CrimsonSlash) when marked => 20,
                ("thief", HaruSkillId.CrimsonSlash) when ambush => 22,
                ("pirate", HaruSkillId.Issen) when reaction == SynergyReactionType.BloodBurst => 25,
                _ => 0
            });
            refreshFrost |= Style.FrostSlash && id == HaruSkillId.ResonanceDetonate && reaction == SynergyReactionType.Overload;
        }
        AddResources(spec.SwordAuraGain - cost, spec.ResonanceGain + bestReaction + (brandOnBleed ? 14 : 0));
        if (refreshFrost)
        {
            _cooldowns[HaruSkillId.CrimsonSlash] = 0;
            LinkNotice = "빙탄 준비";
        }
        if (refund > 0 && SwordAura < MaxSwordAura)
        {
            double before = SwordAura;
            AddResources(refund, 0);
            LinkNotice = $"검기 +{SwordAura - before:0}";
        }
        return hits;
    }

    private SkillCastOutcome ResolveHit(HaruSkillSpec spec, SkillTarget target, bool markedOrBleeding,
        double attackerAtk, double baseCritChance, double critDamageMult, double relicAdditiveBonus,
        double synergyPowerMultiplier, bool preserveOneBleed, int extraChainTargets, double classSkillMultiplier)
    {
        var id = spec.Id;
        var updatedStatuses = target.Statuses;
        if (spec.InflictedStatus is StatusKey inflicted)
        {
            int stacks = IsBerserkerActive && inflicted == StatusKey.Bleed
                ? spec.InflictedStacks + 1
                : spec.InflictedStacks;
            updatedStatuses = StatusEffects.ApplyStatus(updatedStatuses, inflicted, stacks);
        }

        if (id == HaruSkillId.CrimsonSlash && Style.FrostSlash)
            updatedStatuses = StatusEffects.ApplyStatus(updatedStatuses, StatusKey.Chill, 1);
        if (id == HaruSkillId.ResonanceDetonate && Style.Family == "pirate")
            updatedStatuses = StatusEffects.ApplyStatus(updatedStatuses, StatusKey.Weaken, 2);

        double effectiveCritChance = Math.Clamp(baseCritChance + StatusEffects.CritChanceBonus(updatedStatuses), 0.0, 1.0);
        bool isCrit = (spec.GuaranteedCritOnMarkedOrBleeding && markedOrBleeding) || target.CritRoll < effectiveCritChance;

        double statusMult = StatusEffects.ReceivedDamageMultiplier(updatedStatuses);
        var dmgInput = new DamageInput(
            AtkTotal: attackerAtk,
            SkillMultiplier: spec.BaseMultiplier,
            IsSkill: true,
            ClassSkillMultiplier: classSkillMultiplier * (IsBerserkerActive ? 1.15 : 1.0),
            IsAwakened: IsBerserkerActive,
            SkillTier: id == HaruSkillId.Issen ? 3 : 1,
            RageMultiplier: CurrentRageMultiplier,
            ResonanceBonus: (Resonance / MaxResonance) * 0.35,
            RelicAdditiveBonus: relicAdditiveBonus,
            RelicMultiplicativeBonus: target.DamageMultiplier,
            StatusReceivedMultiplier: statusMult,
            IsCritical: isCrit,
            CriticalDamageMultiplier: critDamageMult,
            IsCounterWindow: target.CounterWindow
        );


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
            }
        }

        var defender = target.Defense with
        {
            ArmorShredPercent = target.Defense.ArmorShredPercent + (synergy?.ArmorShredBonus ?? 0)
        };
        return new(true, null, spec, DamageModel.Resolve(in dmgInput, in defender), synergy, updatedStatuses);
    }
}
