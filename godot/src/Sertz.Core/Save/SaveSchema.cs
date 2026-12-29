using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sertz.Core.Combat;
using Sertz.Core.Progression;

namespace Sertz.Core.Save;

/// <summary>
/// SERTZ 리메이크 경량 세이브 스키마 (user://sertz_save.json).
/// - SchemaVersion 버전 관리 및 SHA-256 무결성 검증 지원.
/// - 자동사냥·일일숙제·가챠·광고·유료재화·스타포스 레거시 필드를 전면 배제한다.
/// - 기존 웹 세이브(config.ts) JSON에서 안전한 핵심 진행 정보만 마이그레이션한다.
/// </summary>
public sealed record SertzSavePayload
{
    public int SchemaVersion { get; init; } = SertzSaveStore.CurrentSchemaVersion;
    public string PlayerName { get; init; } = Narrative.CanonLore.ProtagonistName;
    public string CurrentChapterId { get; init; } = "edeliona_vertical_slice";
    public string CurrentStageId { get; init; } = World.StoryProgressionEngine.LilacStartId;
    public string ClassKey { get; init; } = "warrior";
    public int Level { get; init; } = 1;
    public long Exp { get; init; }
    public int Gold { get; init; } = 120;
    public int HpPotions { get; init; } = 3;
    public int MpPotions { get; init; } = 3;
    public string EquippedWeaponKey { get; init; } = "";
    public string EquippedArmorKey { get; init; } = "";
    public string EquippedAccessoryKey { get; init; } = "";
    public List<string> OwnedEquipmentKeys { get; init; } = [];
    public List<string> VisitedStages { get; init; } =
    [
        World.StoryProgressionEngine.StartVillageId,
        World.StoryProgressionEngine.LilacStartId,
    ];
    public List<string> CompletedQuestKeys { get; init; } = [];
    public List<string> SeenCutscenes { get; init; } = [];
    public List<string> DefeatedBossKeys { get; init; } = [];
    public bool YoungPrincessCleared { get; init; }
    public bool PrologueCompleted { get; init; }
    public int RunsCompleted { get; init; }
    public int BestWaveReached { get; init; }
    public bool BossDioDefeated { get; init; }
    public List<string> UnlockedRelicIds { get; init; } = [];
    public Dictionary<string, string> StoryChoices { get; init; } = new();
    public double ScreenShakeScale { get; init; } = 1.0;
    public double FlashIntensityScale { get; init; } = 1.0;
    public bool HitstopEnabled { get; init; } = true;
    public bool Muted { get; init; }
    public DateTimeOffset SavedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    // Omit absent extensions so pre-v5.5 payloads still produce the original checksum.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ChallengeProgress? Challenges { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? EquippedRelicIds { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, int>? QuestProgress { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JournalProgress? Journal { get; init; }
    // Training may be the first thing played on a device. Keep old campaign JSON unchanged.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TrainingOnly { get; init; }

    [JsonIgnore]
    public bool IsTrainingRecord => TrainingOnly || (CurrentChapterId == "edeliona_vertical_slice"
        && BestWaveReached > 0 && Challenges is null && !PrologueCompleted
        && CurrentStageId == World.StoryProgressionEngine.LilacStartId && Level == 1 && StoryChoices.Count == 0);
}

public sealed record SertzSaveEnvelope(
    int SchemaVersion,
    string ChecksumSha256,
    SertzSavePayload Payload
);

public readonly record struct SaveLoadResult(
    bool Succeeded,
    SertzSavePayload? Payload,
    string? ErrorReason,
    bool WasMigratedFromLegacy,
    bool NewerVersion = false
);

