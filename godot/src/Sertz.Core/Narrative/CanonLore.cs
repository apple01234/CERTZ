namespace Sertz.Core.Narrative;

/// <summary>
/// SERTZ 정본 서사(docs/handoff/evernote-approved/1.txt–8.txt) 기반
/// Phase 2 버티컬 슬라이스 고유 명칭·대화 대본.
/// 제3자 IP·실존인물 추정 명칭을 일절 포함하지 않는다.
/// </summary>
public sealed record DialogueLine(
    string Speaker,
    string PortraitId,
    string Text
);

public static class CanonLore
{
    public const string GameTitle = "SERTZ — 무명의 고대검";
    public const string ProtagonistName = "하루";
    public const string MentorName = "라일락";
    public const string BossName = "디오";
    public const string KingdomName = "에델리오나";
    public const string ArtifactPendant = "별빛 펜던트";
    public const string ArtifactSword = "무명의 고대검";

    public static readonly IReadOnlyList<string> FiveKingdomAlliance =
    [
        "에델리오나",
        "칼리야",
        "에벤트",
        "에스테반",
        "라일락 연합",
    ];

    public static readonly IReadOnlyList<DialogueLine> OpeningCutscene =
    [
        new("라일락", "lilac", "세상에는 세 가지 사람이 있어. 누군가를 죽이는 사람, 두려움에 도망치는 사람, 그리고 그 죽음에서 누군가를 살리는 사람."),
        new("라일락", "lilac", "나는 네가 누군가를 살리는 사람이 되었으면 좋겠어. 이 별빛 펜던트를 기사단에 들어와서 돌려줘."),
        new("하루", "haru", "에델리오나 지하 감옥에서 뽑은 이 무명의 고대검이… 또다시 공명하고 있어."),
        new("디오", "dio", "고아 주제에 내 검을 훔쳐? 다크니스 크리스탈의 힘으로 사념체와 함께 모조리 짓밟아 주마!"),
    ];

    public static readonly IReadOnlyList<DialogueLine> BossIntroCutscene =
    [
        new("디오", "dio", "별빛 펜던트의 주인이 네 녀석이었군. 검을 내놓고 그날 절벽에서 끝내지 못한 일을 마무리하자."),
        new("하루", "haru", "더 이상 도망치지 않아. 라일락이 건넨 별빛 펜던트와 무명의 고대검으로 지켜 내겠어!"),
    ];

    public static readonly IReadOnlyList<DialogueLine> BossPhase2Cutscene =
    [
        new("디오", "dio", "제법이군… 그렇다면 계약으로 얻은 다크니스 크리스탈의 힘을 전부 해방해 주지!"),
        new("하루", "haru", "어둠의 전조가 빨라졌어—저스트 회피로 파고들어 공명 기폭으로 끊어 내야 해!"),
    ];

    public static readonly IReadOnlyList<DialogueLine> VictoryCutscene =
    [
        new("디오", "dio", "크윽… 겨우 고아 녀석의 검기에… 크리스탈의 힘이 밀리다니…"),
        new("하루", "haru", "누군가를 살리기 위한 검이야. 이제 에델리오나 너머 라일락 연합으로 나아가자."),
    ];

    public static IEnumerable<string> AllScriptTexts()
    {
        yield return GameTitle;
        yield return ProtagonistName;
        yield return MentorName;
        yield return BossName;
        yield return KingdomName;
        yield return ArtifactPendant;
        yield return ArtifactSword;

        foreach (var k in FiveKingdomAlliance) yield return k;
        foreach (var l in OpeningCutscene) { yield return l.Speaker; yield return l.Text; }
        foreach (var l in BossIntroCutscene) { yield return l.Speaker; yield return l.Text; }
        foreach (var l in BossPhase2Cutscene) { yield return l.Speaker; yield return l.Text; }
        foreach (var l in VictoryCutscene) { yield return l.Speaker; yield return l.Text; }
    }
}
