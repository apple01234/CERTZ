using Godot;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// SERTZ Godot 리메이크 타이틀 화면.
/// 일일숙제·가챠·광고·상점 배너를 완전히 배제하고 모험 시작·기록·접근성 설정만 제공한다.
/// </summary>
public partial class TitleScreenController : Control
{
    private Button _startButton = null!;
    private Button _continueButton = null!;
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

        _startButton.Pressed += OnStartPressed;
        _continueButton.Pressed += OnStartPressed;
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
            _recordLabel.Text = save.BossDioDefeated
                ? $"최고 웨이브 {save.BestWaveReached} · 디오 격파 완료 ({save.RunsCompleted}회) · 발견 유물 {save.UnlockedRelicIds.Count}종"
                : $"최고 웨이브 {save.BestWaveReached} · 발견 유물 {save.UnlockedRelicIds.Count}종";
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

    private void OnStartPressed()
    {
        GetTree().ChangeSceneToFile("res://scenes/World.tscn");
    }
}
