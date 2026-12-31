using Godot;
using Sertz.Core.Narrative;
using Sertz.Core.World;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

public partial class TitleScreenController : Control
{
    public override void _Ready()
    {
        if (OathUi.Touch) GetTree().QuitOnGoBack = false;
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

        var manager = SaveManager.Instance!;
        var save = manager.CurrentSave;
        bool hasSave = manager.CanContinue;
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

        if (save.BestWaveReached > 0)
            arena.Text = $"전투 수련   ·   최고 {Math.Min(4, save.BestWaveReached)}/4   ·   승리 {save.RunsCompleted}회";
        if (manager.State == SaveState.NewerVersion)
        {
            ShowNotice("더 최신 버전의 기록입니다. 게임을 업데이트하세요.");
            start.Disabled = true;
        }
        else if (manager.State == SaveState.Damaged)
        {
            ShowNotice("저장 기록과 백업을 읽을 수 없습니다.");
            confirm.DialogText = "이 기기의 저장 기록을 읽을 수 없습니다.\n새로 시작하면 이전 기록을 덮어씁니다. 계속할까요?";
        }
        else if (manager.LastWriteFailed)
            ShowNotice("저장 실패 · 기기의 남은 저장 공간을 확인하세요.");
        else if (manager.State == SaveState.Recovered)
            ShowNotice("직전 백업에서 기록을 복구했습니다.");
        if (GameState.Instance is not { Catalog: not null, Prologue: not null })
        {
            start.Disabled = resume.Disabled = true;
            ShowNotice("이야기 자료를 열 수 없습니다. 설치 파일을 확인하세요.");
        }

        menu.AddThemeStyleboxOverride("panel", OathUi.Frame(18));
        menu.CustomMinimumSize = new Vector2(OathUi.Touch ? 474 : 428, 0);
        OathUi.Button(start, !hasSave, hasSave ? 21 : 26);
        OathUi.Button(resume, true, 25);
        OathUi.Button(arena, false, 20);
        OathUi.Button(settings);
        OathUi.Button(quit);
        foreach (var (btn, icon) in new[] { (start, "weapon"), (resume, "book"), (arena, "armor") })
        {
            btn.Icon = ItemArt.Icon(icon);
            btn.IconAlignment = HorizontalAlignment.Left;
            btn.ExpandIcon = true;
            btn.AddThemeConstantOverride("icon_max_width", 36);
            btn.AddThemeConstantOverride("h_separation", 10);
        }
        OathUi.Text(records, OathUi.Touch ? 20 : 17, OathUi.Gold);
        OathUi.Button(confirm.GetCancelButton(), true);
        OathUi.Button(confirm.GetOkButton());
        confirm.Confirmed += StartCampaign;
        start.Pressed += () =>
        {
            if (!hasSave && manager.State != SaveState.Damaged) { StartCampaign(); return; }
            confirm.PopupCentered(OathUi.Touch ? new Vector2I(596, 220) : new Vector2I(478, 180));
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
        if (!platform.ShowKeyboardHints) settings.Text = "설정";
        quit.Visible = platform.ShowQuitButton;
        foreach (var btn in new[] { start, resume, arena, settings, quit })
            btn.CustomMinimumSize = new Vector2(btn.CustomMinimumSize.X, OathUi.Touch ? 68 : btn == (hasSave ? resume : start) ? 68 : 50);
        quit.Pressed += () => GetTree().Quit();
        settings.Pressed += desktop.Open;

        AccessibilityName = "하루는 웨폰마스터가 되었다.";
        Poster(desktop);
        MoveChild(desktop, -1);
        Resized += LayoutPoster;
        LayoutPoster();
        (start.Disabled ? arena : hasSave ? resume : start).GrabFocus();
        menu.MinimumSizeChanged += LayoutPoster;
        Callable.From(LayoutPoster).CallDeferred();
        AudioManager.Instance?.PlayBgm("res://assets/audio/bgm_ut_title.ogg", -8f, 0.2f);
    }

    public override void _Notification(int what)
    {
        if (what != NotificationWMGoBackRequest || !IsNodeReady() || !OathUi.Touch) return;
        if (GetNode<ConfirmationDialog>("Overwrite") is { Visible: true } confirm) confirm.Hide();
        else if (GetNode<DesktopMenu>("DesktopMenu") is { Visible: true } menu) menu.Close();
        else if (_looks.Visible) { _looks.Hide(); _outfits.Text = "외형 변경"; }
    }

    private void StartCampaign()
    {
        if (GameState.Instance?.StartNewCampaign() == true) EnterWorld();
        else ShowNotice("저장 실패 · 저장 공간을 확인한 뒤 다시 시도하세요.");
    }

    private void ShowNotice(string message)
    {
        var notice = GetNode<Label>("Menu/Options/SaveNotice");
        notice.Text = message;
        notice.Show();
        GetNode<PanelContainer>("Menu").ResetSize();
    }

    private void EnterWorld() => GetTree().ChangeSceneToFile("res://scenes/World.tscn");
}
