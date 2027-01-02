using Godot;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// 좌측 하단 MMORPG 채팅창 ([Enter]로 입력 열기/전송, 슬래시 명령어 /who, /ch, /help 지원).
/// 비활성 시 마우스 클릭을 통과시키며 자동 주행 테스트 버튼 탐색을 방해하지 않는다.
/// </summary>
public partial class MmoChatBox : Control
{
    public event Action<string>? LocalChatSent;
    public event Action<bool>? TypingChanged;

    private RichTextLabel _log = null!;
    private PanelContainer _panel = null!;
    private LineEdit _input = null!;
    private Label _channelBadge = null!;
    private readonly List<string> _lines = [];
    public bool IsTyping => _input.Visible;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.BottomLeft);
        var inset = OathUi.Inset(this);
        OffsetLeft = 16 + inset.X;
        OffsetRight = OffsetLeft + (OathUi.Touch ? 500 : 380);
        OffsetTop = (OathUi.Touch ? -522 : -324) - inset.Y;
        OffsetBottom = OffsetTop + 206;

        var panel = _panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", OathUi.Frame(14));
        AddChild(panel);
        panel.Hide();
        bool touch = VirtualTouchControls.Enabled;
        string open = touch ? "채팅" : "채팅  Enter";
        string close = touch ? "접기" : "접기  Esc";
        var toggle = new Button { Text = open, Position = new Vector2(0, touch ? 448 : 258), Size = new Vector2(138, touch ? 56 : 48), FocusMode = FocusModeEnum.None };
        OathUi.Button(toggle);
        AddChild(toggle);
        toggle.Pressed += () =>
        {
            if (panel.Visible) { CloseInput(); panel.Hide(); }
            else OpenInput();
        };
        panel.VisibilityChanged += () => toggle.Text = panel.Visible ? close : open;

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 4);
        panel.AddChild(vbox);

        _channelBadge = new Label
        {
            Text = touch ? "✦ Ch.1 라일락 · 채팅" : "✦ Ch.1 라일락 · [Enter] 채팅 · [P] MMO 허브",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _channelBadge.AddThemeFontSizeOverride("font_size", touch ? 18 : 15);
        _channelBadge.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _channelBadge.AddThemeColorOverride("font_color", new Color("ffe478"));
        vbox.AddChild(_channelBadge);

        _log = new RichTextLabel
        {
            BbcodeEnabled = true,
            ScrollFollowing = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _log.AddThemeFontSizeOverride("normal_font_size", touch ? 19 : 16);
        vbox.AddChild(_log);

        _input = new LineEdit
        {
            Visible = false,
            PlaceholderText = touch ? "메시지 입력" : "채팅 입력 (/who, /ch 1~3, /help) · Enter 전송",
            CustomMinimumSize = new Vector2(0, touch ? 54 : 38),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _input.TextSubmitted += OnTextSubmitted;
        var composer = new HBoxContainer();
        vbox.AddChild(composer);
        composer.AddChild(_input);
        if (touch)
        {
            var send = new Button { Text = "전송", CustomMinimumSize = new(96, 56) };
            OathUi.Button(send, true);
            send.Pressed += () => OnTextSubmitted(_input.Text);
            composer.AddChild(send);
        }

        var net = MmoNetworkManager.Instance;
        if (net is not null)
        {
            net.ChatReceived += AppendMessage;
            net.ConnectionChanged += RefreshHeader;
            RefreshHeader();
            AppendMessage("시스템", "온라인 연결과 파티는 MMO 메뉴에서 관리해요.", new Color("ffe478"));
        }
    }

    public override void _ExitTree()
    {
        var net = MmoNetworkManager.Instance;
        if (net is not null)
        {
            net.ChatReceived -= AppendMessage;
            net.ConnectionChanged -= RefreshHeader;
        }
    }

    public void OpenInput()
    {
        _panel.Show();
        _input.Visible = true;
        _input.Text = "";
        _input.GrabFocus();
        TypingChanged?.Invoke(true);
    }

    public void CloseInput()
    {
        _input.ReleaseFocus();
        _input.Visible = false;
        _panel.Hide();
        TypingChanged?.Invoke(false);
    }

    public override void _Input(InputEvent @event)
    {
        if (!_input.Visible) return;
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            CloseInput();
            GetViewport().SetInputAsHandled();
        }
    }

    private void RefreshHeader()
    {
        var net = MmoNetworkManager.Instance;
        if (net is null) return;
        _channelBadge.Text = $"◆ {net.StatusText}  ·  {net.GetOnlineDisplayCount()}명";
    }

    private void OnTextSubmitted(string raw)
    {
        string text = raw.Trim();
        CloseInput();
        if (string.IsNullOrEmpty(text)) return;

        var net = MmoNetworkManager.Instance;
        if (net is null) return;

        if (text.StartsWith("/who", StringComparison.OrdinalIgnoreCase))
        {
            net.PushSystemChat($"[접속자] {net.StatusText} · 현재 {net.GetOnlineDisplayCount()}명 활동 중 · 파티원 {net.ActiveCompanionIds.Count}명");
            return;
        }
        if (text.StartsWith("/ch ", StringComparison.OrdinalIgnoreCase) && int.TryParse(text[4..].Trim(), out int ch))
        {
            net.SwitchChannel(ch);
            return;
        }
        if (text.StartsWith("/help", StringComparison.OrdinalIgnoreCase))
        {
            net.PushSystemChat("[명령어] /who (접속자), /ch 1~3 (채널 이동), [P] 파티·멀티·경매장·길드");
            return;
        }

        net.SendChat("전체", text);
        LocalChatSent?.Invoke(text);
    }

    private void AppendMessage(string channel, string text, Color color)
    {
        string hex = color.ToHtml(false);
        string safe = text.Replace("[", "［").Replace("]", "］");
        _lines.Add($"[color=#{hex}]{safe}[/color]");
        if (_lines.Count > 24) _lines.RemoveAt(0);
        _log.Text = string.Join("\n", _lines);
    }
}
