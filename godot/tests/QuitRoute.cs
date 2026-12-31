#if DEBUG
using Godot;
using Sertz.Core.Save;
using Sertz.Godot.Autoload;
using Sertz.Godot.World;
using System.IO;
using File = System.IO.File;

// Exercise the real scene notification path. The successful retry requests SceneTree.Quit().
public partial class QuitRoute : Node
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public override async void _Ready()
    {
        try
        {
            ProcessMode = ProcessModeEnum.Always;
            var saves = SaveManager.Instance!;
            string file = ProjectSettings.GlobalizePath(SaveManager.SavePath);
            Require(OS.GetUserDataDir().StartsWith("/tmp/sertz-route-", StringComparison.Ordinal)
                && !saves.HasExistingSave() && !Path.Exists(file + ".tmp"), "Use an empty sertz-route-* profile");
            var gs = GameState.Instance!;
            Require(gs.StartNewCampaign(), "Could not create checkpoint");
            gs.Progression.MarkPrologueCompleted();
            var world = GD.Load<PackedScene>("res://scenes/World.tscn").Instantiate<WorldController>();
            world.ProcessMode = ProcessModeEnum.Pausable;
            AddChild(world);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!GetTree().AutoAcceptQuit, "Window close still auto-quits");
            var previous = File.ReadAllText(file);
            gs.Progression.RecordChoice("quitTest", "unsaved");
            Directory.CreateDirectory(file + ".tmp");
            foreach (bool paused in new[] { true, false })
            {
                GetTree().Paused = paused;
                world.Notification((int)NotificationWMCloseRequest);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var prompt = world.GetNode<ConfirmationDialog>("RetryQuit");
                Require(prompt.Visible && GetTree().Paused && saves.LastWriteFailed, "Failed close not intercepted");
                prompt.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
                Require(prompt.Visible && File.ReadAllText(file) == previous, "Failed retry changed the checkpoint");
                prompt.GetCancelButton().EmitSignal(BaseButton.SignalName.Pressed);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(GetTree().Paused == paused && !world.HasNode("RetryQuit"), "Cancel lost the previous pause state");
            }
            gs.Progression.RecordChoice("quitTest", "latest");
            world.Notification((int)NotificationWMCloseRequest);
            Directory.Delete(file + ".tmp");
            AudioManager.Instance!.StopAll();
            await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
            world.GetNode<ConfirmationDialog>("RetryQuit").GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
            var loaded = SertzSaveStore.DeserializeAndVerify(File.ReadAllText(file));
            Require(loaded.Payload?.StoryChoices["quitTest"] == "latest" && !saves.LastWriteFailed, "Lost final change");
            Require(File.ReadAllText(ProjectSettings.GlobalizePath(SaveManager.BackupPath)) == previous, "Lost backup");
            GD.Print("SERTZ_QUIT_OK");
            await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
            throw new InvalidOperationException("Successful retry failed to quit");
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            GetTree().Quit(1);
        }
    }
}
#endif
