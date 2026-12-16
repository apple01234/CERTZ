using Godot;
using Sertz.Core.Save;

namespace Sertz.Godot.Autoload;

/// <summary>
/// user://sertz_save.json 경량 세이브 매니저 (SHA-256 무결성 검증 + 자동 백업).
/// </summary>
public partial class SaveManager : Node
{
    public const string SavePath = "user://sertz_save.json";
    public const string BackupPath = "user://sertz_save.bak.json";

    public static SaveManager? Instance { get; private set; }

    public SertzSavePayload CurrentSave { get; private set; } = new();

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _Ready()
    {
        LoadOrCreate();
    }

    public bool HasExistingSave() => global::Godot.FileAccess.FileExists(SavePath);

    public SertzSavePayload LoadOrCreate()
    {
        var primary = TryRead(SavePath);
        if (primary.Succeeded && primary.Payload is not null)
        {
            CurrentSave = primary.Payload;
            SyncAccessibility();
            return CurrentSave;
        }

        var backup = TryRead(BackupPath);
        if (backup.Succeeded && backup.Payload is not null)
        {
            CurrentSave = backup.Payload;
            Save(CurrentSave, recovering: true);
            SyncAccessibility();
            return CurrentSave;
        }

        CurrentSave = new SertzSavePayload();
        SyncAccessibility();
        return CurrentSave;
    }

    public bool Save(SertzSavePayload payload, bool recovering = false)
    {
        var updated = payload with { SavedAtUtc = DateTimeOffset.UtcNow };
        string serialized = SertzSaveStore.SerializeWithIntegrity(updated);

        if (!recovering && global::Godot.FileAccess.FileExists(SavePath))
        {
            using var prev = global::Godot.FileAccess.Open(SavePath, global::Godot.FileAccess.ModeFlags.Read);
            if (prev is not null)
            {
                using var bak = global::Godot.FileAccess.Open(BackupPath, global::Godot.FileAccess.ModeFlags.Write);
                bak?.StoreString(prev.GetAsText());
            }
        }

        using var file = global::Godot.FileAccess.Open(SavePath, global::Godot.FileAccess.ModeFlags.Write);
        if (file is null)
        {
            GD.PushError($"[SaveManager] 세이브 파일 쓰기 실패: {SavePath}");
            return false;
        }

        file.StoreString(serialized);
        file.Flush();
        if (file.GetError() != Error.Ok) return false;
        CurrentSave = updated;
        return true;
    }

    private static SaveLoadResult TryRead(string path)
    {
        if (!global::Godot.FileAccess.FileExists(path))
        {
            return new SaveLoadResult(false, null, "파일 없음", false);
        }

        using var file = global::Godot.FileAccess.Open(path, global::Godot.FileAccess.ModeFlags.Read);
        if (file is null)
        {
            return new SaveLoadResult(false, null, "파일 열기 실패", false);
        }

        return SertzSaveStore.DeserializeAndVerify(file.GetAsText());
    }

    private void SyncAccessibility()
    {
        AccessibilitySettings.Instance?.Apply(
            CurrentSave.ScreenShakeScale,
            CurrentSave.FlashIntensityScale,
            CurrentSave.HitstopEnabled
        );
    }
}
