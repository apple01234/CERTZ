using Godot;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// 언더테일 감성 기억 수첩 & 오르골 주크박스 오버레이 ([N] 키).
/// - 여정 진행도(방문 구역, 보스, 화해 수, 기억의 별/메아리 꽃 수집)와
///   5곡의 감성 사운드트랙 실시간 재생·미리듣기를 제공한다.
/// </summary>
public partial class MemoryJournalOverlay : Control
{
    public event Action? RestoreRoomBgmRequested;

    private Label _statsLabel = null!;
    private Label _nowPlayingLabel = null!;
    private string _activeTrackTitle = "현재 구역 배경음";

    public static int SparedCount { get; set; }
    public static HashSet<string> DiscoveredStars { get; } = [];
    public static HashSet<string> HeardFlowers { get; } = [];

    private static readonly (string Title, string Subtitle, string Path)[] Tracks =
    [
        ("Once Upon a Lilac (라일락의 기억)", "타이틀 · 오르골 & 펠트 피아노", "res://assets/audio/bgm_ut_title.ogg"),
        ("Home of the Pendant (따뜻한 등불 아래)", "마을 · 어쿠스틱 하프 & 멜로디", "res://assets/audio/bgm_ut_village.ogg"),
        ("Echoes of the Lilac Meadow (초원의 메아리)", "필드/유적 · 칩튠 & 아르페지오", "res://assets/audio/bgm_ut_ruins.ogg"),
        ("Starlight Corridor (별빛이 흐르는 회랑)", "설원/성채/은하 · 첼레스타 & 패드", "res://assets/audio/bgm_ut_waterfall.ogg"),
        ("Determination of the Blade (결의의 검명)", "보스전 · 결의의 라이트모티프", "res://assets/audio/bgm_ut_boss.ogg"),
    ];

    public override void _Ready()
    {
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var backdrop = new ColorRect
        {
            Color = new Color(0.01f, 0.01f, 0.03f, 0.72f),
        };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.025f, 0.025f, 0.045f, 0.98f),
            BorderColor = new Color(0.97f, 0.97f, 1.0f, 1.0f),
        };
        panelStyle.SetBorderWidthAll(4);
        panelStyle.SetCornerRadiusAll(2);
        panelStyle.ContentMarginLeft = 24;
        panelStyle.ContentMarginRight = 24;
        panelStyle.ContentMarginTop = 20;
        panelStyle.ContentMarginBottom = 20;

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(720, 510) };
        panel.AddThemeStyleboxOverride("panel", panelStyle);
        center.AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 12);
        panel.AddChild(root);

        var headerRow = new HBoxContainer();
        var title = new Label
        {
            Text = "✦  기억 수첩 & 오르골 주크박스",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        title.AddThemeColorOverride("font_color", new Color("ffe478"));
        headerRow.AddChild(title);

        var closeBtn = MakeButton("닫기 [Esc / N]", Close);
        closeBtn.CustomMinimumSize = new Vector2(148, 40);
        headerRow.AddChild(closeBtn);
        root.AddChild(headerRow);

        _statsLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _statsLabel.AddThemeFontSizeOverride("font_size", 17);
        _statsLabel.AddThemeColorOverride("font_color", new Color("edf0ff"));
        root.AddChild(_statsLabel);

        var jukeHeader = new Label { Text = "♪  오르골 주크박스 (라이트모티프 OST)" };
        jukeHeader.AddThemeFontSizeOverride("font_size", 19);
        jukeHeader.AddThemeColorOverride("font_color", new Color("9ee4ff"));
        root.AddChild(jukeHeader);

        _nowPlayingLabel = new Label { Text = "재생 중: 현재 구역 배경음" };
        _nowPlayingLabel.AddThemeFontSizeOverride("font_size", 15);
        _nowPlayingLabel.AddThemeColorOverride("font_color", new Color("ffe6a8"));
        root.AddChild(_nowPlayingLabel);

        var trackBox = new VBoxContainer();
        trackBox.AddThemeConstantOverride("separation", 6);
        foreach (var (tTitle, tSub, tPath) in Tracks)
        {
            string capturedTitle = tTitle;
            string capturedPath = tPath;
            var btn = MakeButton($"♥  {tTitle}   —   {tSub}", () =>
            {
                _activeTrackTitle = capturedTitle;
                _nowPlayingLabel.Text = $"재생 중: {capturedTitle}";
                AudioManager.Instance?.PlayBgm(capturedPath, -7f, 0.5f);
            });
            btn.Alignment = HorizontalAlignment.Left;
            trackBox.AddChild(btn);
        }
        var restoreBtn = MakeButton("↺  현재 구역 배경음으로 되돌리기", () =>
        {
            _activeTrackTitle = "현재 구역 배경음";
            _nowPlayingLabel.Text = "재생 중: 현재 구역 배경음";
            RestoreRoomBgmRequested?.Invoke();
        });
        restoreBtn.Alignment = HorizontalAlignment.Left;
        trackBox.AddChild(restoreBtn);
        root.AddChild(trackBox);

        var controls = new Label
        {
            Text = "* 단축키: WASD 이동 · J 공격 · Space 회피 · F 교감/화해 · G 상호작용/포털 · Tab 미니맵 · M 이동 · K 전직 · B 정비 · C 물약 · H 마을",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        controls.AddThemeFontSizeOverride("font_size", 14);
        controls.AddThemeColorOverride("font_color", new Color("b8bfd8"));
        root.AddChild(controls);
    }

    public void Open()
    {
        RefreshStats();
        Visible = true;
        GetTree().Paused = true;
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
            && (key.Keycode == Key.Escape || key.Keycode == Key.N))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void RefreshStats()
    {
        var gs = GameState.Instance;
        int visited = gs?.Progression.VisitedStages.Count ?? 0;
        int bosses = gs?.Progression.DefeatedBossKeys.Count ?? 0;
        int relics = SaveManager.Instance?.CurrentSave.UnlockedRelicIds.Count ?? 0;
        int level = gs?.Progression.Level ?? 1;
        int gold = gs?.Progression.Gold ?? 0;

        _statsLabel.Text =
            $"* 레벨 Lv.{level}  ·  소지금 {gold} G  ·  방문 구역 {visited}/116  ·  격퇴 보스 {bosses}/14\n" +
            $"* ♥ 화해한 존재: {SparedCount}  ·  ✦ 기억의 별: {DiscoveredStars.Count}곳  ·  ✿ 메아리 꽃: {HeardFlowers.Count}송이  ·  유물: {relics}종";
        _nowPlayingLabel.Text = $"재생 중: {_activeTrackTitle}";
    }

    private static Button MakeButton(string text, Action onPressed)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 38),
        };
        StyleBoxFlat Box(Color bg, Color border)
        {
            var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            sb.SetBorderWidthAll(2);
            sb.SetCornerRadiusAll(2);
            sb.ContentMarginLeft = 12;
            sb.ContentMarginRight = 12;
            return sb;
        }
        btn.AddThemeStyleboxOverride("normal", Box(new Color("0a0a14"), new Color("c8cce0")));
        btn.AddThemeStyleboxOverride("hover", Box(new Color("19162b"), new Color("ffe478")));
        btn.AddThemeStyleboxOverride("focus", Box(new Color("1c182f"), new Color("ffe478")));
        btn.AddThemeColorOverride("font_color", new Color("f4f6ff"));
        btn.AddThemeColorOverride("font_hover_color", new Color("ffe478"));
        btn.AddThemeFontSizeOverride("font_size", 15);
        btn.Pressed += onPressed;
        return btn;
    }
}
