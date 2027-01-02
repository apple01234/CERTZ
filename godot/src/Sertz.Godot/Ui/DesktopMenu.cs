using Godot;
using Sertz.Core.Narrative;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>PC options shared between the title and the paused world, independent of campaign saves.</summary>
public partial class DesktopMenu : Control
{
    public bool IsTitle { get; init; }
    public event Action? PerformanceRequested;
    private Button? _performance;
    internal void ShowPerformanceState(bool enabled)
    {
        if (_performance != null) _performance.Text = enabled ? "성능 표시 끄기" : "성능 표시 켜기";
    }

    private const string ConfigPath = "user://desktop.cfg";
    private readonly PlatformUiProfile _platform = PlatformUiProfile.For(VirtualTouchControls.Enabled);
    private int[] Limits => _platform.FpsPresets;
    private readonly ConfigFile _settings = new();
    private readonly List<Control> _focusRing = [];
    private Button _resume = null!, _limit = null!;
    private Button? _screen;
    private Button? _postBtn;
    private PostProcessingQuality _postQuality;
    private Label _note = null!;
    private Control? _previousFocus;
    private bool _dirty;
    private bool _ownsPause;
    private bool _fullscreen;
    private int _limitIndex;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Hide();
        LoadOptions();
        BuildPanel();
    }

    private void LoadOptions()
    {
        if (global::Godot.FileAccess.FileExists(ConfigPath) && _settings.Load(ConfigPath) != Error.Ok)
        {
            _settings.Clear();
            GD.PushWarning("PC 설정을 읽을 수 없어 기본 설정으로 시작합니다.");
        }

        if (IsTitle && GameState.Instance is { } state)
            state.Look = BattleLook.Find(_settings.GetValue("appearance", "battle", "").AsString()) ?? BattleLook.Choices[0];
        _fullscreen = GetWindow().Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen;
        if (_platform.ShowDisplayModeToggle && _settings.HasSectionKey("pc", "fullscreen"))
            SetFullscreen(_settings.GetValue("pc", "fullscreen").AsBool());
        if (IsTitle && _platform.ShowDisplayModeToggle && !_fullscreen && DisplayServer.GetName() != "headless")
        {
            var window = GetWindow();
            var screen = DisplayServer.ScreenGetUsableRect(window.CurrentScreen);
            float fit = Mathf.Min((float)screen.Size.X / window.Size.X, (float)screen.Size.Y / window.Size.Y);
            if (fit < 1 && window.Size == DisplayServer.ScreenGetSize(window.CurrentScreen) && !_settings.HasSectionKey("pc", "fullscreen"))
                SetFullscreen(true);
            else if (fit is > 0 and < 1)
            {
                window.Size = (Vector2I)((Vector2)window.Size * fit);
                window.Position = screen.Position + (screen.Size - window.Size) / 2;
            }
        }

        _limitIndex = Math.Max(0, Array.IndexOf(Limits, _settings.GetValue("pc", "fps", Engine.MaxFps).AsInt32()));
        if (_settings.HasSectionKey("pc", "fps")) Engine.MaxFps = Limits[_limitIndex];
        if (_platform.ShowVsyncToggle && _settings.HasSectionKey("pc", "vsync")) SetVsync(_settings.GetValue("pc", "vsync").AsBool());
        if (_settings.HasSectionKey("pc", "volume")) SetVolume(Percent("volume", 100));
        if (_settings.HasSectionKey("pc", "mute")) AudioManager.Instance?.SetMuted(_settings.GetValue("pc", "mute").AsBool());
        if (AccessibilitySettings.Instance is { } access)
            access.Apply(Percent("shake", access.ScreenShakeScale * 100) / 100,
                Percent("flash", access.FlashIntensityScale * 100) / 100,
                _settings.GetValue("pc", "hitstop", access.HitstopEnabled).AsBool());
        var defaultPost = PostProcessingProfile.DefaultFor(VirtualTouchControls.Enabled).Quality;
        int savedPost = _settings.GetValue("pc", "post_process", (int)defaultPost).AsInt32();
        _postQuality = Enum.IsDefined(typeof(PostProcessingQuality), savedPost)
            ? (PostProcessingQuality)savedPost
            : defaultPost;
        PostProcessingRig.Instance?.SetQuality(_postQuality);
    }

    private double Percent(string key, double fallback) =>
        Math.Clamp(_settings.GetValue("pc", key, fallback).AsDouble(), 0, 100);

    private void Remember(string key, Variant value)
    {
        _settings.SetValue("pc", key, value);
        _dirty = true;
    }

    internal void ChooseBattleLook(BattleLook look)
    {
        GameState.Instance!.Look = look;
        _settings.SetValue("appearance", "battle", look.Id);
        _dirty = true;
        Persist();
    }

    private void Persist()
    {
        if (!_dirty) return;
        if (_settings.Save(ConfigPath) == Error.Ok) _dirty = false;
        else GD.PushWarning("PC 설정을 저장하지 못했습니다.");
    }

    private void SetFullscreen(bool value)
    {
        if (value == _fullscreen) return;
        _fullscreen = value;
        if (DisplayServer.GetName() != "headless")
            GetWindow().Mode = value ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
    }

    private void ToggleScreen()
    {
        if (!_platform.ShowDisplayModeToggle) return;
        SetFullscreen(!_fullscreen);
        if (_screen is not null) _screen.Text = _fullscreen ? "전체 화면" : "창 모드";
        Remember("fullscreen", _fullscreen);
        Persist();
    }

    private static void SetVolume(double value) =>
        AudioServer.SetBusVolumeDb(0, value <= 0 ? -80f : Mathf.LinearToDb((float)value / 100));

    private static void SetVsync(bool enabled)
    {
        if (DisplayServer.GetName() != "headless")
            DisplayServer.WindowSetVsyncMode(enabled ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
    }

    public void Open()
    {
        if (Visible || GetTree().Paused) return;
        _previousFocus = GetViewport().GuiGetFocusOwner();
        _ownsPause = !IsTitle;
        if (_ownsPause) GetTree().Paused = true;
        Show();
        _resume.GrabFocus();
    }

    public void Close()
    {
        if (!Visible) return;
        Persist();
        Hide();
        if (_ownsPause) GetTree().Paused = false;
        _ownsPause = false;
        if (IsInstanceValid(_previousFocus) && _previousFocus!.IsVisibleInTree())
            _previousFocus.GrabFocus();
        _previousFocus = null;
    }

    public override void _ExitTree() => Persist();

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationPaused && IsNodeReady()) Persist();
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true } key) return;
        bool toggle = key.Keycode == Key.F11 || key.AltPressed && key.Keycode is Key.Enter or Key.KpEnter;
        if (toggle)
        {
            if (!key.Echo) ToggleScreen();
        }
        else if (IsTitle && !Visible && key.Keycode == Key.F1)
        {
            if (!key.Echo) Open();
        }
        else if (!Visible) return;
        else if (key.Keycode is Key.Escape or Key.F1)
        {
            if (!key.Echo) Close();
        }
        else if (key.Keycode is Key.Up or Key.Down or Key.Tab)
        {
            // The panel is a focus trap. Tab must not return to the title controls behind it.
            int index = _focusRing.IndexOf(GetViewport().GuiGetFocusOwner());
            int dir = key.Keycode == Key.Up || key.Keycode == Key.Tab && key.ShiftPressed ? -1 : 1;
            _focusRing[(index + dir + _focusRing.Count) % _focusRing.Count].GrabFocus();
        }
        else if (key.Keycode is Key.Left or Key.Right && GetViewport().GuiGetFocusOwner() == _limit)
            CycleLimit(key.Keycode == Key.Left ? -1 : 1);
        else return;
        GetViewport().SetInputAsHandled();
    }

    // Keep gameplay shortcuts and underlying controls out of the active menu.
    public override void _UnhandledInput(InputEvent @event)
    {
        if (Visible) GetViewport().SetInputAsHandled();
    }

    private void ReturnToTitle()
    {
        if (GameState.Instance is { RunMode: GameRunMode.StoryCampaign } gs && !gs.SaveCampaignProgress())
        {
            _note.Text = "저장 실패 · 저장 공간을 확인한 뒤 다시 시도하세요.";
            return;
        }
        Close();
        GetTree().ChangeSceneToFile("res://scenes/TitleScreen.tscn");
    }

    private static Label Caption(string text, int size = 16, string color = "e1e9ff")
    {
        var label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color(color));
        return label;
    }

    private Button ActionButton(string name, string text, Action onPress, bool primary = false)
    {
        var button = new Button { Name = name, Text = text, CustomMinimumSize = new(0, 36) };
        OathUi.Button(button, primary, 17);
        var focus = PixelBox.Shared(Colors.Transparent, new Color("ffe29c"));
        button.AddThemeStyleboxOverride("focus", focus);
        button.Pressed += onPress;
        _focusRing.Add(button);
        return button;
    }

    private Button Switch(string key, string caption, bool enabled, Action<bool> apply)
    {
        Button button = null!;
        void Paint()
        {
            button.Text = enabled ? "켜짐" : "꺼짐";
            button.AddThemeColorOverride("font_color", new Color(enabled ? "8be5de" : "b8c5dd"));
        }
        button = ActionButton(key, "", () =>
        {
            enabled = !enabled;
            apply(enabled);
            Remember(key, enabled);
            Paint();
        });
        button.AccessibilityName = caption;
        Paint();
        return button;
    }

    private HBoxContainer Slider(string key, string caption, double value, Action<double> apply)
    {
        var row = new HBoxContainer();
        var percent = Caption($"{value:0}%", OathUi.Touch ? 19 : 16, "99e6e5");
        percent.HorizontalAlignment = HorizontalAlignment.Right;
        percent.CustomMinimumSize = new(52, 0);
        var slider = new HSlider
        {
            Name = key, AccessibilityName = caption, Step = 5, Value = value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(150, 36)
        };
        slider.ValueChanged += amount =>
        {
            percent.Text = $"{amount:0}%";
            apply(amount);
            Remember(key, amount);
        };
        row.AddChild(slider);
        row.AddChild(percent);
        _focusRing.Add(slider);
        return row;
    }

    private string LimitText => Limits[_limitIndex] == 0 ? "제한 없음" : $"{Limits[_limitIndex]} FPS";

    private void CycleLimit(int delta)
    {
        _limitIndex = (_limitIndex + Limits.Length + delta) % Limits.Length;
        Engine.MaxFps = Limits[_limitIndex];
        _limit.Text = LimitText;
        Remember("fps", Engine.MaxFps);
    }

    private void CyclePostQuality()
    {
        _postQuality = (PostProcessingQuality)(((int)_postQuality + 1) % 3);
        PostProcessingRig.Instance?.SetQuality(_postQuality);
        if (_postBtn is not null) _postBtn.Text = PostProcessingProfile.LabelFor(_postQuality);
        Remember("post_process", (int)_postQuality);
    }

    private static VBoxContainer Section(HBoxContainer columns, string heading, string icon)
    {
        var background = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        background.AddThemeStyleboxOverride("panel", CombatHudController.MakeRpgPanel(new Color("131d35"), new Color("354968"), 1, 18));
        columns.AddChild(background);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        background.AddChild(box);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(ItemArt.Picture(ItemArt.Icon(icon), 38));
        row.AddChild(Caption(heading, 19, "ffdb91"));
        box.AddChild(row);
        return box;
    }

    private void BuildPanel()
    {
        var shade = new ColorRect { Color = new Color("070917bf") };
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(shade);
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var panel = new PanelContainer();
        OathUi.Window(this, panel, new Vector2(1100, 626));
        panel.AddThemeStyleboxOverride("panel", OathUi.Frame(18));
        center.AddChild(panel);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        panel.AddChild(box);
        var head = new HBoxContainer();
        var title = Caption(IsTitle ? "환경 설정" : "일시 정지", 26, "ffdf9e");
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(Caption(_platform.HeaderHint, OathUi.Touch ? 19 : 16, "cfc9ef"));
        box.AddChild(head);
        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 16);
        box.AddChild(columns);
        var settings = Section(columns, "화면 · 소리 · 전투 연출", "ancient_nameless_resonance");
        void Setting(string label, Control control)
        {
            var row = new HBoxContainer();
            var name = Caption(label, OathUi.Touch ? 21 : 17);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(name);
            control.CustomMinimumSize = OathUi.Touch ? new Vector2(252, 52) : new Vector2(230, 38);
            row.AddChild(control);
            settings.AddChild(row);
        }

        if (_platform.ShowDisplayModeToggle)
        {
            _screen = ActionButton("Screen", _fullscreen ? "전체 화면" : "창 모드", ToggleScreen);
            Setting("화면 모드   F11", _screen);
        }
        _limit = ActionButton("Fps", LimitText, () => CycleLimit(1));
        Setting("최대 프레임", _limit);
        if (_platform.ShowVsyncToggle)
            Setting("수직 동기화", Switch("vsync", "수직 동기화", DisplayServer.WindowGetVsyncMode() != DisplayServer.VSyncMode.Disabled, SetVsync));
        _postBtn = ActionButton("PostProcess", PostProcessingProfile.LabelFor(_postQuality), CyclePostQuality);
        Setting("후처리 품질", _postBtn);
        settings.AddChild(new HSeparator());
        Setting("전체 음량", Slider("volume", "전체 음량", Percent("volume", 100), SetVolume));
        Setting("음소거", Switch("mute", "음소거", AudioManager.Instance!.Muted, on => AudioManager.Instance.SetMuted(on)));
        settings.AddChild(new HSeparator());
        var access = AccessibilitySettings.Instance!;
        Setting("화면 흔들림", Slider("shake", "화면 흔들림", access.ScreenShakeScale * 100,
            v => access.Apply(v / 100, access.FlashIntensityScale, access.HitstopEnabled)));
        Setting("피격 섬광", Slider("flash", "피격 섬광", access.FlashIntensityScale * 100,
            v => access.Apply(access.ScreenShakeScale, v / 100, access.HitstopEnabled)));
        Setting("타격 순간 멈춤", Switch("hitstop", "타격 순간 멈춤", access.HitstopEnabled,
            on => access.Apply(access.ScreenShakeScale, access.FlashIntensityScale, on)));

        var keys = Section(columns, _platform.ControlsSectionTitle, "book");
        void Bind(string command, string description)
        {
            var line = new HBoxContainer();
            var key = Caption(command, OathUi.Touch ? 20 : 17, "c9afff");
            key.CustomMinimumSize = new(OathUi.Touch ? 196 : 222, OathUi.Touch ? 46 : 24);
            line.AddChild(key);
            line.AddChild(Caption(description, OathUi.Touch ? 19 : 16));
            keys.AddChild(line);
        }
        if (_platform.ShowKeyboardHints)
        {
            Bind("W A S D  /  방향키", "이동");
            Bind("J  /  왼쪽 클릭", "연속 공격");
            Bind("Space  /  오른쪽 클릭", "회피");
            Bind("Q E R F  /  1 2 3 4", "기술 사용 · 아래 아이콘 클릭도 가능");
            Bind("V     C     T", "각성 · HP 물약 · 교감");
            Bind("G", "대화 · 조사 · 이동");
            keys.AddChild(new HSeparator());
            Bind("B 또는 I     O     L", "가방 · 상점 · 유물");
            Bind("K     N     U", "전직 · 기억 · 도전");
            Bind("M     Tab     H", "지도 · 미니맵 · 마을 귀환");
            Bind("Enter     P", "채팅 · MMO");
            Bind("Esc  /  F1", "일시 정지 · 설정");
            Bind("F11  /  Alt + Enter", "전체 화면 전환");
        }
        else
        {
            Bind("좌측 가상 스틱", "이동 및 방향 전환");
            Bind("우측 공격 · 회피", "연속 공격 · 저스트 회피");
            Bind("우측 기술 4종", "전직 메뉴에서 연계 확인");
            Bind("각성 · 물약", "각성 폭주 · HP 회복");
            keys.AddChild(new HSeparator());
            Bind("오른쪽 위 메뉴", "가방 · 전직 · 지도 · 교감");
            Bind("인물 터치", "표정과 반응 보기");
            Bind("대화창 터치", "대사 넘기기 · 선택지");
            if (!IsTitle)
            {
                _performance = ActionButton("Performance", "성능 표시 켜기", () => PerformanceRequested?.Invoke());
                _performance.CustomMinimumSize = new(0, 52);
                keys.AddChild(_performance);
            }
        }

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 12);
        _note = Caption(_platform.StorageNote, OathUi.Touch ? 19 : 16, "c8c7e3");
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _note.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        footer.AddChild(_note);
        if (!IsTitle)
        {
            bool campaign = GameState.Instance?.RunMode == GameRunMode.StoryCampaign;
            var leave = ActionButton("ReturnToTitle", campaign ? "저장 후 시작 화면으로" : "수련 종료", ReturnToTitle);
            leave.CustomMinimumSize = OathUi.Touch ? new(280, 60) : new(240, 48);
            footer.AddChild(leave);
        }
        _resume = ActionButton("Resume", (IsTitle ? "닫기" : "계속하기") + (OathUi.Touch ? "" : "   Esc"), Close, true);
        _resume.CustomMinimumSize = new(184, OathUi.Touch ? 60 : 48);
        footer.AddChild(_resume);
        box.AddChild(footer);
    }
}
