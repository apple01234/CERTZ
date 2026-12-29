using Godot;
using Sertz.Core.Save;

namespace Sertz.Godot.Autoload;

public enum SaveState { Empty, Ready, Recovered, Damaged, NewerVersion }

/// <summary>
/// user://sertz_save.json 경량 세이브 매니저 (SHA-256 무결성 검증 + 자동 백업).
/// </summary>
public partial class SaveManager : Node
{
    public const string SavePath = "user://sertz_save.json";
    public const string BackupPath = "user://sertz_save.bak.json";

    public static SaveManager? Instance { get; private set; }

    public SertzSavePayload CurrentSave { get; private set; } = new();
    public SaveState State { get; private set; }
    public bool CanContinue => State is SaveState.Ready or SaveState.Recovered && !CurrentSave.IsTrainingRecord;
    public bool LastWriteFailed { get; private set; }
    public event Action<bool>? WriteStatusChanged;

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _Ready()
    {
        LoadOrCreate();
    }

    public bool HasExistingSave() => global::Godot.FileAccess.FileExists(SavePath)
        || global::Godot.FileAccess.FileExists(BackupPath);

    public SertzSavePayload LoadOrCreate()
    {
        LastWriteFailed = false;
        var primary = TryRead(SavePath);
        if (primary.Succeeded && primary.Payload is not null)
        {
            CurrentSave = primary.Payload;
            State = SaveState.Ready;
        }
        else
        {
            // A downgrade must never replace a newer save with yesterday's backup.
            var backup = primary.NewerVersion ? primary : TryRead(BackupPath);
            if (backup.Succeeded && backup.Payload is not null)
            {
                CurrentSave = backup.Payload;
                State = SaveState.Recovered;
                Write(CurrentSave, rotate: false);
            }
            else
            {
                CurrentSave = new SertzSavePayload();
                State = backup.NewerVersion ? SaveState.NewerVersion
                    : HasExistingSave() ? SaveState.Damaged : SaveState.Empty;
            }
        }

        SyncAccessibility();
        return CurrentSave;
    }

    public bool Save(SertzSavePayload payload, bool replaceDamaged = false)
    {
        if (State == SaveState.NewerVersion || State == SaveState.Damaged && !replaceDamaged)
            return ReportWrite(false);
        if (!Write(payload with { SavedAtUtc = DateTimeOffset.UtcNow }, rotate: true)) return false;
        State = SaveState.Ready;
        return true;
    }

    private bool Write(SertzSavePayload updated, bool rotate)
    {
        string serialized = SertzSaveStore.SerializeWithIntegrity(updated);
        try
        {
            // Never truncate the live file, and never rotate a corrupt primary into the backup.
            string primary = ProjectSettings.GlobalizePath(SavePath);
            string backup = ProjectSettings.GlobalizePath(BackupPath);
            string temp = primary + ".tmp";
            System.IO.File.WriteAllText(temp, serialized);
            if (rotate && System.IO.File.Exists(primary))
            {
                string previous = System.IO.File.ReadAllText(primary);
                if (SertzSaveStore.DeserializeAndVerify(previous).Succeeded)
                {
                    System.IO.File.WriteAllText(backup + ".tmp", previous);
                    System.IO.File.Move(backup + ".tmp", backup, overwrite: true);
                }
            }
            System.IO.File.Move(temp, primary, overwrite: true);
            CurrentSave = updated;
            return ReportWrite(true);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[SaveManager] 저장하지 못했습니다. {ex.Message}");
            return ReportWrite(false);
        }
    }

    private bool ReportWrite(bool saved)
    {
        bool changed = LastWriteFailed != !saved;
        LastWriteFailed = !saved;
        if (changed) WriteStatusChanged?.Invoke(saved);
        return saved;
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
