namespace Sertz.Core.Combat;

/// <summary>
/// 7종 상태이상 정의 및 불변 스택/만료 처리.
/// statusEffects.ts 계약을 C#으로 1:1 이식한다:
/// - 받는 피해 배수 상한 1.6
/// - 표식 치명타 확률 가산 상한 0.25
/// - 쇠약 공격력 배수 하한 0.6
/// - 입력 리스트를 변형하지 않는 순수 연산
/// </summary>
public enum StatusKey
{
    Slow,
    Stun,
    Bleed, // 기존 dot(출혈)의 명시적 도메인 명칭
    Chill,
    Shock,
    Mark,
    Weaken,
}

public sealed record StatusDefinition(
    StatusKey Key,
    string Name,
    string Description,
    string ColorHex,
    int MaxStacks,
    int MinDurationMs,
    int MaxDurationMs,
    int Weight,
    double PrimaryPerStack,
    double ReceivedDamagePerStack
);

public readonly record struct ActiveStatus(
    StatusKey Key,
    int Stacks,
    int RemainingMs
);

public static class StatusEffects
{
    public const double MaxReceivedMultiplier = 1.6;
    public const double MaxCritBonus = 0.25;
    public const double MinAttackMultiplier = 0.6;

    public static readonly IReadOnlyDictionary<StatusKey, StatusDefinition> Definitions =
        new Dictionary<StatusKey, StatusDefinition>
        {
            [StatusKey.Slow] = new(StatusKey.Slow, "둔화", "이동 속도 감소", "#7fb3d5", 3, 1500, 3500, 22, 0.12, 0.0),
            [StatusKey.Stun] = new(StatusKey.Stun, "경직", "행동 불가", "#f5d76e", 1, 300, 900, 6, 1.0, 0.0),
            [StatusKey.Bleed] = new(StatusKey.Bleed, "출혈", "초당 지속 피해", "#e05252", 5, 3000, 6000, 20, 0.08, 0.0),
            [StatusKey.Chill] = new(StatusKey.Chill, "냉기", "이동 속도 감소 + 받는 피해 증가", "#5bc8ff", 3, 2000, 4000, 16, 0.06, 0.06),
            [StatusKey.Shock] = new(StatusKey.Shock, "감전", "받는 피해 증가 + 짧은 경직", "#c084fc", 2, 1200, 2400, 14, 0.10, 0.10),
            [StatusKey.Mark] = new(StatusKey.Mark, "낙인", "받는 치명타 확률 증가 + 기폭 매개", "#ff9f1c", 4, 4000, 8000, 12, 0.06, 0.05),
            [StatusKey.Weaken] = new(StatusKey.Weaken, "쇠약", "공격력 감소", "#9aa5b1", 4, 2500, 5000, 10, 0.10, 0.0),
        };

    public static IReadOnlyDictionary<StatusKey, int> Aggregate(IEnumerable<ActiveStatus>? statuses)
    {
        var merged = new Dictionary<StatusKey, int>();
        if (statuses is null) return merged;

        foreach (var status in statuses)
        {
            if (!Definitions.TryGetValue(status.Key, out var def)) continue;
            if (status.Stacks <= 0 || status.RemainingMs <= 0) continue;
            merged.TryGetValue(status.Key, out int current);
            merged[status.Key] = Math.Min(def.MaxStacks, current + status.Stacks);
        }

        return merged;
    }

    public static double StackEffect(StatusKey key, int stacks)
    {
        if (!Definitions.TryGetValue(key, out var def)) return 0.0;
        int clamped = Math.Clamp(stacks, 0, def.MaxStacks);
        return DamageModel.Clean(def.PrimaryPerStack * clamped);
    }

    public static double ReceivedDamageMultiplier(IEnumerable<ActiveStatus>? statuses)
    {
        double add = 0.0;
        foreach (var (key, stacks) in Aggregate(statuses))
        {
            double per = Definitions[key].ReceivedDamagePerStack;
            if (per > 0.0) add += per * stacks;
        }

        return Math.Min(MaxReceivedMultiplier, DamageModel.Clean(1.0 + Math.Max(0.0, add)));
    }

