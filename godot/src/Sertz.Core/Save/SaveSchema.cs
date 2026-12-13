using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sertz.Core.Combat;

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
    bool WasMigratedFromLegacy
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

            // 새 리메이크 엔벨로프 형식 검사
            if (root.TryGetProperty("checksumSha256", out _) && root.TryGetProperty("payload", out _))
            {
                var envelope = JsonSerializer.Deserialize<SertzSaveEnvelope>(json, JsonOptions);
                if (envelope?.Payload is null)
                {
                    return new SaveLoadResult(false, null, "세이브 본문이 비어 있습니다.", false);
                }

                if (envelope.SchemaVersion > CurrentSchemaVersion)
                {
                    return new SaveLoadResult(false, null, $"지원하지 않는 상위 세이브 버전({envelope.SchemaVersion})입니다.", false);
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
        bool cleared = root.TryGetProperty("cleared", out var c) && c.ValueKind == JsonValueKind.True;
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

        // 자동사냥, 가챠, 광고, 스타포스, 일일숙제 등 레거시 필드는 의도적으로 폐기한다.
        var migrated = new SertzSavePayload
        {
            SchemaVersion = CurrentSchemaVersion,
            PlayerName = Narrative.CanonLore.ProtagonistName,
            CurrentChapterId = "edeliona_vertical_slice",
            RunsCompleted = cleared ? 1 : 0,
            BestWaveReached = cleared ? 4 : 1,
            BossDioDefeated = cleared,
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

        return payload with
        {
            SchemaVersion = CurrentSchemaVersion,
            PlayerName = safeName,
            RunsCompleted = Math.Max(0, payload.RunsCompleted),
            BestWaveReached = Math.Max(0, payload.BestWaveReached),
            ScreenShakeScale = Math.Clamp(payload.ScreenShakeScale, 0.0, 1.0),
            FlashIntensityScale = Math.Clamp(payload.FlashIntensityScale, 0.0, 1.0),
            UnlockedRelicIds = payload.UnlockedRelicIds.Distinct(StringComparer.Ordinal).ToList(),
        };
    }
}
