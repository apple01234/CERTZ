namespace Sertz.Core.Narrative;

/// <summary>
/// Phase 0 감사 보고서 4절 A항:
/// 제3자 IP 명칭 및 실존인물 추정 명칭이 리메이크 코드·대사·유물·세이브에
/// 단 한 글자도 혼입되지 않도록 자동 감사한다.
/// </summary>
public static class NameAudit
{
    public static readonly IReadOnlyList<string> ForbiddenThirdPartyIpNames =
    [
        "종려",
        "카즈하",
        "이나즈마",
        "세르니움",
        "무릉도장",
        "사부사부판다",
        "호영",
        "태을선인",
        "엔젤릭영프",
    ];

    public static readonly IReadOnlyList<string> ForbiddenRealPersonNames =
    [
        "영준프린세스",
        "영준",
        "윤지",
        "유진",
        "준석",
        "이현",
        "정현",
    ];

    public static readonly IReadOnlyList<string> ForbiddenMonetizationChoreTerms =
    [
        "스타포스",
        "잠재능력 큐브",
        "보상형 광고",
        "가챠",
        "자동사냥",
        "일일숙제",
        "출석체크",
    ];

    public static IReadOnlyList<string> FindForbiddenMatches(IEnumerable<string> texts)
    {
        var allForbidden = ForbiddenThirdPartyIpNames
            .Concat(ForbiddenRealPersonNames)
            .ToArray();

        var hits = new List<string>();
        foreach (var text in texts)
        {
            if (string.IsNullOrEmpty(text)) continue;
            foreach (var term in allForbidden)
            {
                if (text.Contains(term, StringComparison.Ordinal))
                {
                    hits.Add(term);
                }
            }
        }

        return hits.Distinct(StringComparer.Ordinal).ToList();
    }
}
