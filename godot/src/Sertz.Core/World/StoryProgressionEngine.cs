namespace Sertz.Core.World;

public sealed record WarpGroup(
    string Title,
    IReadOnlyList<StageDefinition> Stages
);

public readonly record struct PortalPreview(
    string DestinationId,
    string Label,
    bool IsLocked,
    string LockReason
);

/// <summary>
/// main 웹 게임의 storyProgression.ts · warpGroups.ts · portalPreview.ts 정본 이식.
/// - village -> lilacworld1x1 직행 (구판 9챕터 클리어 조건 없음)
/// - lilacworld15x4 완료 시 youngPrincessCleared 기록 -> dlcstargatev -> 그랜드 플레닛 개방
/// - 스노리카 외전은 전쟁 뒤(youngPrincessCleared) 개방
/// </summary>
public static class StoryProgressionEngine
{
    public const string StartVillageId = "village";
    public const string LilacStartId = "lilacworld1x1";
    public const string LilacFinalId = "lilacworld15x4";
    public const string GrandPlanetVillageId = "dlcstargatev";
    public const string FinalStageId = "dlcneocity10";
    public const string EndingMemory = "ending:neocity";
    public const string SnorikaStartId = "snorika1";

    // Only defer a complete matching exchange to an interaction that actually plays it.
    // Hunt and combat collect quests advance on a kill without opening a dialogue.
    public static bool IntroAtInteraction(StageDefinition stage) =>
        !stage.IsVillage && stage.IntroLines.Count > 0 && stage.Quests.Any(quest =>
            (quest.Type is "talk" or "reach" ||
             quest.Type == "collect" && !stage.IsBoss && stage.EnemyRoles.Count == 0) &&
            stage.IntroLines.SequenceEqual(quest.Lines));

    public static bool CanEnterStage(
        WorldCatalog catalog,
        string stageId,
        bool youngPrincessCleared,
        IReadOnlyCollection<string> visitedStages)
    {
        var stage = catalog.FindStage(stageId);
        if (stage is null) return false;

        if (stage.Id == StartVillageId || stage.Id == LilacStartId)
        {
            return true;
        }

        if (stage.Region == "grand_planet" || stage.Region == "snorika")
        {
            return youngPrincessCleared || visitedStages.Contains(stageId);
        }

        // 라일락 월드는 이전 구역 방문 또는 해당 구역 방문 기록이 있으면 진입 가능
        if (visitedStages.Contains(stageId)) return true;
        if (!string.IsNullOrEmpty(stage.Prev) && visitedStages.Contains(stage.Prev)) return true;
        return false;
    }

    public static PortalPreview GetForwardPortalPreview(
        WorldCatalog catalog,
        string currentStageId,
        bool youngPrincessCleared,
        bool currentStageCleared)
    {
        var current = catalog.FindStage(currentStageId);
        if (current is null || string.IsNullOrEmpty(current.Next))
        {
            return new PortalPreview("", "다음 구역 없음", true, "기록의 끝입니다.");
        }

        var next = catalog.FindStage(current.Next);
        if (next is null)
        {
            return new PortalPreview("", "다음 구역 없음", true, "연결된 구역이 없습니다.");
        }

        bool needsClear = !current.IsVillage && !currentStageCleared;
        if (needsClear)
        {
            return new PortalPreview(
                next.Id,
                $"→ {FormatStageBadge(next)} (구역 목표 완료 필요)",
                true,
                "현재 구역 목표를 먼저 달성하세요."
            );
        }

        if ((next.Region == "grand_planet" || next.Region == "snorika")
            && !youngPrincessCleared
            && current.Id != LilacFinalId)
        {
            return new PortalPreview(
                next.Id,
                $"→ {FormatStageBadge(next)} (라일락 15장 완료 필요)",
                true,
                "라일락 월드 15장을 마치면 스타게이트가 열립니다."
            );
        }

        return new PortalPreview(next.Id, $"→ {FormatStageBadge(next)}", false, "");
    }