public static class SertzSaveStore
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string ComputePayloadChecksum(SertzSavePayload payload)
    {
        string canonical = JsonSerializer.Serialize(payload, JsonOptions);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string SerializeWithIntegrity(SertzSavePayload payload)
    {
        var normalized = Normalize(payload);
        string checksum = ComputePayloadChecksum(normalized);
        var envelope = new SertzSaveEnvelope(CurrentSchemaVersion, checksum, normalized);
        return JsonSerializer.Serialize(envelope, JsonOptions);
    }

    public static SaveLoadResult DeserializeAndVerify(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new SaveLoadResult(false, null, "빈 세이브 데이터", false);
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new SaveLoadResult(false, null, "세이브 본문은 JSON 객체여야 합니다.", false);

            // 새 리메이크 엔벨로프 형식 검사
            if (root.TryGetProperty("schemaVersion", out var version)
                && version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var schema)
                && schema > CurrentSchemaVersion)
            {
                return new SaveLoadResult(false, null, $"지원하지 않는 상위 세이브 버전({schema})입니다.", false, NewerVersion: true);
            }

            if (root.TryGetProperty("checksumSha256", out _) || root.TryGetProperty("payload", out _))
            {
                var envelope = JsonSerializer.Deserialize<SertzSaveEnvelope>(json, JsonOptions);
                if (envelope?.Payload is null)
                {
                    return new SaveLoadResult(false, null, "세이브 본문이 비어 있습니다.", false);
                }

                if (envelope.Payload.SchemaVersion > CurrentSchemaVersion)
                {
                    return new SaveLoadResult(false, null, "더 최신 버전의 세이브 본문입니다.", false, NewerVersion: true);
                }

                string expected = ComputePayloadChecksum(envelope.Payload);
                if (!string.Equals(expected, envelope.ChecksumSha256, StringComparison.OrdinalIgnoreCase))
                {
                    return new SaveLoadResult(false, null, "세이브 무결성 검증(SHA-256)에 실패했습니다.", false);
                }

                return new SaveLoadResult(true, Normalize(envelope.Payload), null, false);
            }

            // 기존 웹 세이브(config.ts SaveData) 호환 마이그레이션
            if (root.TryGetProperty("stage", out _) || root.TryGetProperty("lv", out _))
            {
                return ImportFromLegacyWebSave(root);
            }

            return new SaveLoadResult(false, null, "알 수 없는 세이브 형식입니다.", false);
        }
        catch (JsonException ex)
        {
            return new SaveLoadResult(false, null, $"JSON 파싱 오류: {ex.Message}", false);
        }
    }

    public static SaveLoadResult ImportFromLegacyWebSave(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || root.TryGetProperty("stage", out var location) && location.ValueKind != JsonValueKind.String
            || root.TryGetProperty("lv", out var level) && (level.ValueKind != JsonValueKind.Number || !level.TryGetInt32(out _))
            || root.TryGetProperty("gold", out var money) && (money.ValueKind != JsonValueKind.Number || !money.TryGetInt32(out _))
            || root.TryGetProperty("exp", out var xp) && (xp.ValueKind != JsonValueKind.Number || !xp.TryGetInt64(out _)))
            return new SaveLoadResult(false, null, "이전 저장 데이터 형식 오류", false);

        bool cleared = root.TryGetProperty("cleared", out var c) && c.ValueKind == JsonValueKind.True;
        bool youngPrincessCleared = root.TryGetProperty("youngPrincessCleared", out var yp) && yp.ValueKind == JsonValueKind.True;
        int lv = root.TryGetProperty("lv", out var lvEl) && lvEl.TryGetInt32(out int parsedLv) ? Math.Clamp(parsedLv, 1, 220) : 1;
        long exp = root.TryGetProperty("exp", out var expEl) && expEl.TryGetInt64(out long parsedExp) ? Math.Max(0L, parsedExp) : 0L;
        int gold = root.TryGetProperty("gold", out var gEl) && gEl.TryGetInt32(out int parsedGold) ? Math.Max(0, parsedGold) : 120;
        string cls = root.TryGetProperty("cls", out var clsEl) && clsEl.ValueKind == JsonValueKind.String
            ? (clsEl.GetString() ?? "warrior")
            : "warrior";
        string stage = root.TryGetProperty("stage", out var stEl) && stEl.ValueKind == JsonValueKind.String
            ? (stEl.GetString() ?? World.StoryProgressionEngine.LilacStartId)
            : World.StoryProgressionEngine.LilacStartId;

        // 레거시/존재하지 않는 위치는 안전한 시작 거점 또는 라일락 1-1로 대체(SYSTEMS.md 준수)
        if (!stage.StartsWith("lilacworld", StringComparison.Ordinal)
            && !stage.StartsWith("dlc", StringComparison.Ordinal)
            && !stage.StartsWith("snorika", StringComparison.Ordinal)
            && stage != World.StoryProgressionEngine.StartVillageId)
        {
            stage = World.StoryProgressionEngine.StartVillageId;
        }

        var choices = new Dictionary<string, string>();
        if (root.TryGetProperty("storyChoices", out var sc) && sc.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in sc.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    choices[prop.Name] = prop.Value.GetString() ?? "";
                }
            }
        }

        var visited = new List<string>
        {
            World.StoryProgressionEngine.StartVillageId,
            World.StoryProgressionEngine.LilacStartId,
            stage,
        };
        if (root.TryGetProperty("visitedStages", out var vs) && vs.ValueKind == JsonValueKind.Array)
        {
            foreach (var el in vs.EnumerateArray())
            {
                if (el.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(el.GetString()))
                {
                    visited.Add(el.GetString()!);
                }
            }
        }

        // 자동사냥, 가챠, 광고, 스타포스, 일일숙제 등 레거시 필드는 의도적으로 폐기한다.
        var migrated = new SertzSavePayload
        {
            SchemaVersion = CurrentSchemaVersion,
            PlayerName = Narrative.CanonLore.ProtagonistName,
            CurrentChapterId = "lilac_world",
            CurrentStageId = stage,
            ClassKey = cls,
            Level = lv,
            Exp = exp,
            Gold = gold,
            HpPotions = 3,
            MpPotions = 3,
            VisitedStages = visited.Distinct(StringComparer.Ordinal).ToList(),
            YoungPrincessCleared = youngPrincessCleared,
            PrologueCompleted = lv > 1 || choices.Count > 0 || stage != World.StoryProgressionEngine.LilacStartId,
            RunsCompleted = cleared ? 1 : 0,
            BestWaveReached = cleared ? 4 : 1,
            BossDioDefeated = cleared || youngPrincessCleared,
            UnlockedRelicIds = [],
            StoryChoices = choices,
            ScreenShakeScale = 1.0,
            FlashIntensityScale = 1.0,
            HitstopEnabled = true,
            Muted = false,
            SavedAtUtc = DateTimeOffset.UtcNow,
        };

        return new SaveLoadResult(true, Normalize(migrated), null, WasMigratedFromLegacy: true);
    }

    public static AccessibilityConfig ToAccessibilityConfig(SertzSavePayload payload) =>
        new(payload.ScreenShakeScale, payload.FlashIntensityScale, payload.HitstopEnabled);

    private static SertzSavePayload Normalize(SertzSavePayload payload)
    {
        string safeName = string.IsNullOrWhiteSpace(payload.PlayerName)
            ? Narrative.CanonLore.ProtagonistName
            : payload.PlayerName.Trim();
        if (safeName.Length > 12) safeName = safeName[..12];

        string safeStage = string.IsNullOrWhiteSpace(payload.CurrentStageId)
            ? World.StoryProgressionEngine.LilacStartId
            : payload.CurrentStageId;
        var visited = (payload.VisitedStages ?? [])
            .Append(World.StoryProgressionEngine.StartVillageId)
            .Append(World.StoryProgressionEngine.LilacStartId)
            .Append(safeStage)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return payload with
        {
            SchemaVersion = CurrentSchemaVersion,
            PlayerName = safeName,
            CurrentStageId = safeStage,
            ClassKey = string.IsNullOrWhiteSpace(payload.ClassKey) ? "warrior" : payload.ClassKey,
            Level = Math.Clamp(payload.Level, 1, 220),
            Exp = Math.Max(0, payload.Exp),
            Gold = Math.Max(0, payload.Gold),
            HpPotions = Math.Max(0, payload.HpPotions),
            MpPotions = Math.Max(0, payload.MpPotions),
            OwnedEquipmentKeys = (payload.OwnedEquipmentKeys ?? []).Distinct(StringComparer.Ordinal).ToList(),
            VisitedStages = visited,
            CompletedQuestKeys = (payload.CompletedQuestKeys ?? []).Distinct(StringComparer.Ordinal).ToList(),
            SeenCutscenes = (payload.SeenCutscenes ?? []).Distinct(StringComparer.Ordinal).ToList(),
            DefeatedBossKeys = (payload.DefeatedBossKeys ?? []).Distinct(StringComparer.Ordinal).ToList(),
            RunsCompleted = Math.Max(0, payload.RunsCompleted),
            BestWaveReached = Math.Max(0, payload.BestWaveReached),
            ScreenShakeScale = Math.Clamp(payload.ScreenShakeScale, 0.0, 1.0),
            FlashIntensityScale = Math.Clamp(payload.FlashIntensityScale, 0.0, 1.0),
            UnlockedRelicIds = (payload.UnlockedRelicIds ?? []).Distinct(StringComparer.Ordinal).ToList(),
            StoryChoices = payload.StoryChoices ?? new(),
        };
    }
}
