using Godot;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// CERTZ main 브랜치 호환 MMORPG 소셜·서버·파티·거래소·랭킹 허브 ([P] 키).
/// - main 브랜치 서버(https://sertz.vercel.app 또는 로컬 server.js)와
///   Socket.IO 실시간 접속 + /api/chat·/api/party·/api/market·/api/rank API를 직접 연동한다.
/// </summary>
public partial class MmoSocialOverlay : Control
{
    public event Action? ProgressionBoosted;

    private VBoxContainer _contentBox = null!;
    private Label _statusLabel = null!;

    public override void _Ready()
    {
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var dim = new ColorRect { Color = new Color(0.01f, 0.01f, 0.03f, 0.74f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.025f, 0.028f, 0.055f, 0.98f),
            BorderColor = new Color(0.95f, 0.95f, 1.0f, 1.0f),
        };
        style.SetBorderWidthAll(4);
        style.SetCornerRadiusAll(2);
        style.ContentMarginLeft = 22;
        style.ContentMarginRight = 22;
        style.ContentMarginTop = 18;
        style.ContentMarginBottom = 18;

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(780, 560) };
        panel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        panel.AddChild(root);

        var top = new HBoxContainer();
        var title = new Label { Text = "✦  SERTZ MMORPG (main 서버 연동 허브)", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", new Color("ffe478"));
        top.AddChild(title);
        top.AddChild(MakeBtn("닫기 [Esc / P]", Close, 140));
        root.AddChild(top);

        _statusLabel = new Label();
        _statusLabel.AddThemeFontSizeOverride("font_size", 14);
        _statusLabel.AddThemeColorOverride("font_color", new Color("9ee4ff"));
        root.AddChild(_statusLabel);

        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 8);
        tabs.AddChild(MakeBtn("1. main 서버·멀티", () => ShowTab(0), 175));
        tabs.AddChild(MakeBtn("2. 파티 (코드·동료)", () => ShowTab(1), 175));
        tabs.AddChild(MakeBtn("3. 거래소 (/api/market)", () => ShowTab(2), 185));
        tabs.AddChild(MakeBtn("4. 랭킹 (/api/rank)", () => ShowTab(3), 175));
        root.AddChild(tabs);

