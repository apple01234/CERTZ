using Godot;
using Sertz.Core.Narrative;

namespace Sertz.Godot.Ui;

/// <summary>
/// 정본 서사 대화 오버레이 (하루 · 라일락 · 디오).
/// </summary>
public partial class DialogueOverlayController : Control
{
    private TextureRect _portrait = null!;
    private Label _speakerLabel = null!;
    private Label _bodyLabel = null!;
    private Button _nextButton = null!;

    private IReadOnlyList<DialogueLine> _lines = [];
    private int _index;
    private Action? _onCompleted;

    public override void _Ready()
    {
        _portrait = GetNode<TextureRect>("Panel/Margin/HBox/Portrait");
        _speakerLabel = GetNode<Label>("Panel/Margin/HBox/VBox/Speaker");
        _bodyLabel = GetNode<Label>("Panel/Margin/HBox/VBox/Body");
        _nextButton = GetNode<Button>("Panel/Margin/HBox/VBox/NextButton");

        _nextButton.Pressed += Advance;
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
    }

    public void PlaySequence(IReadOnlyList<DialogueLine> lines, Action onCompleted)
    {
        if (lines.Count == 0)
        {
            onCompleted();
            return;
        }

        _lines = lines;
        _index = 0;
        _onCompleted = onCompleted;
        Visible = true;
        GetTree().Paused = true;
        RenderCurrentLine();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;
        if (@event.IsActionPressed("ui_accept")
            || @event.IsActionPressed("attack")
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            Advance();
            GetViewport().SetInputAsHandled();
        }
    }

    private void Advance()
    {
        _index++;
        if (_index >= _lines.Count)
        {
            Visible = false;
            GetTree().Paused = false;
            var cb = _onCompleted;
            _onCompleted = null;
            cb?.Invoke();
            return;
        }

        RenderCurrentLine();
    }

    private void RenderCurrentLine()
    {
        var line = _lines[_index];
        _speakerLabel.Text = line.Speaker;
        _bodyLabel.Text = line.Text;
        _nextButton.Text = _index == _lines.Count - 1 ? "전투 시작 ▶" : "다음 ▶";

        string portraitPath = line.PortraitId == "dio"
            ? "res://assets/sprites/dio-portrait.png"
            : "res://assets/sprites/haru-portrait.png";
        if (ResourceLoader.Exists(portraitPath))
        {
            _portrait.Texture = ResourceLoader.Load<Texture2D>(portraitPath);
        }
    }
}
