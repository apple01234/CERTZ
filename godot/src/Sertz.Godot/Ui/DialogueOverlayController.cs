using Godot;
using Sertz.Core.Narrative;

namespace Sertz.Godot.Ui;

/// <summary>
/// 정본 서사 대화 + 선택지 오버레이.
/// - 31명 정본 인물 초상화(res://assets/portraits/*.png)를 자동 매핑한다.
/// - Prologue.json의 선택지(예: haruWho 3선택지)를 대화 중간 또는 끝에 표시한다.
/// </summary>
public partial class DialogueOverlayController : Control
{
    private TextureRect _portrait = null!;
    private Label _speakerLabel = null!;
    private Label _bodyLabel = null!;
    private Button _nextButton = null!;
    private VBoxContainer _choicesBox = null!;
    private Label _choicePromptLabel = null!;

    private IReadOnlyList<DialogueLine> _lines = [];
    private int _index;
    private Action? _onCompleted;

    private IReadOnlyList<PrologueChoice> _pendingChoices = [];
    private string _choicePrompt = "";
    private int _choiceAfterIndex = -1;
    private Action<string>? _onChoiceSelected;
    private bool _awaitingChoice;

    public override void _Ready()
    {
        _portrait = GetNode<TextureRect>("Panel/Margin/HBox/Portrait");
        _speakerLabel = GetNode<Label>("Panel/Margin/HBox/VBox/Speaker");
        _bodyLabel = GetNode<Label>("Panel/Margin/HBox/VBox/Body");
        _nextButton = GetNode<Button>("Panel/Margin/HBox/VBox/NextButton");

        var vbox = GetNode<VBoxContainer>("Panel/Margin/HBox/VBox");
        _choicePromptLabel = new Label { Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _choicePromptLabel.AddThemeFontSizeOverride("font_size", 21);
        _choicesBox = new VBoxContainer { Visible = false };
        _choicesBox.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(_choicePromptLabel);
        vbox.AddChild(_choicesBox);
        vbox.MoveChild(_choicePromptLabel, vbox.GetChildCount() - 3);
        vbox.MoveChild(_choicesBox, vbox.GetChildCount() - 2);

        _nextButton.Pressed += Advance;
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
    }

    public void PlaySequence(IReadOnlyList<DialogueLine> lines, Action onCompleted)
    {
        PlaySequenceWithChoice(lines, [], "", -1, null, onCompleted);
    }

    public void PlaySequenceWithChoice(
        IReadOnlyList<DialogueLine> lines,
        IReadOnlyList<PrologueChoice> choices,
        string prompt,
        int choiceAfterIndex,
        Action<string>? onChoiceSelected,
        Action onCompleted)
    {
        if (lines.Count == 0)
        {
            onCompleted();
            return;
        }

        _lines = lines;
        _index = 0;
        _pendingChoices = choices;
        _choicePrompt = prompt;
        _choiceAfterIndex = choiceAfterIndex;
        _onChoiceSelected = onChoiceSelected;
        _awaitingChoice = false;
        _onCompleted = onCompleted;

        ClearChoicesUi();
        Visible = true;
        GetTree().Paused = true;
        RenderCurrentLine();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;
        if (_awaitingChoice)
        {
            if (@event is InputEventKey { Pressed: true, Echo: false } key)
            {
                int index = (int)key.Keycode - (int)Key.Key1;
                if (index >= 0 && index < _pendingChoices.Count)
                {
                    OnChoiceClicked(_pendingChoices[index].Id);
                    GetViewport().SetInputAsHandled();
                }
            }
            return;
        }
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
        if (_awaitingChoice) return;

        int nextIndex = _index + 1;
        if (_pendingChoices.Count > 0 && _choiceAfterIndex >= 0 && nextIndex == _choiceAfterIndex)
        {
            ShowChoicePrompt();
            return;
        }

        _index = nextIndex;
        if (_index >= _lines.Count)
        {
            if (_pendingChoices.Count > 0)
            {
                ShowChoicePrompt();
                return;
            }
            FinishSequence();
            return;
        }

        RenderCurrentLine();
    }

    private void ShowChoicePrompt()
    {
        _awaitingChoice = true;
        _bodyLabel.Visible = false;
        _nextButton.Visible = false;
        _choicePromptLabel.Visible = !string.IsNullOrWhiteSpace(_choicePrompt);
        _choicePromptLabel.Text = _choicePrompt;
        _choicesBox.Visible = true;

        foreach (Node child in _choicesBox.GetChildren())
        {
            child.QueueFree();
        }

        for (int i = 0; i < _pendingChoices.Count; i++)
        {
            var choice = _pendingChoices[i];
            var btn = new Button
            {
                Text = $"{i + 1}    {choice.Label}",
                CustomMinimumSize = new Vector2(0, 50),
            };
            string capturedId = choice.Id;
            btn.Pressed += () => OnChoiceClicked(capturedId);
            _choicesBox.AddChild(btn);
            if (i == 0) btn.GrabFocus();
        }
    }

    private void OnChoiceClicked(string choiceId)
    {
        _awaitingChoice = false;
        _pendingChoices = [];
        _choiceAfterIndex = -1;
        ClearChoicesUi();
        _nextButton.Visible = true;

        var choiceCb = _onChoiceSelected;
        _onChoiceSelected = null;
        choiceCb?.Invoke(choiceId);

        _index++;
        if (_index >= _lines.Count)
        {
            FinishSequence();
            return;
        }
        RenderCurrentLine();
    }

    private void ClearChoicesUi()
    {
        _bodyLabel.Visible = true;
        _choicePromptLabel.Visible = false;
        _choicesBox.Visible = false;
        foreach (Node child in _choicesBox.GetChildren())
        {
            child.QueueFree();
        }
    }

    private void FinishSequence()
    {
        Visible = false;
        GetTree().Paused = false;
        var cb = _onCompleted;
        _onCompleted = null;
        cb?.Invoke();
    }

    private void RenderCurrentLine()
    {
        var line = _lines[_index];
        _speakerLabel.Text = line.Speaker;
        _bodyLabel.Text = line.Text;
        _nextButton.Visible = true;
        bool last = _index == _lines.Count - 1;
        bool choose = _pendingChoices.Count > 0 && (last || _index + 1 == _choiceAfterIndex);
        _nextButton.Text = choose ? "선택하기" : last ? "닫기" : "다음";

        string key = string.IsNullOrWhiteSpace(line.PortraitId)
            ? PortraitResolver.ResolvePortraitKey(line.Speaker)
            : line.PortraitId;

        string portraitPath = $"res://assets/portraits/{key}.png";
        if (!ResourceLoader.Exists(portraitPath))
        {
            portraitPath = key == "dio"
                ? "res://assets/sprites/dio-portrait.png"
                : "res://assets/sprites/haru-portrait.png";
        }
        if (ResourceLoader.Exists(portraitPath))
        {
            _portrait.Texture = ResourceLoader.Load<Texture2D>(portraitPath);
        }
    }
}