        _contentBox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _contentBox.AddThemeConstantOverride("separation", 8);
        root.AddChild(_contentBox);
    }

    public void Open(int tab = 0)
    {
        Visible = true;
        GetTree().Paused = true;
        ShowTab(tab);
    }

    public void Close()
    {
        if (!Visible) return;
        Visible = false;
        GetTree().Paused = false;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;
        if (@event is InputEventKey { Pressed: true, Echo: false } key
            && (key.Keycode == Key.Escape || key.Keycode == Key.P))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void ShowTab(int tab)
    {
        foreach (Node c in _contentBox.GetChildren()) c.QueueFree();

        var net = MmoNetworkManager.Instance!;
        var gs = GameState.Instance;
        int gold = gs?.Progression.Gold ?? 0;
        string partyTag = string.IsNullOrEmpty(net.ActivePartyCode) ? "없음" : net.ActivePartyCode;
        _statusLabel.Text = $"서버: {net.ApiBaseUrl} · {net.StatusText} · 파티코드 [{partyTag}] · 소지금 {gold} G";

        if (tab == 0) BuildServerTab(net);
        else if (tab == 1) BuildPartyTab(net);
        else if (tab == 2) BuildMarketTab(net);
        else BuildRankGuildTab(net);
    }

    private void BuildServerTab(MmoNetworkManager net)
    {
        AddInfo("main 브랜치 웹/APK 게임 서버(server.js Socket.IO + REST API)와 직접 연동합니다.");

        var urlRow = new HBoxContainer();
        urlRow.AddThemeConstantOverride("separation", 8);
        var urlEdit = new LineEdit { Text = net.ApiBaseUrl, CustomMinimumSize = new Vector2(360, 40), PlaceholderText = "https://sertz.vercel.app 또는 http://localhost:3000" };
        urlRow.AddChild(urlEdit);
        urlRow.AddChild(MakeBtn("소켓+API 접속", () => { net.ConnectMainSocket(urlEdit.Text); ShowTab(0); }, 155));
        urlRow.AddChild(MakeBtn("채팅 동기화", () => { net.SetServerUrl(urlEdit.Text); _ = net.PollRestChatAsync(); }, 135));
        _contentBox.AddChild(urlRow);

        AddInfo("로컬 LAN 직접 멀티플레이 (ENet · 포트 24560):");
        var lanRow = new HBoxContainer();
        lanRow.AddThemeConstantOverride("separation", 8);
        var ipEdit = new LineEdit { Text = "127.0.0.1", CustomMinimumSize = new Vector2(200, 40), PlaceholderText = "LAN IP" };
        lanRow.AddChild(ipEdit);
        lanRow.AddChild(MakeBtn("LAN 방 열기", () => { net.HostServer(); ShowTab(0); }, 140));
        lanRow.AddChild(MakeBtn("LAN 접속", () => { net.JoinServer(ipEdit.Text); ShowTab(0); }, 130));
        if (net.IsOnline)
        {
            lanRow.AddChild(MakeBtn("연결 종료", () => { net.Disconnect(); ShowTab(0); }, 120));
        }
        _contentBox.AddChild(lanRow);
    }

    private void BuildPartyTab(MmoNetworkManager net)
    {
        AddInfo("main 서버 온라인 파티(/api/party 4자리 코드) 또는 필드 동행 AI 파티원을 관리합니다.");

        var pRow = new HBoxContainer();
        pRow.AddThemeConstantOverride("separation", 8);
        var codeEdit = new LineEdit { Text = net.ActivePartyCode, CustomMinimumSize = new Vector2(150, 40), PlaceholderText = "파티 코드 4자리" };
        var resultLabel = new Label { Text = "" };
        resultLabel.AddThemeFontSizeOverride("font_size", 14);
        resultLabel.AddThemeColorOverride("font_color", new Color("ffe478"));

        pRow.AddChild(MakeBtn("온라인 파티 생성", async () => { resultLabel.Text = await net.CreateOrJoinRestPartyAsync("create"); }, 165));
        pRow.AddChild(codeEdit);
        pRow.AddChild(MakeBtn("코드 참가", async () => { resultLabel.Text = await net.CreateOrJoinRestPartyAsync("join", codeEdit.Text); }, 120));
        pRow.AddChild(MakeBtn("파티 탈퇴", async () => { resultLabel.Text = await net.CreateOrJoinRestPartyAsync("leave"); }, 120));
        _contentBox.AddChild(pRow);
        _contentBox.AddChild(resultLabel);

        AddInfo("솔로/오프라인 지원 동료 (필드에서 함께 전투·힐):");
        foreach (var comp in MmoNetworkManager.AllCompanions)
        {
            bool active = net.ActiveCompanionIds.Contains(comp.Id);
            string id = comp.Id;
            string label = active
                ? $"♥ [동행 중] {comp.Name} ({comp.Role}) — 클릭해 해제"
                : $"+ [영입] {comp.Name} ({comp.Role}) — \"{comp.Greeting}\"";
            var btn = MakeBtn(label, () => { net.ToggleCompanion(id); ShowTab(1); }, 700);
            btn.Alignment = HorizontalAlignment.Left;
            _contentBox.AddChild(btn);
        }
    }

    private void BuildMarketTab(MmoNetworkManager net)
    {
        var gs = GameState.Instance;
        AddInfo($"실시간 거래소({net.ApiBaseUrl}/api/market) 조회 및 모험가 보급품 구매:");

        var liveLabel = new Label { Text = "서버 거래소 매물을 불러오는 중...", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        liveLabel.AddThemeFontSizeOverride("font_size", 14);
        liveLabel.AddThemeColorOverride("font_color", new Color("b8f0ff"));
        _contentBox.AddChild(liveLabel);
        _ = LoadMarketAsync(net, liveLabel);

        (string Name, string Desc, int Price, long Exp, int Potions)[] supplies =
        [
            ("고대 경험치의 서", "즉시 EXP +180 획득", 140, 180, 0),
            ("상급 회복 물약 묶음", "HP 물약 +3개 보충", 100, 0, 3),
        ];
        foreach (var item in supplies)
        {
            var captured = item;
            var btn = MakeBtn($"♦ {item.Name} ({item.Price} G) — {item.Desc}", () =>
            {
                if (gs?.Catalog is null || !gs.Progression.TryPurchaseSupply(gs.Catalog, captured.Price, captured.Exp, captured.Potions))
                {
                    net.PushSystemChat($"[거래소] 골드 부족 (필요 {captured.Price} G)");
                    return;
                }
                gs.SaveCampaignProgress();
                gs.NotifyProgressionChanged();
                ProgressionBoosted?.Invoke();
                AudioManager.Instance?.PlaySaveStarChime();
                net.PushChat("월드", $"[거래소] '{captured.Name}' 구매 완료!", new Color("ffe478"));
                ShowTab(2);
            }, 700);
            btn.Alignment = HorizontalAlignment.Left;
            _contentBox.AddChild(btn);
        }
    }

    private static async Task LoadMarketAsync(MmoNetworkManager net, Label target)
    {
        var items = await net.FetchServerMarketAsync();
        Callable.From(() =>
        {
            if (!IsInstanceValid(target)) return;
            target.Text = items.Count == 0
                ? "* 현재 온라인 거래소 매물이 없거나 오프라인 상태입니다."
                : "✦ main 서버 실시간 거래소 매물:\n" + string.Join("\n", items.Select(i => $"  · {i.ItemName} — {i.Price} G (판매자: {i.Seller})"));
        }).CallDeferred();
    }

    private void BuildRankGuildTab(MmoNetworkManager net)
    {
        AddInfo("길드 태그 선택:");
        var gRow = new HBoxContainer();
        gRow.AddThemeConstantOverride("separation", 8);
        foreach (string g in MmoNetworkManager.GuildOptions)
        {
            string captured = g;
            gRow.AddChild(MakeBtn($"<{g}>{(net.GuildName == g ? " ✓" : "")}", () => { net.SetGuild(captured); ShowTab(3); }, 215));
        }
        _contentBox.AddChild(gRow);

        var rankLabel = new Label { Text = "main 서버 랭킹(/api/rank)을 불러오는 중...", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        rankLabel.AddThemeFontSizeOverride("font_size", 15);
        rankLabel.AddThemeColorOverride("font_color", new Color("fff1c8"));
        _contentBox.AddChild(rankLabel);
        _ = LoadRankingAsync(net, rankLabel);
    }

    private static async Task LoadRankingAsync(MmoNetworkManager net, Label target)
    {
        var list = await net.FetchServerRankingAsync();
        Callable.From(() =>
        {
            if (!IsInstanceValid(target)) return;
            if (list.Count == 0)
            {
                int myLv = GameState.Instance?.Progression.Level ?? 1;
                target.Text = $"* 오프라인 랭킹 스냅샷 — <{net.GuildName}> Lv.{myLv} {net.Nickname} (나)";
                return;
            }
            target.Text = "✦ main 서버 실시간 랭킹:\n" + string.Join("\n",
                list.Select(r => $"  {r.Rank}위  Lv.{r.Level}  {r.Name}  ({r.Job})  ·  환생 {r.Rebirths}회"));
        }).CallDeferred();
    }

    private void AddInfo(string text)
    {
        var lbl = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        lbl.AddThemeFontSizeOverride("font_size", 15);
        lbl.AddThemeColorOverride("font_color", new Color("e8ecff"));
        _contentBox.AddChild(lbl);
    }

    private static Button MakeBtn(string text, Action onPressed, int minW)
    {
        var btn = new Button { Text = text, CustomMinimumSize = new Vector2(minW, 38) };
        StyleBoxFlat Box(Color bg, Color border)
        {
            var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            sb.SetBorderWidthAll(2);
            sb.SetCornerRadiusAll(2);
            sb.ContentMarginLeft = 10;
            sb.ContentMarginRight = 10;
            return sb;
        }
        btn.AddThemeStyleboxOverride("normal", Box(new Color("0b0c18"), new Color("c4cae0")));
        btn.AddThemeStyleboxOverride("hover", Box(new Color("1b1a30"), new Color("ffe478")));
        btn.AddThemeStyleboxOverride("focus", Box(new Color("1f1d36"), new Color("ffe478")));
        btn.AddThemeColorOverride("font_color", new Color("f4f6ff"));
        btn.AddThemeColorOverride("font_hover_color", new Color("ffe478"));
        btn.AddThemeFontSizeOverride("font_size", 14);
        btn.Pressed += onPressed;
        return btn;
    }
}
