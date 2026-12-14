using Godot;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

public partial class TitleScreenController : Control
{
    private HSlider _shake = null!, _flash = null!;
    private CheckButton _hitstop = null!;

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
        var dialog = GetNode<AcceptDialog>("Settings");
        var grid = dialog.GetNode<GridContainer>("Details/Grid");
        _shake = grid.GetNode<HSlider>("ShakeSlider");
        _flash = grid.GetNode<HSlider>("FlashSlider");
        _hitstop = grid.GetNode<CheckButton>("HitstopToggle");

        var save = SaveManager.Instance!.CurrentSave;
        bool hasSave = SaveManager.Instance.HasExistingSave();
        resume.Visible = records.Visible = hasSave;
        if (hasSave)
        {
            var catalog = GameState.Instance?.Catalog;
            var stage = catalog?.FindStage(save.CurrentStageId);
            var cls = catalog?.FindClass(save.ClassKey);
            resume.Text = $"이어하기   ·   Lv.{save.Level} {cls?.Name ?? "전사"}";
            records.Text = stage?.Name ?? save.CurrentStageId;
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
        quit.Pressed += () => GetTree().Quit();
        settings.Pressed += () => dialog.PopupCentered(new Vector2I(540, 356));

        // Restore before connecting signals. Opening the title must never write a save.
        _shake.Value = save.ScreenShakeScale * 100;
        _flash.Value = save.FlashIntensityScale * 100;
        _hitstop.ButtonPressed = save.HitstopEnabled;
        void ShowLevels()
        {
            grid.GetNode<Label>("ShakeLabel").Text = $"화면 흔들림   {_shake.Value}%";
            grid.GetNode<Label>("FlashLabel").Text = $"피격 · 시너지 섬광   {_flash.Value}%";
        }
        ShowLevels();
        _shake.ValueChanged += _ => ShowLevels();
        _flash.ValueChanged += _ => ShowLevels();
        dialog.Confirmed += ApplyAccessibility;
        dialog.Canceled += ApplyAccessibility;

        AccessibilityName = "하루는 웨폰마스터가 되었다.";
        Poster();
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
        button.AddThemeStyleboxOverride("normal", primary ? Skin("8a391d", "efa554") : Skin("302343", "765372"));
        button.AddThemeStyleboxOverride("hover", primary ? Skin("a84b1f", "ffda86") : Skin("493559", "cca071"));
        button.AddThemeStyleboxOverride("pressed", Skin("55213b", "ffcc88"));
        button.AddThemeStyleboxOverride("focus", Skin("ffffff08", "ffe5a4"));
        button.AddThemeColorOverride("font_color", new Color("fff1d6"));
        button.AddThemeFontSizeOverride("font_size", primary ? 23 : size);
    }

    private void ApplyAccessibility()
    {
        var save = SaveManager.Instance!.CurrentSave;
        double shake = _shake.Value / 100, flash = _flash.Value / 100;
        bool hitstop = _hitstop.ButtonPressed;
        if (shake == save.ScreenShakeScale && flash == save.FlashIntensityScale && hitstop == save.HitstopEnabled) return;
        AccessibilitySettings.Instance?.Apply(shake, flash, hitstop);
        SaveManager.Instance.Save(save with { ScreenShakeScale = shake, FlashIntensityScale = flash, HitstopEnabled = hitstop });
    }

    private void StartCampaign()
    {
        GameState.Instance?.StartNewCampaign();
        EnterWorld();
    }

    private void EnterWorld() => GetTree().ChangeSceneToFile("res://scenes/World.tscn");
}