    public static double CritChanceBonus(IEnumerable<ActiveStatus>? statuses)
    {
        var agg = Aggregate(statuses);
        int markStacks = agg.GetValueOrDefault(StatusKey.Mark, 0);
        return Math.Min(MaxCritBonus, DamageModel.Clean(Definitions[StatusKey.Mark].PrimaryPerStack * markStacks));
    }

    public static double AttackMultiplierFromStatuses(IEnumerable<ActiveStatus>? statuses)
    {
        var agg = Aggregate(statuses);
        int weakenStacks = agg.GetValueOrDefault(StatusKey.Weaken, 0);
        return Math.Max(MinAttackMultiplier, DamageModel.Clean(1.0 - Definitions[StatusKey.Weaken].PrimaryPerStack * weakenStacks));
    }

    public static double MoveSpeedMultiplier(IEnumerable<ActiveStatus>? statuses)
    {
        var agg = Aggregate(statuses);
        if (agg.GetValueOrDefault(StatusKey.Stun, 0) > 0) return 0.0;

        double slowPenalty = agg.GetValueOrDefault(StatusKey.Slow, 0) * Definitions[StatusKey.Slow].PrimaryPerStack;
        double chillPenalty = agg.GetValueOrDefault(StatusKey.Chill, 0) * 0.08;
        return Math.Max(0.35, DamageModel.Clean(1.0 - slowPenalty - chillPenalty));
    }

    public static int BleedDamagePerSecond(IEnumerable<ActiveStatus>? statuses, double attackerAtk)
    {
        var agg = Aggregate(statuses);
        int bleedStacks = agg.GetValueOrDefault(StatusKey.Bleed, 0);
        if (bleedStacks <= 0 || attackerAtk <= 0) return 0;
        double raw = attackerAtk * StackEffect(StatusKey.Bleed, bleedStacks);
        return Math.Max(1, (int)Math.Round(raw, MidpointRounding.AwayFromZero));
    }

    public static IReadOnlyList<ActiveStatus> ApplyStatus(
        IReadOnlyList<ActiveStatus> current,
        StatusKey key,
        int stacks = 1,
        int? durationMs = null)
    {
        if (!Definitions.TryGetValue(key, out var def))
        {
            return current.ToArray();
        }

        int add = Math.Max(1, stacks);
        int dur = Math.Max(1, durationMs ?? def.MaxDurationMs);
        var result = new List<ActiveStatus>(current.Count + 1);
        bool merged = false;

        foreach (var item in current)
        {
            if (item.Key != key)
            {
                if (item.Stacks > 0 && item.RemainingMs > 0) result.Add(item);
                continue;
            }

            if (merged) continue;
            merged = true;
            int nextStacks = Math.Min(def.MaxStacks, Math.Max(0, item.Stacks) + add);
            int nextDur = Math.Max(item.RemainingMs, dur);
            result.Add(new ActiveStatus(key, nextStacks, nextDur));
        }

        if (!merged)
        {
            result.Add(new ActiveStatus(key, Math.Min(def.MaxStacks, add), dur));
        }

        return result;
    }

    public static IReadOnlyList<ActiveStatus> RemoveStatuses(
        IReadOnlyList<ActiveStatus> current,
        params StatusKey[] keysToRemove)
    {
        var removeSet = keysToRemove.ToHashSet();
        var result = new List<ActiveStatus>(current.Count);
        foreach (var item in current)
        {
            if (!removeSet.Contains(item.Key))
            {
                result.Add(item);
            }
        }
        return result;
    }

    public static IReadOnlyList<ActiveStatus> TickStatuses(IReadOnlyList<ActiveStatus> current, int deltaMs)
    {
        if (current.Count == 0 || deltaMs <= 0) return current;

        var result = new List<ActiveStatus>(current.Count);
        foreach (var item in current)
        {
            int nextRemaining = item.RemainingMs - deltaMs;
            if (nextRemaining > 0 && item.Stacks > 0)
            {
                result.Add(item with { RemainingMs = nextRemaining });
            }
        }
        return result;
    }
}
