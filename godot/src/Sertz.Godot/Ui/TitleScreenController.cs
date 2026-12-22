using Godot;
using Sertz.Core.Narrative;
using Sertz.Core.World;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

public partial class TitleScreenController : Control
{
    public override void _Ready()
    {
        var menu = GetNode<PanelContainer>("Menu");
        var options = menu.GetNode<VBoxContainer>("Options");
        var start = options.GetNode<Button>("StartButton");
        var resume = options.GetNode<Button>("ContinueButton");
        var records = options.GetNode<Label>("RecordLabel");
        var arena = options.GetNode<Button>("ArenaButton");
        var settings = options.GetNode<Button>("Footer/Settings");
        var quit = options.GetNode<Button>("Footer/Quit");
        var confirm = GetNode<ConfirmationDialog>("Overwrite");
        var desktop = new DesktopMenu { Name = "DesktopMenu", IsTitle = true };
        AddChild(desktop);

        var save = SaveManager.Instance!.CurrentSave;
        bool hasSave = SaveManager.Instance.HasExistingSave();
        resume.Visible = records.Visible = hasSave;
        if (hasSave)
        {
            var catalog = GameState.Instance?.Catalog;
            var stage = catalog?.FindStage(save.CurrentStageId);
            var cls = catalog?.FindClass(save.ClassKey);
            resume.Text = $"이어하기   ·   Lv.{save.Level} {cls?.Name ?? "전사"}";
            records.Text = (save.SeenCutscenes.Contains(StoryProgressionEngine.EndingMemory) ? "서약 완수 · " : "")
                + (stage?.Name ?? save.CurrentStageId);
            records.TooltipText = $"방문 구역 {save.VisitedStages.Count} · 격퇴 보스 {save.DefeatedBossKeys.Count}종 · 발견 유물 {save.UnlockedRelicIds.Count}종";
        }

        Style(start, !hasSave);
        Style(resume, true);
        Style(arena, false);
        Style(settings, false, 17);
        Style(quit, false, 17);
        confirm.Confirmed += StartCampaign;
        start.Pressed += () =>
        {
            if (!hasSave) { StartCampaign(); return; }
            confirm.PopupCentered(new Vector2I(440, 154));
            confirm.GetCancelButton().GrabFocus();
        };
        resume.Pressed += () =>
        {
            GameState.Instance?.ContinueCampaign();
            EnterWorld();
        };
        arena.Pressed += () =>
        {
            GameState.Instance!.RunMode = GameRunMode.TrainingArena;
            EnterWorld();
        };
        var platform = PlatformUiProfile.For(VirtualTouchControls.Enabled);
        quit.Visible = platform.ShowQuitButton;
        foreach (var btn in new[] { start, resume, arena, settings, quit })
            btn.CustomMinimumSize = new Vector2(btn.CustomMinimumSize.X, Math.Max(btn.CustomMinimumSize.Y, platform.MinTouchButtonHeight));
        quit.Pressed += () => GetTree().Quit();
        settings.Pressed += desktop.Open;

        AccessibilityName = "하루는 웨폰마스터가 되었다.";
        Poster(desktop);
        MoveChild(desktop, -1);
        Resized += LayoutPoster;
        LayoutPoster();
        (hasSave ? resume : start).GrabFocus();
        Callable.From(menu.ResetSize).CallDeferred();
        AudioManager.Instance?.PlayBgm("res://assets/audio/bgm_ut_title.ogg", -8f, 0.2f);
    }

    private static void Style(Button button, bool primary, int size = 20)
    {
        StyleBoxFlat Skin(string fill, string edge)
        {
            var box = new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(edge) };
            box.SetCornerRadiusAll(7);
            box.SetBorderWidthAll(2);
            return box;
        }
        button.AddThemeStyleboxOverride("normal", primary ? Skin("6142a0", "efcdff") : Skin("252442", "686990"));
        button.AddThemeStyleboxOverride("hover", primary ? Skin("7755af", "ffda86") : Skin("443959", "ccaa91"));
        button.AddThemeStyleboxOverride("pressed", Skin("432474", "ffcc88"));
        button.AddThemeStyleboxOverride("focus", Skin("ffffff08", "ffe5a4"));
        button.AddThemeColorOverride("font_color", new Color("fff1d6"));
        button.AddThemeFontSizeOverride("font_size", primary ? 23 : size);
    }

    private void StartCampaign()
    {
        GameState.Instance?.StartNewCampaign();
        EnterWorld();
    }

    private void EnterWorld() => GetTree().ChangeSceneToFile("res://scenes/World.tscn");
}
