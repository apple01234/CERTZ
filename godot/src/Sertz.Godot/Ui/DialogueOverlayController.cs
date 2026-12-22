using Godot;
using Sertz.Core.Narrative;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// 정본 서사 대화 + 선택지 오버레이 (판타지 액션 RPG UI).
/// </summary>
public partial class DialogueOverlayController : Control
{
    private const float CharsPerSecond = 38f;

    private TextureRect _portrait = null!;
    private readonly CastPortrait _actor = new() { Name = "SpeakerArt", Visible = false };
    private PanelContainer _panel = null!;
    private readonly ColorRect _shade = new() { Color = new Color("13132985"), MouseFilter = MouseFilterEnum.Ignore };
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

    private string _fullText = "";
    private string _currentSpeaker = "";
    private float _charTimer;
    private int _revealedChars;
    private bool _typing;

    public override void _Ready()
    {
        _panel = GetNode<PanelContainer>("Panel");
        AddChild(_shade);
        _shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_actor);
        MoveChild(_panel, -1);
        Resized += ArrangeSpeaker;
        _portrait = GetNode<TextureRect>("Panel/Margin/HBox/Portrait");
        _speakerLabel = GetNode<Label>("Panel/Margin/HBox/VBox/Speaker");
        _bodyLabel = GetNode<Label>("Panel/Margin/HBox/VBox/Body");
        _nextButton = GetNode<Button>("Panel/Margin/HBox/VBox/NextButton");

        var vbox = GetNode<VBoxContainer>("Panel/Margin/HBox/VBox");
        _choicePromptLabel = new Label { Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _choicePromptLabel.AddThemeFontSizeOverride("font_size", 21);
        _choicePromptLabel.AddThemeColorOverride("font_color", new Color("fff1b8"));
        _choicesBox = new VBoxContainer { Visible = false };
        _choicesBox.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(_choicePromptLabel);
        vbox.AddChild(_choicesBox);
        vbox.MoveChild(_choicePromptLabel, vbox.GetChildCount() - 3);
        vbox.MoveChild(_choicesBox, vbox.GetChildCount() - 2);

        StyleButton(_nextButton);
        if (!VirtualTouchControls.Enabled) ControllerIconHelper.ApplyToButton(_nextButton, "ui_accept", 20);
        _nextButton.Pressed += Advance;
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
    }

    private void ArrangeSpeaker()
    {
        // Keep the face clear even when the three-choice panel grows upwards.
        float height = Mathf.Min(Size.Y * .9f, Size.X * .51f);
        _actor.Place(height * .35f, Size.Y + 2, height);
        _panel.OffsetLeft = _actor.Visible ? Mathf.Round(height * .66f) : 72;
        _panel.OffsetRight = _actor.Visible ? -40 : -72;
        _panel.OffsetTop = _actor.Visible ? -282 : -236;
        _panel.OffsetBottom = _actor.Visible ? -42 : -22;
    }

    /// <summary>
    /// DialogueManager(addons/dialogue_manager) .dialogue 리소스 재생 브리지.
    /// 기존 정본 JSON 대화(PlaySequence)를 유지하면서 .dialogue 분기 스크립트도 동일 오버레이로 재생한다.
    /// </summary>
    public async void PlayDialogueResource(string resourcePath, string title, Action onCompleted)
    {
        if (!ResourceLoader.Exists(resourcePath))
        {
            onCompleted();
            return;
        }
        var res = ResourceLoader.Load<Resource>(resourcePath);
        if (res is null)
        {
            onCompleted();
            return;
        }

        var collected = new List<DialogueLine>();
        string nextId = title;
        for (int guard = 0; guard < 64; guard++)
        {
            var dmLine = await DialogueManagerRuntime.DialogueManager.GetNextDialogueLine(res, nextId);
            if (dmLine is null) break;
            if (!string.IsNullOrWhiteSpace(dmLine.Text))
            {
                collected.Add(new DialogueLine(dmLine.Character ?? "", PortraitId: "", Text: dmLine.Text));
            }
            if (string.IsNullOrEmpty(dmLine.NextId)) break;
            nextId = dmLine.NextId;
        }

        if (collected.Count == 0)
        {
            onCompleted();
            return;
        }
        PlaySequence(collected, onCompleted);
    }

    public override void _Process(double delta)
    {
        if (!Visible || !_typing || _awaitingChoice) return;

        _charTimer += (float)delta;
        float step = 1f / CharsPerSecond;
        while (_charTimer >= step && _revealedChars < _fullText.Length)
        {
            _charTimer -= step;
            _revealedChars++;
            char ch = _fullText[_revealedChars - 1];
            _bodyLabel.VisibleCharacters = _revealedChars;
            if (_actor.Visible) _actor.PulseSpeech(ch);

            if (ch is '.' or '!' or '?' or '…')
            {
                _charTimer -= 0.14f;
            }
            else if (ch is ',' or '·')
            {
                _charTimer -= 0.06f;
            }
            else if (!char.IsWhiteSpace(ch) && ch != '*' && _revealedChars % 2 == 1)
            {
                AudioManager.Instance?.PlayVoiceBlip(_currentSpeaker);
            }
        }

        if (_revealedChars >= _fullText.Length)
        {
            FinishTyping();
        }
    }

    public void PlaySequence(IReadOnlyList<DialogueLine> lines, Action onCompleted)
    {
        PlaySequenceWithChoice(lines, [], "", -1, null, onCompleted);
    }