    public static string FormatStageBadge(StageDefinition stage)
    {
        if (stage.IsVillage)
        {
            return stage.ChapterNumber > 0
                ? $"{stage.ChapterNumber}장 마을 · {stage.Name}"
                : $"마을 · {stage.Name}";
        }

        string prefix = stage.Region switch
        {
            "lilacworld" => $"{stage.ChapterNumber}-{stage.subIndexSafe()}",
            "snorika" => $"외전 {stage.subIndexSafe()}",
            "grand_planet" => $"{FormatGrandPlanetPrefix(stage.ChapterKey)} {stage.subIndexSafe()}",
            _ => stage.Id,
        };

        if (stage.IsBoss)
        {
            return $"{prefix} · 보스 ({stage.Name})";
        }
        return $"{prefix} · {stage.Name}";
    }

    public static string ResolveNearestVillage(WorldCatalog catalog, string stageId)
    {
        var st = catalog.FindStage(stageId);
        if (st is null) return StartVillageId;
        if (st.IsVillage) return st.Id;
        return string.IsNullOrEmpty(st.ReturnVillage) ? StartVillageId : st.ReturnVillage;
    }

    /// <summary>
    /// 방문 기록을 기준으로 실제 존재하는 구역을 묶는 지역 이동 부적 목록(warpGroups.ts 이식).
    /// 각 장의 마을은 해당 그룹 맨 앞에 배치한다.
    /// </summary>
    public static IReadOnlyList<WarpGroup> BuildWarpGroups(
        WorldCatalog catalog,
        IReadOnlyCollection<string> visitedStages,
        bool youngPrincessCleared)
    {
        var visited = new HashSet<string>(visitedStages, StringComparer.Ordinal)
        {
            StartVillageId,
            LilacStartId,
        };
        if (youngPrincessCleared)
        {
            visited.Add(GrandPlanetVillageId);
            visited.Add(SnorikaStartId);
        }

        var groups = new List<WarpGroup>();

        // 1. 시작 거점
        var startVillage = catalog.FindStage(StartVillageId);
        if (startVillage is not null)
        {
            groups.Add(new WarpGroup("시작 거점", [startVillage]));
        }

        // 2. 라일락 월드 (방문한 마을 우선 + 방문 필드)
        var lilac = catalog.Document.Stages
            .Where(s => s.Region == "lilacworld" && visited.Contains(s.Id))
            .OrderByDescending(s => s.IsVillage)
            .ThenBy(s => s.ChapterNumber)
            .ThenBy(s => s.SubIndex)
            .ToList();
        if (lilac.Count > 0)
        {
            groups.Add(new WarpGroup("라일락 월드", lilac));
        }

        // 3. 그랜드 플레닛
        var grand = catalog.Document.Stages
            .Where(s => s.Region == "grand_planet" && visited.Contains(s.Id))
            .OrderByDescending(s => s.IsVillage)
            .ToList();
        if (grand.Count > 0)
        {
            groups.Add(new WarpGroup("그랜드 플레닛", grand));
        }

        // 4. 스노리카 외전
        var snorika = catalog.Document.Stages
            .Where(s => s.Region == "snorika" && visited.Contains(s.Id))
            .OrderBy(s => s.SubIndex)
            .ToList();
        if (snorika.Count > 0)
        {
            groups.Add(new WarpGroup("스노리카 외전", snorika));
        }

        return groups;
    }

    private static int subIndexSafe(this StageDefinition s) => Math.Max(1, s.SubIndex);

    private static string FormatGrandPlanetPrefix(string chapterKey) => chapterKey switch
    {
        "dlcstargate" => "스타게이트",
        "dlcprisma" => "프리즈마",
        "dlcreverse" => "리버스 사이버",
        "dlcneocity" => "네오시티",
        _ => chapterKey,
    };
}
