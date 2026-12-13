using Godot;
using Sertz.Core.World;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// SERTZ Godot 리메이크 타이틀 화면.
/// - 정본 스토리(라일락 월드 1~15장 · 그랜드 플레닛 · 스노리카 외전) 이어하기 / 새 모험
/// - 전투 수련 아레나(4웨이브 + 디오) 독립 진입
/// - 접근성 설정(화면 흔들림·섬광·히트스톱)
/// </summary>
public partial class TitleScreenController : Control
{
    private Button _startButton = null!;
    private Button _continueButton = null!;
    private Button _arenaButton = null!;
    private Button _quitButton = null!;
    private Label _recordLabel = null!;
    private HSlider _shakeSlider = null!;
    private HSlider _flashSlider = null!;
    private CheckButton _hitstopToggle = null!;

    public override void _Ready()
    {
        _startButton = GetNode<Button>("Center/VBox/StartButton");
        _continueButton = GetNode<Button>("Center/VBox/ContinueButton");
        _quitButton = GetNode<Button>("Center/VBox/QuitButton");
        _recordLabel = GetNode<Label>("Center/VBox/RecordLabel");
        _shakeSlider = GetNode<HSlider>("Center/VBox/AccessibilityPanel/Margin/Grid/ShakeSlider");
        _flashSlider = GetNode<HSlider>("Center/VBox/AccessibilityPanel/Margin/Grid/FlashSlider");
        _hitstopToggle = GetNode<CheckButton>("Center/VBox/AccessibilityPanel/Margin/Grid/HitstopToggle");

        // 전투 수련 아레나 버튼 동적 삽입
        var vbox = GetNode<VBoxContainer>("Center/VBox");
        _arenaButton = new Button
        {
            Text = "⚔ 전투 수련 아레나 (4웨이브 + 디오 · 본편 독립)",
            CustomMinimumSize = new Vector2(0, 42),
        };
        vbox.AddChild(_arenaButton);
        vbox.MoveChild(_arenaButton, _continueButton.GetIndex() + 1);

        _startButton.Text = "▶ 새 정본 모험 시작 (라일락 월드 1-1 · 절벽의 약속)";
        _startButton.Pressed += OnStartNewCampaign;
        _continueButton.Pressed += OnContinueCampaign;
        _arenaButton.Pressed += OnStartTrainingArena;
        _quitButton.Pressed += () => GetTree().Quit();

        _shakeSlider.ValueChanged += _ => ApplyAccessibility();
        _flashSlider.ValueChanged += _ => ApplyAccessibility();
        _hitstopToggle.Toggled += _ => ApplyAccessibility();

        var save = SaveManager.Instance?.CurrentSave;
        bool hasSave = SaveManager.Instance?.HasExistingSave() ?? false;
        _continueButton.Visible = hasSave;

        if (save is not null)
        {
            _shakeSlider.Value = save.ScreenShakeScale * 100.0;
            _flashSlider.Value = save.FlashIntensityScale * 100.0;
            _hitstopToggle.ButtonPressed = save.HitstopEnabled;

            var catalog = GameState.Instance?.Catalog;
            var stage = catalog?.FindStage(save.CurrentStageId);
            var cls = catalog?.FindClass(save.ClassKey);
            string stageText = stage is not null ? StoryProgressionEngine.FormatStageBadge(stage) : save.CurrentStageId;
            string clsText = cls?.Name ?? "전사";

            _continueButton.Text = $"이어하기 — Lv.{save.Level} {clsText} · {stageText}";
            _recordLabel.Text = $"방문 구역 {save.VisitedStages.Count}/116 · 격퇴 보스 {save.DefeatedBossKeys.Count}종 · 발견 유물 {save.UnlockedRelicIds.Count}종";
        }

        AudioManager.Instance?.PlayBgm("res://assets/audio/bgm_forest_1.ogg", -10f);
    }

    private void ApplyAccessibility()
    {
        double shake = _shakeSlider.Value / 100.0;
        double flash = _flashSlider.Value / 100.0;
        bool hitstop = _hitstopToggle.ButtonPressed;

        AccessibilitySettings.Instance?.Apply(shake, flash, hitstop);
        if (SaveManager.Instance is not null)
        {
            SaveManager.Instance.Save(SaveManager.Instance.CurrentSave with
            {
                ScreenShakeScale = shake,
                FlashIntensityScale = flash,
                HitstopEnabled = hitstop,
            });
        }
    }

    private void OnStartNewCampaign()
    {
        GameState.Instance?.StartNewCampaign();
        GetTree().ChangeSceneToFile("res://scenes/World.tscn");
    }

    private void OnContinueCampaign()
    {
        GameState.Instance?.ContinueCampaign();
        GetTree().ChangeSceneToFile("res://scenes/World.tscn");
    }

    private void OnStartTrainingArena()
    {
        if (GameState.Instance is not null)
        {
            GameState.Instance.RunMode = GameRunMode.TrainingArena;
        }
        GetTree().ChangeSceneToFile("res://scenes/World.tscn");
    }
}
