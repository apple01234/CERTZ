#if DEBUG
using Godot;
using Sertz.Core.Save;
using Sertz.Godot.Autoload;
using Sertz.Godot.World;
using System.IO;
using File = System.IO.File;

// Never manufacture damaged saves in a player's profile.
public partial class SaveRoute : Node
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public override async void _Ready()
    {
        var manager = SaveManager.Instance!;
        var gs = GameState.Instance!;
        string primary = ProjectSettings.GlobalizePath(SaveManager.SavePath);
        string backup = ProjectSettings.GlobalizePath(SaveManager.BackupPath);
        try
        {
            Require(OS.GetUserDataDir().StartsWith("/tmp/sertz-route-", StringComparison.Ordinal)
                && !manager.HasExistingSave() && !Path.Exists(primary + ".tmp"), "Use a fresh sertz-route-* profile");
            Require(!manager.CanContinue, "Empty profile offered a campaign");
            gs.RunMode = GameRunMode.TrainingArena;
            gs.StartNewRun();
            Require(gs.SaveArenaResult(true), "Arena result not persisted");
            manager.LoadOrCreate();
            Require(!manager.CanContinue && manager.CurrentSave.RunsCompleted == 1, "Arena created a ghost campaign");

            Require(gs.StartNewCampaign(), "First campaign failed");
            Require(manager.CanContinue && manager.CurrentSave.BestWaveReached == 4, "Arena best lost");
            Require(manager.Save(manager.CurrentSave with
            {
                Level = 45, DefeatedBossKeys = ["dio"], BossDioDefeated = true,
                StoryChoices = new() { ["haruWho"] = "old" }, UnlockedRelicIds = ["old"],
            }), "Checkpoint failed");
            gs.ContinueCampaign();
            gs.RunMode = GameRunMode.TrainingArena;
            Require(gs.SaveArenaResult(false) && manager.CurrentSave.Level == 45, "Training replaced campaign progress");
            foreach (bool won in new[] { true, false })
            {
                var world = GD.Load<PackedScene>("res://scenes/World.tscn").Instantiate<WorldController>();
                AddChild(world);
                var before = manager.CurrentSave;
                Directory.CreateDirectory(primary + ".tmp");
                world.Call("EndArena", won);
                var prompt = world.GetNode<ConfirmationDialog>("RetrySave");
                world.Notification((int)NotificationWMCloseRequest);
                prompt.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
                Require(prompt.Visible && manager.LastWriteFailed && manager.CurrentSave == before, "Lost pending arena result");
                Directory.Delete(primary + ".tmp");
                prompt.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
                world.Call("EndArena", won);
                var after = manager.LoadOrCreate();
                Require(after.RunsCompleted == before.RunsCompleted + (won ? 1 : 0) && after.Level == 45 &&
                    !prompt.Visible && after.BestWaveReached == 4, "Repeated or lost arena result");
                world.QueueFree();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                GetTree().Paused = false;
            }
            GD.Print("SERTZ_ARENA_RETRY_OK");
            gs.ContinueCampaign();

            string good = File.ReadAllText(primary);
            Directory.CreateDirectory(primary + ".tmp");
            Require(!gs.StartNewCampaign() && manager.LastWriteFailed, "A write failure started a new game");
            Require(File.ReadAllText(primary) == good && gs.Progression.Level == 45, "Failed overwrite lost progress");
            Directory.Delete(primary + ".tmp");
            Require(gs.StartNewCampaign() && !manager.LastWriteFailed, "Retry failed");
            Require(manager.CurrentSave.Level == 1 && !manager.CurrentSave.BossDioDefeated
                && manager.CurrentSave.StoryChoices.Count == 0 && gs.UnlockedRelicIds.Count == 0
                && manager.CurrentSave.RunsCompleted == 2, "New game leaked old campaign or lost training records");

            File.WriteAllText(primary, "damaged");
            manager.LoadOrCreate();
            Require(manager.State == SaveState.Recovered && manager.CurrentSave.Level == 45
                && manager.CanContinue && File.ReadAllText(backup) == good, "Recovery lost verified backup");
            Require(SertzSaveStore.DeserializeAndVerify(File.ReadAllText(primary)).Succeeded, "Primary not repaired");

            const string future = """{"schemaVersion":999,"payload":{"next":true}}""";
            File.WriteAllText(primary, future);
            manager.LoadOrCreate();
            Require(manager.State == SaveState.NewerVersion && !manager.CanContinue && !gs.StartNewCampaign()
                && File.ReadAllText(primary) == future && File.ReadAllText(backup) == good, "Downgrade destroyed save");

            File.WriteAllText(primary, "{");
            File.WriteAllText(backup, "[]");
            manager.LoadOrCreate();
            gs.RunMode = GameRunMode.TrainingArena;
            Require(manager.State == SaveState.Damaged && !manager.CanContinue && !gs.SaveArenaResult(true)
                && File.ReadAllText(primary) == "{" && File.ReadAllText(backup) == "[]", "Damaged saves overwritten");
            var title = GD.Load<PackedScene>("res://scenes/TitleScreen.tscn").Instantiate<Control>();
            AddChild(title);
            Require(!title.GetNode<Button>("Menu/Options/ContinueButton").Visible
                && title.GetNode<Label>("Menu/Options/SaveNotice").Visible, "Title hid save damage");
            title.GetNode<Button>("Menu/Options/StartButton").EmitSignal(BaseButton.SignalName.Pressed);
            var confirm = title.GetNode<ConfirmationDialog>("Overwrite");
            Require(confirm.Visible && File.ReadAllText(primary) == "{", "Damaged save replaced without confirmation");
            confirm.Hide();
            Require(gs.StartNewCampaign() && manager.CanContinue, "Confirmed reset failed");
            title.QueueFree();
            AudioManager.Instance!.StopAll();
            await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
            GD.Print("SERTZ_SAVE_OK");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            GetTree().Quit(1);
        }
    }
}
#endif
