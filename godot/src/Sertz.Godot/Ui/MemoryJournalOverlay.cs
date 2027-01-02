using Godot;
using Sertz.Core.Narrative;
using Sertz.Core.World;
using Sertz.Godot.Autoload;
using Sertz.Godot.World;

namespace Sertz.Godot.Ui;

/// <summary>
/// 모험 일지 & 사운드트랙 주크박스 오버레이 ([N] 키).
/// - 여정 진행도(방문 구역, 보스, 화해 수, 기억의 별/메아리 꽃 수집)와
///   5곡의 감성 사운드트랙 실시간 재생·미리듣기를 제공한다.
/// </summary>
public partial class MemoryJournalOverlay : Control
{
    public event Action? RestoreRoomBgmRequested;

    private Label _statsLabel = null!;
    private Label _nowPlayingLabel = null!;
    private string _activeTrackTitle = "현재 구역 배경음";
    private StoryWorld? _room;
    private Label _location = null!;
    private Button _findFlower = null!, _findStar = null!, _echoTab = null!, _musicTab = null!;
    private VBoxContainer _music = null!, _entries = null!;
    private ScrollContainer _scroll = null!;
    private HBoxContainer _pages = null!;
    private VBoxContainer _reading = null!;
    private Label _entryTitle = null!, _entryText = null!;
    private Button? _activeEntry;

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

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer();
        OathUi.Window(this, panel, new(1120, 650));
        panel.AddThemeStyleboxOverride("panel", OathUi.Frame(20));
        center.AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        panel.AddChild(root);

