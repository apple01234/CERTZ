using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sertz.Core.Narrative;

public sealed record PrologueLine(
    [property: JsonPropertyName("speaker")] string Speaker,
    [property: JsonPropertyName("text")] string Text
);

public sealed record PrologueChoice(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("label")] string Label
);

public sealed record PrologueStep(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("desc")] string Desc,
    [property: JsonPropertyName("stage")] string Stage,
    [property: JsonPropertyName("actions")] List<string> Actions,
    [property: JsonPropertyName("lines")] List<PrologueLine> Lines,
    [property: JsonPropertyName("choices")] List<PrologueChoice> Choices,
    [property: JsonPropertyName("prompt")] string Prompt,
    [property: JsonPropertyName("choiceKey")] string ChoiceKey,
    [property: JsonPropertyName("choiceAfter")] int ChoiceAfter,
    [property: JsonPropertyName("actor")] string? Actor = null
);

public sealed record PrologueQuestMeta(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("desc")] string Desc,
    [property: JsonPropertyName("targetLabel")] string TargetLabel,
    [property: JsonPropertyName("need")] int Need,
    [property: JsonPropertyName("reward")] int Reward,
    [property: JsonPropertyName("expReward")] int ExpReward,
    [property: JsonPropertyName("dialogue")] string Dialogue,
    [property: JsonPropertyName("lines")] List<PrologueLine> Lines
);

public sealed record PrologueStageMeta(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("next")] string Next,
    [property: JsonPropertyName("bossKey")] string BossKey,
    [property: JsonPropertyName("bossLines")] List<PrologueLine> BossLines,
    [property: JsonPropertyName("lines")] List<PrologueLine> Lines,
    [property: JsonPropertyName("quests")] List<PrologueQuestMeta> Quests
);

public sealed record PrologueFinishReward(
    [property: JsonPropertyName("gold")] int Gold,
    [property: JsonPropertyName("hpPotions")] int HpPotions,
    [property: JsonPropertyName("mpPotions")] int MpPotions,
    [property: JsonPropertyName("banner")] string Banner
);

public sealed record PrologueDocument(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("steps")] List<PrologueStep> Steps,
    [property: JsonPropertyName("finish")] PrologueFinishReward Finish,
    [property: JsonPropertyName("stages")] List<PrologueStageMeta> Stages,
    [property: JsonPropertyName("questExpMultiplier")] double QuestExpMultiplier,
    [property: JsonPropertyName("expToNext")] List<int> ExpToNext,
    [property: JsonPropertyName("defaultChoice")] string DefaultChoice
);

public static class PrologueLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static PrologueDocument LoadFromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<PrologueDocument>(json, Options)
            ?? throw new InvalidOperationException("Prologue.json 역직렬화에 실패했습니다.");
        return doc;
    }

    public static IReadOnlyList<DialogueLine> ToDialogueLines(IEnumerable<PrologueLine> lines)
    {
        return lines
            .Select(l => new DialogueLine(l.Speaker, PortraitResolver.ResolvePortraitKey(l.Speaker), l.Text))
            .ToList();
    }
}

/// <summary>
/// 정본 대화 화자 이름을 godot/assets/portraits/*.png 키로 매핑한다.
/// </summary>
public static class PortraitResolver
{
    private static readonly (string Token, string PortraitKey)[] SpeakerMappings =
    [
        ("하루", "haru"),
        ("라일락", "lilac"),
        ("디오", "dio"),
        ("레지스터", "register"),
        ("리엘", "riel"),
        ("도사", "riel"),
        ("벨리카", "vellica"),
        ("카르텔", "cartel"),
        ("아리", "ari"),
        ("루시", "lucy"),
        ("딘", "dean"),
        ("베로니카", "veronica"),
        ("해롤드", "harold"),
        ("라시온", "rasion"),
        ("페르온", "feron"),
        ("스칼렛", "scarlet"),
        ("데스크니스", "desknis"),
        ("리틀스타", "littlestar"),
        ("제이드", "jade"),
        ("파비안", "fabian"),
        ("피오나", "fiona"),
        ("기록관", "archivist"),
        ("서기관", "scribe"),
        ("항해사", "navigator"),
        ("선원", "sailor"),
        ("연합", "union_guide"),
        ("별지기", "star_keeper"),
        ("열차", "rail_guide"),
        ("조사관", "investigator"),
        ("이야기꾼", "storyteller"),
        ("뱃사공", "sky_ferryman"),
    ];

    public static string ResolvePortraitKey(string speaker)
    {
        if (string.IsNullOrWhiteSpace(speaker)) return "haru";
        foreach (var (token, key) in SpeakerMappings)
        {
            if (speaker.Contains(token, StringComparison.Ordinal))
            {
                return key;
            }
        }
        return "haru";
    }
}