    public void ShowRetryChoice(string hint, string returnLabel, Action retry, Action leave)
    {
        // Reuse the portrait, keyboard shortcuts and pause handling. Resume only after the overlay closes.
        Action next = leave;
        PlaySequenceWithChoice([new DialogueLine("라일락", "lilac", hint)],
            [new("retry", "바로 재도전"), new("return", returnLabel)], hint, -1,
            id => next = id == "retry" ? retry : leave, () => next());
        ShowChoicePrompt();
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
            || @event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
            || @event is InputEventScreenTouch { Pressed: true })
        {
            Advance();
            GetViewport().SetInputAsHandled();
        }
    }

    private void FinishTyping()
    {
        _typing = false;
        _revealedChars = _fullText.Length;
        _bodyLabel.VisibleCharacters = -1;
        _actor.SetSpeaking(false);
    }

    private void Advance()
    {
        if (_awaitingChoice) return;

        if (_typing)
        {
            FinishTyping();
            return;
        }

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
        _typing = false;
        _actor.SetSpeaking(false);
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
            var platform = PlatformUiProfile.For(VirtualTouchControls.Enabled);
            var btn = new Button
            {
                Text = platform.ShowKeyboardHints ? $"{i + 1}. {choice.Label}" : choice.Label,
                CustomMinimumSize = new Vector2(0, platform.MinTouchButtonHeight),
                Alignment = HorizontalAlignment.Left,
            };
            StyleButton(btn);
            string capturedId = choice.Id;
            btn.Pressed += () => OnChoiceClicked(capturedId);
            _choicesBox.AddChild(btn);
            if (i == 0) btn.GrabFocus();
        }
    }

    private void OnChoiceClicked(string choiceId)
    {
        if (!_awaitingChoice) return;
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
        _typing = false;
        _actor.SetSpeaking(false);
        Visible = false;
        GetTree().Paused = false;
        var cb = _onCompleted;
        _onCompleted = null;
        cb?.Invoke();
    }

    private void RenderCurrentLine()
    {
        var line = _lines[_index];
        _currentSpeaker = line.Speaker;
        bool isNarration = PortraitResolver.IsNarration(line.Speaker);

        string key = string.IsNullOrWhiteSpace(line.PortraitId)
            ? PortraitResolver.ResolvePortraitKey(line.Speaker)
            : line.PortraitId;
        var look = isNarration ? null : BattleLook.Find(key);
        _shade.Visible = look is not null;
        if (look is not null)
        {
            _actor.Pose(look, Live2DCharacterProfile.InferFromDialogue(line.Text));
            _actor.SetSpeaking(true);
        }
        else
        {
            _actor.SetSpeaking(false);
            _actor.Hide();
        }
        ArrangeSpeaker();
        _speakerLabel.Text = isNarration ? $"✦ {line.Speaker}" : line.Speaker;
        _speakerLabel.AddThemeColorOverride("font_color",
            isNarration ? new Color("ffe478") : new Color(look?.Color ?? "fff0b8"));
        _speakerLabel.AddThemeFontSizeOverride("font_size", look is null ? 21 : 28);
        _bodyLabel.AddThemeFontSizeOverride("font_size", look is null ? 21 : 25);

        _fullText = line.Text.TrimStart('*', ' ');
        _bodyLabel.Text = _fullText;
        _revealedChars = 0;
        _charTimer = 0f;
        _typing = true;
        _bodyLabel.VisibleCharacters = 0;

        _nextButton.Visible = true;
        bool last = _index == _lines.Count - 1;
        bool choose = _pendingChoices.Count > 0 && (last || _index + 1 == _choiceAfterIndex);
        _nextButton.Text = choose ? "선택하기" : last ? "닫기" : "다음 ▶";

        _portrait.Visible = !isNarration && look is null;
        if (!_portrait.Visible) return;

        string portraitPath = $"res://assets/portraits/{key}.png";
        if (!ResourceLoader.Exists(portraitPath))
        {
            portraitPath = $"res://assets/portraits/{PortraitResolver.ResolvePortraitKey(line.Speaker)}.png";
        }
        if (ResourceLoader.Exists(portraitPath))
        {
            _portrait.Texture = ResourceLoader.Load<Texture2D>(portraitPath);
        }
    }

    private static void StyleButton(Button btn)
    {
        StyleBoxFlat Box(Color bg, Color border)
        {
            var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            sb.SetBorderWidthAll(2);
            sb.SetCornerRadiusAll(8);
            sb.ContentMarginLeft = 16;
            sb.ContentMarginRight = 16;
            sb.ContentMarginTop = 8;
            sb.ContentMarginBottom = 8;
            return sb;
        }
        btn.AddThemeStyleboxOverride("normal", Box(new Color(0.08f, 0.10f, 0.19f, 0.95f), new Color("d8b26a")));
        btn.AddThemeStyleboxOverride("hover", Box(new Color(0.14f, 0.17f, 0.30f, 0.98f), new Color("ffe478")));
        btn.AddThemeStyleboxOverride("focus", Box(new Color(0.14f, 0.17f, 0.30f, 0.98f), new Color("ffe478")));
        btn.AddThemeStyleboxOverride("pressed", Box(new Color(0.20f, 0.16f, 0.28f, 1.0f), new Color("fff4b8")));
        btn.AddThemeColorOverride("font_color", new Color("f7f7ff"));
        btn.AddThemeColorOverride("font_hover_color", new Color("ffe478"));
        btn.AddThemeColorOverride("font_focus_color", new Color("ffe478"));
        btn.AddThemeFontSizeOverride("font_size", 19);
    }
}