        var headerRow = new HBoxContainer();
        var title = new Label
        {
            Text = "모험 일지",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        title.AddThemeColorOverride("font_color", new Color("ffe478"));
        headerRow.AddChild(title);

        headerRow.AddChild(_echoTab = MakeButton("꽃 다시 읽기", () => ShowMusic(false)));
        headerRow.AddChild(_musicTab = MakeButton("오르골", () => ShowMusic(true)));
        var closeBtn = MakeButton(VirtualTouchControls.Enabled ? "닫기" : "닫기 [Esc / N]", Close);
        closeBtn.CustomMinimumSize = new Vector2(154, OathUi.Touch ? 62 : 46);
        headerRow.AddThemeConstantOverride("separation", 10);
        headerRow.AddChild(closeBtn);
        root.AddChild(headerRow);

        _statsLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _statsLabel.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 20 : 17);
        _statsLabel.AddThemeColorOverride("font_color", new Color("edf0ff"));
        root.AddChild(_statsLabel);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 10);
        _location = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _location.AddThemeColorOverride("font_color", new Color("ffe4a3"));
        _location.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 21 : 18);
        actions.AddChild(_location);
        actions.AddChild(_findFlower = MakeButton("메아리 꽃 찾기", () => GuideTo(_room?.MemoryFlowerPos)));
        actions.AddChild(_findStar = MakeButton("기억의 별 찾기", () => GuideTo(_room?.SaveStarPos)));
        root.AddChild(actions);

        _pages = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _pages.AddThemeConstantOverride("separation", 20);
        root.AddChild(_pages);
        _scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = OathUi.Touch ? SizeFlags.ExpandFill : SizeFlags.Fill,
            CustomMinimumSize = new(394, 0), FollowFocus = true,
        };
        _entries = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _entries.AddThemeConstantOverride("separation", 14);
        _scroll.AddChild(_entries);
        _pages.AddChild(_scroll);
        _reading = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _pages.AddChild(_reading);
        var frame = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        frame.AddThemeStyleboxOverride("panel", CombatHudController.MakeRpgPanel(new Color("1a1d3a"), OathUi.Edge, 2, 28));
        _reading.AddChild(frame);
        var prose = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        prose.AddThemeConstantOverride("separation", 18);
        frame.AddChild(prose);
        _entryTitle = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        OathUi.Text(_entryTitle, OathUi.Touch ? 27 : 23, OathUi.Gold);
        prose.AddChild(_entryTitle);
        prose.AddChild(new HSeparator());
        _entryText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        OathUi.Text(_entryText, OathUi.Touch ? 24 : 20, new Color("efeaff"));
        _entryText.AddThemeConstantOverride("line_spacing", 9);
        prose.AddChild(_entryText);
        if (OathUi.Touch) _reading.AddChild(MakeButton("목록으로", BackToList));
        _music = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _music.AddThemeConstantOverride("separation", 8);
        root.AddChild(_music);
        var jukeHeader = new Label { Text = "오르골 · 모험의 선율" };
        jukeHeader.AddThemeFontSizeOverride("font_size", 19);
        jukeHeader.AddThemeColorOverride("font_color", new Color("9ee4ff"));
        _music.AddChild(jukeHeader);

        _nowPlayingLabel = new Label { Text = "재생 중: 현재 구역 배경음" };
        _nowPlayingLabel.AddThemeFontSizeOverride("font_size", 15);
        _nowPlayingLabel.AddThemeColorOverride("font_color", new Color("ffe6a8"));
        _music.AddChild(_nowPlayingLabel);

        var trackBox = new GridContainer { Columns = 2 };
        trackBox.AddThemeConstantOverride("h_separation", 10);
        trackBox.AddThemeConstantOverride("v_separation", 10);
        foreach (var (tTitle, tSub, tPath) in Tracks)
        {
            string capturedTitle = tTitle;
            string capturedPath = tPath;
            var btn = MakeButton($"▶  {tTitle}\n    {tSub}", () =>
            {
                _activeTrackTitle = capturedTitle;
                _nowPlayingLabel.Text = $"재생 중: {capturedTitle}";
                AudioManager.Instance?.PlayBgm(capturedPath, -7f, 0.5f);
            });
            btn.Alignment = HorizontalAlignment.Left;
            btn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            btn.CustomMinimumSize = new(0, OathUi.Touch ? 84 : 70);
            btn.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            trackBox.AddChild(btn);
        }
        var restoreBtn = MakeButton("현재 구역 배경음으로 되돌리기", () =>
        {
            _activeTrackTitle = "현재 구역 배경음";
            _nowPlayingLabel.Text = "재생 중: 현재 구역 배경음";
            RestoreRoomBgmRequested?.Invoke();
        });
        restoreBtn.Alignment = HorizontalAlignment.Left;
        trackBox.AddChild(restoreBtn);
        _music.AddChild(trackBox);

        var controls = new Label
        {
            Text = VirtualTouchControls.Enabled
                ? "기술 위의 +는 얻는 검기, −는 쓰는 검기예요. 전직 메뉴에서 직업별 연계를 확인하세요."
                : "WASD 이동 · J 공격 · Space 회피 · T 교감 · G 상호작용\nQ E R F 기술 · V 각성 · 아이콘 클릭도 가능 · +는 검기 회복, −는 소모\nTab 미니맵 · M 지도 · K 전직 · B 가방 · C 물약 · H 마을",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        controls.AddThemeFontSizeOverride("font_size", 14);
        controls.AddThemeColorOverride("font_color", new Color("b8bfd8"));
        root.AddChild(controls);
    }

    private void GuideTo(Vector2? pos)
    {
        if (_room is null || pos is null) return;
        _room.TrackedLandmark = _room.TrackedLandmark == pos ? null : pos;
        Close();
    }

    private void ShowMusic(bool music)
    {
        _music.Visible = music;
        _pages.Visible = !music;
        OathUi.Button(_echoTab, !music);
        OathUi.Button(_musicTab, music);
    }

    public void Open(StoryWorld? room)
    {
        _room = room;
        _findFlower.Visible = room?.MemoryFlowerPos != null;
        _findStar.Visible = room?.SaveStarPos != null;
        _findFlower.Text = room?.TrackedLandmark == room?.MemoryFlowerPos ? "꽃 안내 해제" : "메아리 꽃 찾기";
        _findStar.Text = room?.TrackedLandmark == room?.SaveStarPos ? "별 안내 해제" : "기억의 별 찾기";
        RefreshStats();
        ShowMusic(false);
        RefreshEntries();
        Visible = true;
        GetTree().Paused = true;
        if (!OathUi.Touch) _echoTab.GrabFocus();
    }

    private void BackToList()
    {
        _scroll.Show();
        _reading.Hide();
        _activeEntry?.GrabFocus();
    }

    private void RefreshEntries()
    {
        foreach (Control old in _entries.GetChildren()) { old.Hide(); old.QueueFree(); }
        _activeEntry = null;
        _scroll.ScrollVertical = 0;
        if (GameState.Instance is not { Catalog: { } catalog } gs) return;
        var current = catalog.FindStage(gs.Progression.CurrentStageId);
        _location.Text = _room != null && current != null ? $"현재 구역   {current.Name}" : "본편에서 꽃과 별을 찾을 수 있어요.";

        bool empty = gs.HeardFlowers.Count == 0;
        _reading.Visible = !OathUi.Touch || empty;
        _scroll.Visible = !empty;
        if (OathUi.Touch) _reading.GetChild<Button>(1).Visible = !empty;
        if (empty)
        {
            _entryTitle.Text = "아직 듣지 못한 꽃의 이야기";
            _entryText.Text = "구역마다 한 송이씩 피어 있어요. ‘메아리 꽃 찾기’를 누르고 표지를 따라가세요.\n꽃 앞에서 한 번 들은 이야기는 여기서 다시 읽을 수 있어요.";
            return;
        }
        foreach (var stage in catalog.Document.Stages.Where(s => gs.HeardFlowers.Contains(s.Id)).OrderByDescending(s => s == current))
        {
            var entry = new Button { Text = StoryProgressionEngine.FormatStageBadge(stage), CustomMinimumSize = new(0, OathUi.Touch ? 70 : 56),
                Alignment = HorizontalAlignment.Left, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            OathUi.Button(entry);
            _entries.AddChild(entry);
            void Read()
            {
                if (_activeEntry != null) OathUi.Button(_activeEntry);
                _activeEntry = entry;
                OathUi.Button(entry, true);
                _entryTitle.Text = entry.Text;
                _entryText.Text = MemoryEchoes.Text(stage, gs.Progression.StoryChoices.GetValueOrDefault("haruWho"));
                if (OathUi.Touch) { _scroll.Hide(); _reading.Show(); }
            }
            entry.Pressed += Read;
            if (!OathUi.Touch) { entry.FocusEntered += Read; if (_activeEntry == null) Read(); }
        }
    }

    public void Close()
    {
        if (!Visible) return;
        _room = null;
        Visible = false;
        GetTree().Paused = false;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;
        if (@event is InputEventKey { Pressed: true, Echo: false } key
            && (key.Keycode == Key.Escape || key.Keycode == Key.N))
        {
            Back();
            GetViewport().SetInputAsHandled();
        }
    }

    internal void Back()
    {
        if (OathUi.Touch && _pages.Visible && _reading.Visible && _activeEntry != null) BackToList();
        else Close();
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
            $"Lv.{level}   ·   {gold:N0} G   ·   방문 구역 {visited}/116   ·   격퇴 보스 {bosses}/14   ·   유물 {relics}종\n" +
            $"메아리 꽃 {gs?.HeardFlowers.Count ?? 0}/116   ·   기억의 별 {gs?.DiscoveredStars.Count ?? 0}곳   ·   화해한 존재 {gs?.SparedCount ?? 0}";
        _nowPlayingLabel.Text = $"재생 중: {_activeTrackTitle}";
    }

    private static Button MakeButton(string text, Action onPressed)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 44),
        };
        OathUi.Button(btn);
        btn.Pressed += onPressed;
        return btn;
    }
}
