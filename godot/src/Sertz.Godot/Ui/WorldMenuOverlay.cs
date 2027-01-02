using Godot;
using Sertz.Core.Combat;
using Sertz.Core.Narrative;
using Sertz.Core.Progression;
using Sertz.Core.Relics;
using Sertz.Core.World;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;

namespace Sertz.Godot.Ui;

/// <summary>
/// 정본 월드 메뉴 오버레이:
/// - [이동 부적] 탭: 방문한 라일락 월드·마을·그랜드 플레닛·스노리카 + 선택 수련 원정 즉시 이동
/// - [직업·전직] 탭: 5계열(전사·궁수·마법사·도적·해적) 및 레벨 달성 시 2~5차 전직(35직업)
/// - [장비·정비] 탭: 확정형 무기·방어구·장신구 및 HP/MP 물약 구매·장착 + 마을 NPC 대화/무료 휴식
/// </summary>
public partial class WorldMenuOverlay : Control
{
    public enum MenuTab
    {
        Warp,
        ClassJob,
        GearAndVillage,
        Relics,
        Challenge,
        Ending,
        Shop,
        Wardrobe,
    }

    public event Action<string>? StageWarpRequested;
    public event Action<TrainingRegionDefinition>? TrainingRequested;
    public event Action<VillageNpcDefinition>? VillageNpcTalkRequested;
    public event Action? VillageRestRequested;
    public event Action? ProgressionChanged;
    public event Action? TowerRequested;
    public event Action? RushRequested;
    public event Action? TierRequested;
    public event Action? AccessoryRequested;
    internal event Action<BattleLook>? BattleLookRequested;
    public bool ChallengeUnderway { get; set; }
    public bool InChallenge { get; set; }
    public string ChallengeResult { get; set; } = "";

    private Label _headerLabel = null!;
    private Label _statusLabel = null!;
    private VBoxContainer _contentBox = null!;
    private ScrollContainer _scroll = null!;
    private HBoxContainer _body = null!;
    private PanelContainer _inspector = null!;
    private Control? _characterPage;
    private ColorRect _backdrop = null!;
    private PanelContainer _window = null!;
    private bool Book => _activeTab == MenuTab.GearAndVillage;
    private Button? _selected;
    private Button _close = null!;
    private Control? _map;
    private string _gearFilter = "";
    private string _flashKey = "";
    private readonly Dictionary<MenuTab, Button> _tabs = new();
    private MenuTab _activeTab = MenuTab.Warp;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var backdrop = _backdrop = new ColorRect();
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = _window = new PanelContainer();
        OathUi.Window(this, panel, new(1192, 662));
        center.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_top", 14);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        panel.AddChild(margin);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        margin.AddChild(root);

        var topBar = new HBoxContainer();
        topBar.AddThemeConstantOverride("separation", 8);
        root.AddChild(topBar);

        _headerLabel = new Label { Text = "월드 메뉴", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _headerLabel.ClipText = true;
        OathUi.Text(_headerLabel, 25, OathUi.Gold);
        topBar.AddChild(_headerLabel);

        var warpTabBtn = new Button { Text = "지도" };
        warpTabBtn.Pressed += () => SwitchTab(MenuTab.Warp);
        topBar.AddChild(warpTabBtn);

        var jobTabBtn = new Button { Text = "전직" };
        jobTabBtn.Pressed += () => SwitchTab(MenuTab.ClassJob);
        topBar.AddChild(jobTabBtn);

        var gearTabBtn = new Button { Text = "가방" };
        gearTabBtn.Pressed += () => SwitchTab(MenuTab.GearAndVillage);
        topBar.AddChild(gearTabBtn);

        var shopTab = new Button { Text = "상점" };
        shopTab.Pressed += () => SwitchTab(MenuTab.Shop);
        topBar.AddChild(shopTab);

        var relicTab = new Button { Text = "유물" };
        relicTab.Pressed += () => SwitchTab(MenuTab.Relics);
        topBar.AddChild(relicTab);

        var challengeTab = new Button { Text = "도전" };
        challengeTab.Pressed += () => SwitchTab(MenuTab.Challenge);
        topBar.AddChild(challengeTab);
        var closeBtn = _close = new Button { Text = "닫기" };
        closeBtn.Pressed += Back;
        topBar.AddChild(closeBtn);
        _tabs[MenuTab.Warp] = warpTabBtn;
        _tabs[MenuTab.ClassJob] = jobTabBtn;
        _tabs[MenuTab.GearAndVillage] = gearTabBtn;
        _tabs[MenuTab.Shop] = shopTab;
        _tabs[MenuTab.Relics] = relicTab;
        _tabs[MenuTab.Challenge] = challengeTab;
        foreach (var (button, shortcut) in new[] { (warpTabBtn, "M"), (jobTabBtn, "K"), (gearTabBtn, "B / I"), (shopTab, "O"), (relicTab, "L"), (challengeTab, "U"), (closeBtn, "Esc") })
            if (!OathUi.Touch) button.TooltipText = $"{button.Text}   [{shortcut}]";
        foreach (var tab in topBar.GetChildren().OfType<Button>())
        {
            tab.CustomMinimumSize = OathUi.Touch ? new(104, 64) : new(92, 48);
            OathUi.Button(tab, false, OathUi.Touch ? 22 : 18);
        }

        _statusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _statusLabel.AddThemeStyleboxOverride("normal", CombatHudController.MakeRpgPanel(new Color("1b1e3b"), new Color("34365c"), 1, 10));
        OathUi.Text(_statusLabel, OathUi.Touch ? 20 : 17, new Color("dedbf9"));
        root.AddChild(_statusLabel);

        _body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _body.AddThemeConstantOverride("separation", 14);
        root.AddChild(_body);
        _scroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _body.AddChild(_scroll);
        _inspector = new PanelContainer { Name = "Inspection", Visible = false, CustomMinimumSize = new(332, 0),
            SizeFlagsHorizontal = OathUi.Touch ? SizeFlags.ExpandFill : SizeFlags.Fill };
        _inspector.AddThemeStyleboxOverride("panel", CombatHudController.MakeRpgPanel(new Color("1a1c3b"), new Color("7771a5"), 2, 20));
        _body.AddChild(_inspector);

        _contentBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _contentBox.AddThemeConstantOverride("separation", 8);
        _scroll.AddChild(_contentBox);
    }

    internal static MenuTab? Shortcut(Key key) => key switch
    {
        Key.B or Key.I => MenuTab.GearAndVillage,
        Key.O => MenuTab.Shop,
        Key.L => MenuTab.Relics,
        Key.K => MenuTab.ClassJob,
        Key.U => MenuTab.Challenge,
        Key.M => MenuTab.Warp,
        _ => null,
    };

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;
        if (@event is InputEventKey { Pressed: true, Echo: false, AltPressed: false, CtrlPressed: false } key &&
            Shortcut(key.Keycode) is { } next)
        {
            if (_activeTab == next) Close();
            else SwitchTab(next);
            GetViewport().SetInputAsHandled();
        }
        else if (@event.IsActionPressed("ui_cancel"))
        {
            Back();
            GetViewport().SetInputAsHandled();
        }
    }

    public void Open(MenuTab tab)
    {
        _gearFilter = "";
        _activeTab = tab;
        Visible = true;
        GetTree().Paused = true;
        Refresh();
        if ((!Book || OathUi.Touch) && _tabs.TryGetValue(tab, out var button)) button.GrabFocus();
    }

    public void Close()
    {
        if (_activeTab == MenuTab.Wardrobe) ClearContent();
        Visible = false;
        GetTree().Paused = false;
    }

    internal void Back()
    {
        if (Book && _inspector.Visible && _selected != null)
        {
            _inspector.Hide();
            _characterPage?.Show();
            _close.Text = "닫기";
            _selected.AddThemeStyleboxOverride("normal", _selected.GetMeta("surface").As<StyleBox>());
            _selected.GrabFocus();
            _selected = null;
            return;
        }
        if (_inspector.Visible && _selected != null && (OathUi.Touch || GetViewport().GuiGetFocusOwner() is { } focus && _inspector.IsAncestorOf(focus)))
        {
            _scroll.Show();
            if (OathUi.Touch) _inspector.Hide();
            _close.Text = "닫기";
            _selected.GrabFocus();
        }
        else if (_activeTab == MenuTab.Wardrobe) SwitchTab(MenuTab.GearAndVillage);
        else Close();
    }

    // The book keeps the grid beside its comparison on both PC and touch.
    private void Inspectable(Button item, string title, string category, string description, string verb, bool blocked, Action apply, ClassDefinition? preview = null)
    {
        void Select(bool focus)
        {
            if (_selected != item)
            {
                if (_selected != null && _selected.HasMeta("surface"))
                    _selected.AddThemeStyleboxOverride("normal", _selected.GetMeta("surface").As<StyleBox>());
                _selected = item;
                item.SetMeta("surface", item.GetThemeStylebox("normal"));
                item.AddThemeStyleboxOverride("normal", Book ? BagBook.Tile("ffe6a6", "963720") : CombatHudController.MakeRpgPanel(new Color("3d3260"), OathUi.Gold, 2, 6));
                foreach (Node child in _inspector.GetChildren()) { _inspector.RemoveChild(child); child.QueueFree(); }
                var stack = new VBoxContainer();
                stack.AddThemeConstantOverride("separation", 12);
                _inspector.AddChild(stack);
                var heading = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
                heading.AddThemeConstantOverride("separation", 16);
                if (item.Icon != null)
                {
                    var art = ItemArt.Picture(item.Icon, OathUi.Touch ? 100 : 66);
                    art.SelfModulate = item.GetThemeColor("icon_normal_color");
                    heading.AddChild(art);
                }
                var names = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                names.AddChild(Caption(category, Book ? "79432b" : "c8b2ff", OathUi.Touch ? 21 : 16));
                var name = Caption(title, Book ? "532f21" : "ffe1a2", OathUi.Touch ? 30 : 21);
                name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                names.AddChild(name);
                heading.AddChild(names);
                stack.AddChild(heading);
                stack.AddChild(new HSeparator());
                if (preview != null) stack.AddChild(SkillLine(preview, compact: !OathUi.Touch));
                var reader = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
                var info = Caption(description, Book ? "482b26" : "eceaff", OathUi.Touch ? 23 : 18);
                info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                info.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                info.AddThemeConstantOverride("line_spacing", preview == null || OathUi.Touch ? 6 : 4);
                reader.AddChild(info);
                stack.AddChild(reader);
                var confirm = new Button { Name = "Apply", Text = verb, Disabled = blocked, CustomMinimumSize = new(0, OathUi.Touch ? 70 : 54) };
                OathUi.Button(confirm, true, OathUi.Touch ? 24 : 20);
                if (Book) BagBook.Button(confirm, true);
                confirm.Pressed += () => { if (!confirm.Disabled && _selected == item && Visible) apply(); };
                stack.AddChild(confirm);
            }
            _inspector.Show();
            if (Book) { _characterPage?.Hide(); _close.Text = "뒤로"; }
            else if (OathUi.Touch) { _scroll.Hide(); _close.Text = "뒤로"; }
            if (!OathUi.Touch && focus && !blocked) ((Button)_inspector.FindChild("Apply", true, false)).GrabFocus();
        }
        item.Pressed += () => Select(true);
        if (OathUi.Touch) return;
        item.FocusEntered += () => { if (!Book || _inspector.Visible) Select(false); };
        if (!Book && _selected == null) Select(false);
    }

    private void SwitchTab(MenuTab tab, string feedback = "")
    {
        _gearFilter = "";
        _activeTab = tab;
        Refresh(feedback);
        if ((!Book || OathUi.Touch) && _tabs.TryGetValue(tab, out var button)) button.GrabFocus();
    }

    private void ClearContent()
    {
        _selected = null;
        _close.Text = "닫기";
        _scroll.Show();
        _inspector.Hide();
        if (_characterPage != null)
        {
            _inspector.Reparent(_body, false);
            _characterPage = null;
            _inspector.AddThemeStyleboxOverride("panel", CombatHudController.MakeRpgPanel(new Color("1a1c3b"), new Color("7771a5"), 2, 20));
        }
        if (_map != null) { _map.Hide(); _map.QueueFree(); _map = null; }
        foreach (Node child in _contentBox.GetChildren())
        {
            if (child is Control control) control.Hide();
            child.QueueFree();
        }
    }

    private void Refresh(string feedback = "")
    {
        if (feedback.Length == 0) ((ScrollContainer)_contentBox.GetParent()).ScrollVertical = 0;
        ClearContent();
        // The book's equipment list scrolls independently; only it should track the focused slot.
        _scroll.FollowFocus = !Book;
        _contentBox.SizeFlagsVertical = Book ? SizeFlags.ExpandFill : SizeFlags.Fill;
        _backdrop.Color = new Color(.03f, .04f, .08f, Book ? .43f : .80f);
        _window.AddThemeStyleboxOverride("panel", Book ? BagBook.Tile("40262af5", "c58a4e", 0) : OathUi.Frame());
        _statusLabel.AddThemeStyleboxOverride("normal", Book ? BagBook.Tile("573536", "89503a", 8) : CombatHudController.MakeRpgPanel(new Color("1b1e3b"), new Color("34365c"), 1, 10));
        _statusLabel.AddThemeColorOverride("font_color", new Color(Book ? "ffecc0" : "dedbf9"));
        OathUi.Button(_close, false, OathUi.Touch ? 22 : 18);
        if (Book) BagBook.Button(_close);
        else _close.RemoveThemeColorOverride("font_focus_color");

        var gs = GameState.Instance;
        var catalog = gs?.Catalog;
        if (gs is null || catalog is null) return;

        var prog = gs.Progression;
        var stats = prog.ComputeCombatStats(catalog);
        int invSlots = gs.InventoryPlugin.IsReady ? gs.InventoryPlugin.UsedSlotCount() : prog.OwnedEquipmentKeys.Count;
        _statusLabel.Text = string.IsNullOrEmpty(feedback)
            ? $"Lv.{prog.Level} {stats.ClassName}({stats.ClassTitle}) · 골드 {prog.Gold:N0}G · ATK {stats.Attack} · DEF {stats.Defense} · HP물약 {prog.HpPotions} / 검기 물약 {prog.MpPotions} · 인벤토리 {invSlots}슬롯"
            : $"{feedback}  |  Lv.{prog.Level} · 골드 {prog.Gold:N0}G";

        foreach (var (id, tab) in _tabs)
        {
            bool selected = id == (_activeTab == MenuTab.Wardrobe ? MenuTab.GearAndVillage : _activeTab);
            OathUi.Button(tab, selected, OathUi.Touch ? 22 : 18);
            if (Book) BagBook.Button(tab, selected);
            else tab.RemoveThemeColorOverride("font_focus_color");
        }
        switch (_activeTab)
        {
            case MenuTab.Wardrobe:
                RenderWardrobe(gs);
                break;
            case MenuTab.Warp:
                _headerLabel.Text = "세계 지도 · 지역 이동";
                _statusLabel.Text = $"현재 위치   {catalog.FindStage(prog.CurrentStageId)?.Name}     ·     방문한 구역 {prog.VisitedStages.Count} / 116";
                RenderWarpTab(catalog, prog);
                break;
            case MenuTab.ClassJob:
                _headerLabel.Text = "전직관";
                RenderClassTab(catalog, prog);
                break;
            case MenuTab.GearAndVillage:
            case MenuTab.Shop:
                bool shop = _activeTab == MenuTab.Shop;
                _headerLabel.Text = shop ? "장비 상점" : "모험 수첩  ·  가방";
                _statusLabel.Text = feedback.Length > 0 ? feedback :
                    shop ? "장비를 고르면 현재 장비와 비교할 수 있어요. 구매한 장비는 바로 장착해요." :
                           "장비를 선택해 능력치를 비교하세요. 물약은 누르면 바로 사용해요.";
                RenderGearAndVillageTab(catalog, prog, feedback);
                break;
            case MenuTab.Relics:
                RenderRelics(gs, stats.MaxHp);
                break;
            case MenuTab.Challenge:
            case MenuTab.Ending:
                RenderJourney(gs, _activeTab == MenuTab.Ending);
                break;
        }
        _flashKey = "";
    }

    private void RenderRelics(GameState gs, int baseHp)
    {
        var profile = gs.BuildProfile;
        int count = profile.Equipped.Count;
        bool full = count >= RelicLoadout.Capacity;
        bool locked = ChallengeUnderway || gs.RunMode != GameRunMode.StoryCampaign ||
            GetTree().GetNodesInGroup("enemies").OfType<IDamageableActor>().Any(actor => actor.IsAlive);
        _headerLabel.Text = $"유물   {count}/{RelicLoadout.Capacity}";
        _statusLabel.Text = $"수집   {gs.UnlockedRelicIds.Count}/{RelicCatalog.All.Count}     ·     유물을 선택하면 효과와 대가를 확인할 수 있어요.";
        string hint = gs.UnlockedRelicIds.Count == 0 ? "레지스터에게 수련 결과를 보고하면 첫 유물을 고를 수 있습니다."
            : locked ? "전투가 끝나면 유물을 바꿀 수 있습니다."
            : count > RelicLoadout.Capacity ? "이전 장착을 유지 중입니다. 해제하면 3칸 제한이 적용됩니다."
            : full ? "장착한 유물을 하나 해제하면 다른 유물을 넣을 수 있습니다."
            : "같은 태그를 모으면 공명이 강해집니다. 유물을 해제해도 체력은 회복되지 않습니다.";
        var summary = new Label
        {
            Text = $"최대 HP {profile.MaxHealth(baseHp)}   ·   받는 피해 ×{profile.IncomingDamageTakenMultiplier:0.##}   ·   직접 피해 ×{profile.MultiplicativeDamage:0.##}   ·   시너지 피해 ×{profile.SynergyPowerMultiplier:0.##}\n{hint}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        summary.AddThemeColorOverride("font_color", new Color("85dbef"));
        summary.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 20 : 17);
        _contentBox.AddChild(summary);

        foreach (var relic in RelicCatalog.All.Where(r => gs.UnlockedRelicIds.Contains(r.Id)))
        {
            bool equipped = profile.Equipped.Contains(relic);
            string tags = string.Join(" · ", relic.Tags.Select(RelicCatalog.TagDisplayName));
            bool blocked = locked || (!equipped && full);
            var entry = ItemButton(relic.Id, $"{relic.Name}    ·    {(equipped ? "장착 중" : "보관")}\n{tags}", equipped ? "ecc779" : "6d8ba6", false);
            entry.AccessibilityName = blocked ? relic.Name : equipped ? "유물 빼기" : "유물 넣기";
            _contentBox.AddChild(entry);
            var next = RelicCatalog.BuildProfile(equipped ? profile.Equipped.Where(r => r != relic) : profile.Equipped.Append(relic));
            string preview = blocked ? hint : $"최대 HP   {profile.MaxHealth(baseHp)} → {next.MaxHealth(baseHp)}\n직접 피해   ×{profile.MultiplicativeDamage:0.##} → ×{next.MultiplicativeDamage:0.##}";
            Inspectable(entry, relic.Name, equipped ? "장착 중" : "보관 중", $"{relic.RuleSummary}\n\n대가  ·  {relic.TradeoffSummary}\n\n{preview}",
                locked ? "전투 중" : equipped ? "해제" : full ? "빈 칸 필요" : "장착", blocked, () =>
            {
                if (!gs.ToggleRelic(relic)) return;
                ProgressionChanged?.Invoke();
                if (!equipped) _flashKey = relic.Id;
                Refresh($"{relic.Name} {(equipped ? "해제" : "장착")}");
            });
        }
    }

    private void RenderJourney(GameState gs, bool ending)
    {
        void Line(string text, int size, string color)
        {
            var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
            label.AddThemeFontSizeOverride("font_size", OathUi.Touch ? Math.Max(20, size) : size);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.AddThemeColorOverride("font_color", new Color(color));
            _contentBox.AddChild(label);
        }
        var choices = new GridContainer { Columns = 2 };
        choices.AddThemeConstantOverride("h_separation", 12);
        choices.AddThemeConstantOverride("v_separation", 12);
        void ActionRow(string text, Action action, bool locked = false, string art = "book")
        {
            if (choices.GetParent() == null) _contentBox.AddChild(choices);
            var button = new Button { Text = text, Disabled = locked, CustomMinimumSize = new Vector2(0, OathUi.Touch ? 105 : 92),
                SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            OathUi.Button(button, choices.GetChildCount() < 2, OathUi.Touch ? 22 : 19);
            button.Icon = ItemArt.Icon(art);
            button.TextureFilter = TextureFilterEnum.Nearest;
            button.AddThemeConstantOverride("icon_max_width", 42);
            button.AddThemeConstantOverride("h_separation", 14);
            button.Pressed += () => { Close(); action(); };
            choices.AddChild(button);
        }
        var p = gs.Progression;
        var c = gs.Challenges;
        if (ending)
        {
            _headerLabel.Text = "에필로그 · 네오시티";
            _contentBox.AddChild(new TextureRect
            {
                Texture = GD.Load<Texture2D>("res://assets/cast/neocity-memory.png"),
                TextureFilter = TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(0, 125),
            });
            Line("기억의 서약", 28, "ffe2a0");
            Line("“이 그림은 과거를 보여줘. 미래를 보여주는 그림은 아니야.”  — 리안", 18, "e1eaff");
            Line($"방문한 구역 {p.VisitedStages.Count}/{gs.Catalog!.Document.Stages.Count}   ·   격퇴한 보스 {p.DefeatedBossKeys.Count}/{gs.Catalog.Document.Bosses.Count}   ·   발견한 유물 {gs.UnlockedRelicIds.Count}개", 17, "8be3ef");
            ActionRow("모험 계속하기", () => { });
            ActionRow("세계 지도 열기", () => Open(MenuTab.Warp));
            ActionRow("도전 모드 열기", () => Open(MenuTab.Challenge));
        }
        else
        {
            _headerLabel.Text = "서약의 도전";
            var tier = c.CurrentTier;
            Line($"{tier.Name}   ·   적 체력 ×{tier.HpMultiplier:0.##}   ·   공격 ×{tier.DamageMultiplier:0.##}   ·   보상 ×{tier.RewardMultiplier:0.##}", 18, "ffe2a0");
            Line(ChallengeUnderway ? "전투 중이에요. 본편으로 돌아가면 이번 전투만 중단해요." :
                InChallenge ? ChallengeResult :
                "돌파 기록은 자동으로 저장돼요. 도전 중에도 본편 위치는 유지돼요.", 15, "bddaf9");
            ActionRow($"무한의 서약 탑   {c.TowerFloor} / 100층     ·     최고 {c.TowerBestFloor}층", () => TowerRequested?.Invoke(), ChallengeUnderway, "ancient_nameless_resonance");
            ActionRow($"보스 러시   {c.BossRushIndex + 1} / {gs.Catalog!.Document.Bosses.Count}   ·   {c.GetCurrentBossRushTarget(gs.Catalog)?.Name}     ·     최고 {c.BossRushBest}연전", () => RushRequested?.Invoke(), ChallengeUnderway, "weapon");
            ActionRow("다음 난이도로 변경", () => { TierRequested?.Invoke(); Open(MenuTab.Challenge); }, ChallengeUnderway, "resonant_executioner_brand");
            ActionRow("망토 · 날개 · 왕관 바꾸기", () => AccessoryRequested?.Invoke(), art: "armor_1");
            if (InChallenge) ActionRow("본편으로 돌아가기", () => StageWarpRequested?.Invoke(p.CurrentStageId));
            else if (p.SeenCutscenes.Contains(StoryProgressionEngine.EndingMemory))
                ActionRow("에필로그 다시 보기", () => Open(MenuTab.Ending));
        }
        ActionRow("저장 후 시작 화면으로", () =>
        {
            if (!gs.SaveCampaignProgress())
            {
                Open(_activeTab);
                _statusLabel.Text = "저장하지 못했어요. 저장 공간을 확인한 뒤 ‘저장 후 시작 화면으로’를 다시 눌러 주세요.";
                return;
            }
            GetTree().ChangeSceneToFile("res://scenes/TitleScreen.tscn");
        });
    }

    private void RenderWarpTab(WorldCatalog catalog, CharacterProgression prog)
    {
        BuildVisualWorldMap(catalog, prog);

        var groups = StoryProgressionEngine.BuildWarpGroups(catalog, prog.VisitedStages, prog.YoungPrincessCleared);
        foreach (var group in groups)
        {
            var title = new Label { Text = $"■ {group.Title} ({group.Stages.Count}구역)" };
            title.AddThemeFontSizeOverride("font_size", 17);
            _contentBox.AddChild(title);

            var grid = new GridContainer { Columns = OathUi.Touch ? 2 : 1 };
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 6);
            _contentBox.AddChild(grid);

            foreach (var st in group.Stages)
            {
                bool isHere = st.Id == prog.CurrentStageId;
                var btn = new Button
                {
                    Text = isHere
                        ? $"★ {StoryProgressionEngine.FormatStageBadge(st)} (현재 위치)"
                        : StoryProgressionEngine.FormatStageBadge(st),
                    Disabled = isHere,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                };
                string targetId = st.Id;
                OathUi.Button(btn, isHere, 17);
                btn.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                btn.CustomMinimumSize = new(0, OathUi.Touch ? 64 : 48);
                btn.Pressed += () =>
                {
                    Close();
                    StageWarpRequested?.Invoke(targetId);
                };
                grid.AddChild(btn);
            }
        }

        // 선택 수련 원정 (본편 입장과 독립)
        var trainHeader = new Label { Text = "■ 선택 수련 원정 · 본편과 별도" };
        trainHeader.AddThemeFontSizeOverride("font_size", 17);
        _contentBox.AddChild(trainHeader);

        var trainGrid = new GridContainer { Columns = OathUi.Touch ? 2 : 1 };
        trainGrid.AddThemeConstantOverride("h_separation", 8);
        trainGrid.AddThemeConstantOverride("v_separation", 6);
        _contentBox.AddChild(trainGrid);

        foreach (var tr in catalog.Document.TrainingRegions)
        {
            var btn = new Button
            {
                Text = $"{tr.Name} (권장 Lv.{tr.RecommendedLevel})",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            var captured = tr;
            OathUi.Button(btn, false, 17);
            btn.CustomMinimumSize = new(0, OathUi.Touch ? 62 : 46);
            btn.Pressed += () =>
            {
                Close();
                TrainingRequested?.Invoke(captured);
            };
            trainGrid.AddChild(btn);
        }
    }

    private void BuildVisualWorldMap(WorldCatalog catalog, CharacterProgression prog)
    {
        var mapFrame = new PanelContainer
        {
            CustomMinimumSize = OathUi.Touch ? new(0, 370) : new(760, 0),
        };
        var frameStyle = PixelBox.Shared(new Color(0.03f, 0.05f, 0.11f, 1f), new Color("d8b26a"));
        mapFrame.AddThemeStyleboxOverride("panel", frameStyle);
        if (OathUi.Touch) _contentBox.AddChild(mapFrame);
        else
        {
            _map = mapFrame;
            _body.AddChild(mapFrame);
            _body.MoveChild(mapFrame, 0);
        }

        var mapRoot = new Control
        {
            CustomMinimumSize = new Vector2(0, 304),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipContents = true,
        };
        mapFrame.AddChild(mapRoot);

        var mapImg = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        mapImg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        if (ResourceLoader.Exists("res://assets/ui/world_map_sertz.webp"))
        {
            mapImg.Texture = ResourceLoader.Load<Texture2D>("res://assets/ui/world_map_sertz.webp");
        }
        mapRoot.AddChild(mapImg);

        // Pin definitions aligned with the painted landmarks in world_map_sertz.webp
        (string Title, string StageId, float Rx, float Ry, string ColorHex)[] pins =
        [
            ("시작 마을", "village", 0.22f, 0.74f, "ffe48a"),
            ("라일락 1~5장", "lilacworld1x1", 0.43f, 0.65f, "d9a8ff"),
            ("라일락 성채", "lilacworld6x1", 0.52f, 0.43f, "ffd27d"),
            ("스타게이트", "dlcstargate1", 0.26f, 0.39f, "66e3ff"),
            ("네오시티", "dlcneocity1", 0.115f, 0.16f, "74b8ff"),
            ("프라이즈프리즈마", "dlcprisma1", 0.37f, 0.15f, "f09eff"),
            ("스노리카 외전", "snorika1", 0.76f, 0.23f, "c2f0ff"),
        ];

        var unlockedIds = StoryProgressionEngine
            .BuildWarpGroups(catalog, prog.VisitedStages, prog.YoungPrincessCleared)
            .SelectMany(g => g.Stages)
            .Select(s => s.Id)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (title, stageId, rx, ry, hex) in pins)
        {
            bool unlocked = unlockedIds.Contains(stageId) || stageId is "village" or "lilacworld1x1";
            bool isCurrent = prog.CurrentStageId == stageId
                || (stageId == "lilacworld1x1" && prog.CurrentStageId.StartsWith("lilacworld", StringComparison.Ordinal) && prog.CurrentStageId.Length <= 13 && prog.CurrentStageId[10] is >= '1' and <= '5')
                || (stageId == "lilacworld6x1" && prog.CurrentStageId.StartsWith("lilacworld", StringComparison.Ordinal) && !prog.CurrentStageId.StartsWith("lilacworld1x") && !prog.CurrentStageId.StartsWith("lilacworld2x") && !prog.CurrentStageId.StartsWith("lilacworld3") && !prog.CurrentStageId.StartsWith("lilacworld4") && !prog.CurrentStageId.StartsWith("lilacworld5"))
                || (stageId == "snorika1" && prog.CurrentStageId.StartsWith("snorika", StringComparison.Ordinal))
                || (stageId == "dlcstargate1" && prog.CurrentStageId.StartsWith("dlcstargate", StringComparison.Ordinal))
                || (stageId == "dlcneocity1" && prog.CurrentStageId.StartsWith("dlcneocity", StringComparison.Ordinal))
                || (stageId == "dlcprisma1" && prog.CurrentStageId.StartsWith("dlcprisma", StringComparison.Ordinal));

            var pinBtn = new Button
            {
                Text = isCurrent ? $"★ {title}" : (unlocked ? $"◆ {title}" : title),
                Disabled = !unlocked,
                FocusMode = FocusModeEnum.All,
                TooltipText = unlocked ? $"{title}(으)로 즉시 이동" : "라일락 월드 진행 후 개방됩니다",
            };
            pinBtn.AnchorLeft = rx;
            pinBtn.AnchorRight = rx;
            pinBtn.AnchorTop = ry;
            pinBtn.AnchorBottom = ry;
            pinBtn.OffsetLeft = OathUi.Touch ? -100 : -76;
            pinBtn.OffsetRight = -pinBtn.OffsetLeft;
            pinBtn.OffsetTop = OathUi.Touch ? -29 : -21;
            pinBtn.OffsetBottom = -pinBtn.OffsetTop;
            pinBtn.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 19 : 16);

            var pinStyle = PixelBox.Shared(
                isCurrent ? new Color(0.18f, 0.12f, 0.04f, 0.94f) : new Color(0.05f, 0.07f, 0.15f, 0.88f),
                isCurrent ? new Color("ffe48a") : (unlocked ? new Color(hex) : new Color("5a6070")));
            pinBtn.AddThemeStyleboxOverride("normal", pinStyle);
            pinBtn.AddThemeStyleboxOverride("hover", CombatHudController.MakeRpgPanel(OathUi.Lilac, OathUi.Gold, 2, 2));
            pinBtn.AddThemeStyleboxOverride("focus", PixelBox.Shared(Colors.Transparent, OathUi.Gold, expand: 2));
            pinBtn.AddThemeStyleboxOverride("disabled", pinStyle);
            pinBtn.AddThemeColorOverride("font_color", isCurrent ? new Color("ffe48a") : Colors.White);

            string target = stageId;
            pinBtn.Pressed += () =>
            {
                Close();
                StageWarpRequested?.Invoke(target);
            };
            mapRoot.AddChild(pinBtn);
        }
    }

    private static HBoxContainer SkillLine(ClassDefinition job, bool compact = false)
    {
        var style = FamilyStyle.For(job.Family);
        var line = new HBoxContainer { Name = "SkillLine" };
        line.AddThemeConstantOverride("separation", compact ? 3 : 8);
        for (int i = 0; i < 4; i++)
        {
            var spec = style.Skill((HaruSkillId)i);
            string key = OathUi.Touch ? "" : "QERF"[i] + "  ";
            var image = ItemArt.Picture(ItemArt.Skill(style.Family, i), compact ? 42 : 64);
            var stack = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            if (compact)
            {
                image.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
                stack.AddChild(image);
                var label = Caption(spec.Label, "ffebbd", 16);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                stack.AddChild(label);
                line.AddChild(stack);
                continue;
            }
            var tile = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            tile.AddThemeStyleboxOverride("panel", PixelBox.Shared(new("201e41"), new("79719d"), 2, 10, 9));
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            row.AddChild(image);
            row.AddChild(stack);
            stack.AddChild(Caption(key + spec.Name, "ffe4a7", 17));
            stack.AddChild(Caption(spec.RoleTag, "dfd6ff", 15));
            string aura = SkillFace.Aura(spec, (int)spec.SwordAuraCost);
            stack.AddChild(Caption($"{aura}  ·  {spec.CooldownMs * job.CdMult / 1000:0.##}초", spec.SwordAuraCost == 0 ? "85f9db" : "ffbe9f", 16));
            tile.AddChild(row);
            line.AddChild(tile);
        }
        return line;
    }

    private void RenderClassTab(WorldCatalog catalog, CharacterProgression prog)
    {
        var cur = catalog.FindClass(prog.ClassKey);
        if (cur is not null)
        {
            var style = FamilyStyle.For(cur.Family);
            _contentBox.AddChild(Caption($"{cur.Name} [{cur.Title}] {cur.Tier}차     {style.Route}", "ffda87", 20));
            _contentBox.AddChild(SkillLine(cur));
            var hint = Caption(style.Hint.Replace(". ", ".\n"), "d4e3ff", 17);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _contentBox.AddChild(hint);
            _contentBox.AddChild(Caption($"검기 +회복 / −소모     기술 피해 ×{cur.SkillMult:0.##} · 재사용 시간 ×{cur.CdMult:0.##} · 보스 피해 +{cur.TotalBossDmgPct}%", "c6b5f2", 16));
        }

        if (cur is null || cur.Tier == 1)
        {
            var baseHeader = new Label { Text = "기본 계열   ·   첫 전직 전까지 자유롭게 바꿀 수 있어요" };
            baseHeader.AddThemeFontSizeOverride("font_size", 17);
            _contentBox.AddChild(baseHeader);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            _contentBox.AddChild(row);

            foreach (string fam in CharacterProgression.BaseFamilies)
            {
                var def = catalog.FindClass(fam);
                if (def is null) continue;
                var btn = new Button
                {
                    Text = def.Name + "\n" + (fam switch
                    {
                        "ranger" => "표식 관통",
                        "mage" => "빙탄 재시전",
                        "thief" => "회피 감전",
                        "pirate" => "막타 검기 +24",
                        _ => "막타 낙인",
                    }),
                    Icon = ItemArt.Icon(fam switch
                    {
                        "ranger" => "bow_forest",
                        "mage" => "sfw_fairyglade",
                        "thief" => "dag_void",
                        "pirate" => "cutlass_deck",
                        _ => "weapon",
                    }),
                    VerticalIconAlignment = VerticalAlignment.Top,
                    IconAlignment = HorizontalAlignment.Center,
                    TextureFilter = TextureFilterEnum.Nearest,
                    CustomMinimumSize = new Vector2(0, 136),
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                };
                string key = def.Key;
                OathUi.Button(btn, prog.ClassKey == key, OathUi.Touch ? 21 : 16);
                var style = FamilyStyle.For(fam);
                Inspectable(btn, def.Name, $"{def.Tier}차 계열", $"{style.Route}\n\n{style.Hint}\n\n기술 피해   ×{cur?.SkillMult:0.##} → ×{def.SkillMult:0.##}\n재사용 시간   ×{cur?.CdMult:0.##} → ×{def.CdMult:0.##}\n보스 피해   +{cur?.TotalBossDmgPct}% → +{def.TotalBossDmgPct}%",
                    key == prog.ClassKey ? "현재 직업" : "계열 전환", key == prog.ClassKey, () =>
                {
                    if (prog.TrySwitchBaseFamily(catalog, key))
                    {
                        GameState.Instance?.SaveCampaignProgress();
                        GameState.Instance?.NotifyProgressionChanged();
                        ProgressionChanged?.Invoke();
                        Refresh($"{def.Name} 계열로 전환했어요.");
                    }
                }, def);
                row.AddChild(btn);
            }
        }

        var nextOptions = prog.GetPromotionOptions(catalog);
        var promoHeader = new Label
        {
            Text = nextOptions.Count > 0 ? "■ 다음 전직 분기" : "■ 마지막 전직에 도달했습니다",
        };
        promoHeader.AddThemeFontSizeOverride("font_size", 17);
        _contentBox.AddChild(promoHeader);

        foreach (var opt in nextOptions)
        {
            bool can = prog.CanPromote(catalog, opt.Key);
            var btn = new Button
            {
                Text = $"{opt.Name}   ·   {opt.Title}      Lv.{opt.ReqLevel}",
                CustomMinimumSize = new(0, 56),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            string key = opt.Key;
            OathUi.Button(btn);
            Inspectable(btn, opt.Name, $"{opt.Tier}차 전직", $"{opt.Title}\n\n공격   +{cur?.TotalAtkPct}% → +{opt.TotalAtkPct}%\n체력   +{cur?.TotalHpAdd} → +{opt.TotalHpAdd}\n보스 피해   +{cur?.TotalBossDmgPct}% → +{opt.TotalBossDmgPct}%\n\n전직 후에는 기본 계열을 변경할 수 없어요.",
                can ? "전직하기" : $"Lv.{opt.ReqLevel} 필요", !can, () =>
            {
                if (prog.TryPromote(catalog, key))
                {
                    GameState.Instance?.SaveCampaignProgress();
                    GameState.Instance?.NotifyProgressionChanged();
                    ProgressionChanged?.Invoke();
                    AudioManager.Instance?.PlaySaveStarChime();
                    Refresh($"{opt.Name}({opt.Title}) 전직 완료!");
                }
            }, opt);
            _contentBox.AddChild(btn);
        }
    }

    private void RenderWardrobe(GameState gs)
    {
        _headerLabel.Text = "가방  ·  전투 외형";
        _statusLabel.Text = "전투 모습만 바뀌어요. 직업과 능력치, 이야기 속 인물은 그대로예요.";
        var layout = new HBoxContainer { Name = "Wardrobe", Alignment = BoxContainer.AlignmentMode.Center };
        layout.AddThemeConstantOverride("separation", 32);
        _contentBox.AddChild(layout);

        var scene = new Control { CustomMinimumSize = new(400, 452), ClipContents = true };
        layout.AddChild(scene);
        foreach (string layer in new[] { "sky", "land" })
        {
            var backdrop = new TextureRect
            {
                Texture = GD.Load<Texture2D>($"res://assets/title/{layer}.webp"),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                TextureFilter = TextureFilterEnum.Nearest,
                Modulate = new Color("c3c7e8"),
            };
            scene.AddChild(backdrop);
            backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        var portrait = new CastPortrait { Name = "LookPreview" };
        scene.AddChild(portrait);
        portrait.Place(186, 458, 452);

        var details = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        details.AddThemeConstantOverride("separation", 24);
        layout.AddChild(details);
        var heading = new Control { CustomMinimumSize = new(0, 124) };
        details.AddChild(heading);
        var name = Caption("", "ffffff", 36);
        name.Position = new(0, 12);
        heading.AddChild(name);
        var current = Caption($"사용 중   ·   {gs.Look.Name}", "c0c9e6", 19);
        current.Position = new(0, 75);
        heading.AddChild(current);
        var model = new Sprite2D { Name = "FieldPreview", Position = new(390, 118) };
        heading.AddChild(model);
        var row = new HBoxContainer { Name = "BattleLooks" };
        details.AddChild(row);
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 14);
        details.AddChild(actions);
        bool touch = VirtualTouchControls.Enabled;
        var back = new Button { Text = "가방으로", CustomMinimumSize = new(170, touch ? 80 : 64) };
        var apply = new Button { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var button in new[] { back, apply })
        {
            button.AddThemeFontSizeOverride("font_size", touch ? 24 : 21);
            actions.AddChild(button);
        }
        CombatHudController.StyleRpgButton(back, new Color("242944"), new Color("8c92bf"));
        CombatHudController.StyleRpgButton(apply, new Color("59402d"), new Color("ffcf76"));
        apply.AddThemeStyleboxOverride("disabled", back.GetThemeStylebox("normal"));
        apply.AddThemeColorOverride("font_disabled_color", new Color("bac1dc"));
        BattleLook selected = gs.Look;
        BattleLookRow.Populate(row, (look, interactive) =>
        {
            selected = look;
            name.Text = look.Name;
            name.AddThemeColorOverride("font_color", new Color(look.Color));
            portrait.Pose(look, interactive ? Live2DReaction.Happy : Live2DReaction.Idle);
            _ = new CastAnimation(model, look.Id, 1.65f);
            apply.Disabled = look == gs.Look;
            apply.Text = apply.Disabled ? "사용 중" : "외형 적용";
        });
        if (!touch) row.GetNode<Button>(selected.Id).GrabFocus();
        back.Pressed += () => SwitchTab(MenuTab.GearAndVillage);
        apply.Pressed += () =>
        {
            BattleLookRequested?.Invoke(selected);
            SwitchTab(MenuTab.GearAndVillage, $"{selected.Name} 외형을 적용했어요.");
        };
    }

    private void RenderGearAndVillageTab(WorldCatalog catalog, CharacterProgression prog, string feedback)
    {
        var currentStage = catalog.FindStage(prog.CurrentStageId);
        if (currentStage is not null && currentStage.IsVillage)
        {
            var vHeader = new Label { Text = $"■ {currentStage.Name} — 휴식 및 주민 대화" };
            vHeader.AddThemeFontSizeOverride("font_size", 17);
            _contentBox.AddChild(vHeader);

            var vRow = new HFlowContainer();
            vRow.AddThemeConstantOverride("h_separation", 8);
            _contentBox.AddChild(vRow);

            var restBtn = new Button { Text = "여관 무료 휴식 (HP/검기 회복)" };
            OathUi.Button(restBtn);
            restBtn.Pressed += () =>
            {
                VillageRestRequested?.Invoke();
                Refresh("여관에서 체력을 완전히 회복했어요.");
            };
            vRow.AddChild(restBtn);

            foreach (var npc in currentStage.VillageNpcs)
            {
                var npcBtn = new Button { Text = $"대화: {npc.Name}" };
                OathUi.Button(npcBtn);
                var capturedNpc = npc;
                npcBtn.Pressed += () =>
                {
                    Close();
                    VillageNpcTalkRequested?.Invoke(capturedNpc);
                };
                vRow.AddChild(npcBtn);
            }
        }

        bool shop = _activeTab == MenuTab.Shop;
        var hero = GetTree().GetFirstNodeInGroup("player") as HaruPlayer2D;
        var stats = prog.ComputeCombatStats(catalog);
        var layout = new HBoxContainer { CustomMinimumSize = new Vector2(0, shop ? (currentStage?.IsVillage == true ? 380 : 492) : 506) };
        layout.AddThemeConstantOverride("separation", 16);
        _contentBox.AddChild(layout);

        var side = new VBoxContainer();
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 10);
        if (shop)
        {
            var frame = new PanelContainer();
            frame.AddThemeStyleboxOverride("panel", CombatHudController.MakeRpgPanel(new Color("181b35"), OathUi.Edge, 1, 14));
            layout.AddChild(frame);
            frame.AddChild(side);
            side.CustomMinimumSize = new(OathUi.Touch ? 314 : 252, 0);
            layout.AddChild(right);
        }
        else
        {
            _contentBox.MoveChild(layout, 0);
            layout.SizeFlagsVertical = SizeFlags.ExpandFill;
            var page = BagBook.Page(layout);
            page.AddChild(side);
            _characterPage = side;
            _inspector.Reparent(page, false);
            _inspector.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
            BagBook.Page(layout).AddChild(right);
            BagBook.Bind(layout);
        }
        side.AddThemeConstantOverride("separation", 8);
        var profile = new HBoxContainer();
        profile.AddThemeConstantOverride("separation", 10);
        side.AddChild(profile);
        var look = GameState.Instance!.Look;
        if (shop) profile.AddChild(ItemArt.Picture(ItemArt.Icon("shop"), 76));
        BoxContainer identity = shop ? new VBoxContainer() : new HBoxContainer();
        identity.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        identity.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        profile.AddChild(identity);
        var who = Caption($"{look.Name}  Lv.{prog.Level}  {stats.ClassName}", shop ? "f4f6ff" : "543024", shop ? 17 : 23);
        who.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        who.ClipText = !shop;
        identity.AddChild(who);
        var wallet = new HBoxContainer();
        wallet.AddChild(ItemArt.Picture(ItemArt.Icon("purse"), 32));
        wallet.AddChild(Caption($"{prog.Gold:N0} G", shop ? "ffcf78" : "804620", 19));
        identity.AddChild(wallet);
        var actions = new HBoxContainer();
        if (!shop)
        {
            BagBook.Portrait(side, look, stats, hero?.MaxHp ?? stats.MaxHp);
            bool touch = VirtualTouchControls.Enabled;
            var change = new Button { Text = "전투 외형 변경", CustomMinimumSize = new(0, touch ? 62 : 50), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            change.AddThemeFontSizeOverride("font_size", touch ? 22 : 18);
            BagBook.Button(change);
            change.Pressed += () => SwitchTab(MenuTab.Wardrobe);
            actions.AddChild(change);
        }
        else
        {
            side.AddChild(Caption($"공격 {stats.Attack}     방어 {stats.Defense}     HP {hero?.MaxHp ?? stats.MaxHp}", "99e1e8", 16));
            side.AddChild(new HSeparator());
        }
        string EquippedKey(string kind) => kind switch
        {
            "weapon" => prog.EquippedWeaponKey,
            "armor" => prog.EquippedArmorKey,
            _ => prog.EquippedAccessoryKey,
        };
        (string Id, string Label)[] slots = [("weapon", "무기"), ("armor", "방어구"), ("accessory", "장신구")];
        var worn = shop ? null : new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        if (worn != null) side.AddChild(worn);
        foreach (var (id, label) in slots)
        {
            var item = catalog.FindEquipment(EquippedKey(id));
            if (worn != null)
            {
                var border = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                border.AddThemeStyleboxOverride("panel", BagBook.Tile("ecdaae", "b79564"));
                worn.AddChild(border);
                var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
                border.AddChild(column);
                var icon = ItemArt.Picture(ItemArt.Icon(item?.Key ?? id), 50, item == null);
                if (item != null) icon.SelfModulate = ItemArt.Tint(item.Key);
                column.AddChild(icon);
                if (item?.Key == _flashKey) ItemArt.Flash(icon);
                var caption = Caption(item?.Name ?? $"{label} 없음", "573429", 16);
                caption.HorizontalAlignment = HorizontalAlignment.Center;
                caption.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                column.AddChild(caption);
                continue;
            }
            var row = new HBoxContainer();
            side.AddChild(row);
            row.AddThemeConstantOverride("separation", 10);
            var art = ItemArt.Picture(ItemArt.Icon(item?.Key ?? id), 54, item == null);
            if (item != null) art.SelfModulate = ItemArt.Tint(item.Key);
            row.AddChild(art);
            if (item?.Key == _flashKey) ItemArt.Flash(art);
            var title = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            row.AddChild(title);
            title.AddChild(Caption(label, "9aabce", 14));
            title.AddChild(Caption(item?.Name ?? "미장착", item == null ? "8190ac" : "ffe0a1", 15));
        }
        if (shop) side.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        side.AddChild(actions);
        var swap = new Button
        {
            Text = shop ? "내 가방 보기" : "상점 가기",
            Icon = shop ? GD.Load<Texture2D>("res://tiles/backpack_LVL_03.png") : ItemArt.Icon("shop"),
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new(0, 48),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        swap.AddThemeConstantOverride("icon_max_width", 36);
        OathUi.Button(swap, true);
        if (!shop) BagBook.Button(swap, true);
        swap.Pressed += () => SwitchTab(shop ? MenuTab.GearAndVillage : MenuTab.Shop);
        actions.AddChild(swap);
        if (!shop) right.AddChild(Caption($"소지품   ·   장비 {prog.OwnedEquipmentKeys.Count}개", "643826", 22));
        var supplies = new HBoxContainer();
        supplies.AddThemeConstantOverride("separation", 10);
        right.AddChild(supplies);
        // A save stores only two charge counters. Sell the cheapest version of each charge.
        foreach (var con in catalog.Document.Consumables.OrderBy(c => c.Price).DistinctBy(c => c.HealHp > 0))
        {
            bool hp = con.HealHp > 0;
            int count = hp ? prog.HpPotions : prog.MpPotions;
            string name = hp ? "HP 물약" : "검기 물약";
            string action = shop ? $"구매   {con.Price:N0} G" : hp ? $"사용   +{Math.Max(45 + prog.Level * 6, (hero?.MaxHp ?? 0) / 3)} HP" : "사용   +40 검기";
            bool full = hero is null || (hp ? hero.CurrentHp >= hero.MaxHp : hero.Swordsmanship.SwordAura >= HaruSwordsmanship.MaxSwordAura);
            var btn = ItemButton(hp ? "hp" : "mp", $"{name}    ×{count}\n{action}", hp ? "d88188" : "6eb1dc",
                shop ? prog.Gold < con.Price : count == 0 || full);
            btn.AccessibilityName = $"{name} {(shop ? "구매" : "사용")}";
            if (!shop) BagBook.Button(btn);
            supplies.AddChild(btn);
            btn.Pressed += () =>
            {
                if (shop)
                {
                    bool bought = prog.TryBuyPotion(catalog, con.Key, out string msg);
                    AfterTransaction(bought, bought ? $"{name} 구매 완료" : msg);
                }
                else if (hero != null && (hp ? hero.TryUseHpPotion() : hero.TryUseAuraPotion()))
                    Refresh(hp ? $"HP {hero.CurrentHp}/{hero.MaxHp}" : $"검기 {(int)hero.Swordsmanship.SwordAura}/100");
            };
        }

        var filters = new HBoxContainer();
        right.AddChild(filters);
        foreach (var (id, label) in slots.Prepend(("", "전체")))
        {
            var tab = new Button { Text = label, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 42) };
            OathUi.Button(tab, _gearFilter == id);
            if (!shop) BagBook.Button(tab, _gearFilter == id);
            filters.AddChild(tab);
            tab.Pressed += () => { _gearFilter = id; Refresh(); };
        }

        var list = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, FollowFocus = true,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        right.AddChild(list);
        var grid = new GridContainer { Columns = OathUi.Touch ? 2 : 1, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        if (!shop) grid.SizeFlagsVertical = SizeFlags.ExpandFill;
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        list.AddChild(grid);
        var items = catalog.Document.Equipment
            .Where(e => (_gearFilter == "" || e.Kind == _gearFilter) && (shop
                ? !prog.OwnedEquipmentKeys.Contains(e.Key) && e.ReqLevel <= prog.Level + 15 && e.Atk + e.Def + e.Hp + e.Crit > 0
                : prog.OwnedEquipmentKeys.Contains(e.Key)))
            .OrderBy(e => e.ReqLevel > prog.Level).ThenBy(e => e.Price);
        foreach (var item in items)
        {
            var equipped = catalog.FindEquipment(EquippedKey(item.Kind));
            bool active = equipped?.Key == item.Key;
            bool locked = item.ReqLevel > prog.Level;
            bool expensive = shop && item.Price > prog.Gold;
            string action = active ? "장착 중" : locked ? $"Lv.{item.ReqLevel} 필요" : shop ?
                $"{item.Price:N0} G   {(expensive ? "골드 부족" : "구매")}" : "장착";
            var (rank, accent) = item.Tier switch
            {
                "legend" => ("전설", "ebb763"),
                "epic" => ("영웅", "bb93ee"),
                "rare" => ("희귀", "6faadd"),
                _ => ("일반", "71839e"),
            };
            string line = CompareStats(item, equipped);
            var button = ItemButton(item.Key, $"{item.Name}\n{rank}    {action}", active ? "eac375" : accent, false);
            button.AccessibilityName = $"{item.Name} {rank} {line} {action}";
            button.TooltipText = $"{item.Name}   Lv.{item.ReqLevel}\n{line}\n{(shop ? $"가격 {item.Price:N0} G" : action)}";
            if (!shop)
            {
                BagBook.Button(button);
                button.Name = item.Key;
                button.AddThemeStyleboxOverride("normal", BagBook.Tile(active ? "ffe19c" : "dfc692", active ? "a05123" : "977047"));
                button.IconAlignment = HorizontalAlignment.Center;
                button.VerticalIconAlignment = VerticalAlignment.Top;
                button.Alignment = HorizontalAlignment.Center;
                button.Text = $"{item.Name}\n{rank}" + (active ? " · 장착 중" : locked ? $" · Lv.{item.ReqLevel}" : "");
                button.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                button.CustomMinimumSize = new(0, 120);
                button.SizeFlagsVertical = SizeFlags.ExpandFill;
                button.AddThemeConstantOverride("icon_max_width", 40);
                button.AddThemeConstantOverride("v_separation", 4);
                button.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 18 : 17);
            }
            grid.AddChild(button);
            string detail = $"현재 장비   ·   {equipped?.Name ?? "미장착"}\n{(equipped == null ? "" : CompareStats(equipped, null) + "\n")}\n선택한 장비\n{line}\n\n" +
                (shop ? $"가격   {item.Price:N0} G\n보유   {prog.Gold:N0} G" : "보유 중인 장비예요.");
            Inspectable(button, item.Name, $"{rank}   ·   Lv.{item.ReqLevel}", detail,
                active || locked || expensive ? action : shop ? "구매 후 장착" : "장비 교체", active || locked || expensive, () =>
            {
                bool ok = prog.TryBuyAndEquip(catalog, item.Key, out string msg);
                if (ok) _flashKey = item.Key;
                AfterTransaction(ok, msg);
            });
        }
        if (!shop)
        {
            int occupied = grid.GetChildCount();
            BagBook.Slots(list, grid);
            if (!OathUi.Touch)
            {
                var first = occupied > 0 ? grid.GetChild<Button>(0) : filters.GetChild<Button>(0);
                var equipped = _flashKey.Length == 0 ? null : grid.GetNodeOrNull<Button>(_flashKey);
                void FocusSlot()
                {
                    grid.SortChildren -= FocusSlot;
                    if (grid.IsVisibleInTree()) (equipped ?? first).GrabFocus();
                }
                grid.SortChildren += FocusSlot;
            }
            if (occupied == 0) _statusLabel.Text = feedback.Length > 0 ? feedback :
                "여기에 표시할 장비가 없어요. 상점에서 장비를 구할 수 있어요. 물약은 누르면 바로 사용해요.";
        }
        else if (grid.GetChildCount() == 0)
        {
            grid.Columns = 1;
            var empty = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            grid.AddChild(empty);
            var art = ItemArt.Picture(ItemArt.Icon("shop"), 88);
            art.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            empty.AddChild(art);
            empty.AddChild(Caption("현재 구매할 수 있는 장비가 없습니다.", "a4b7d9", 16));
        }
    }

    private void AfterTransaction(bool success, string msg)
    {
        if (success)
        {
            GameState.Instance?.SaveCampaignProgress();
            GameState.Instance?.NotifyProgressionChanged();
            ProgressionChanged?.Invoke();
        }
        Refresh(msg);
    }

    private static Label Caption(string text, string color, int size)
    {
        var label = new Label { Text = text };
        label.AddThemeColorOverride("font_color", new Color(color));
        label.AddThemeFontSizeOverride("font_size", OathUi.Touch ? Math.Max(19, size) : size);
        return label;
    }

    private static Button ItemButton(string key, string text, string color, bool disabled)
    {
        var button = new Button
        {
            Icon = ItemArt.Icon(key), TextureFilter = TextureFilterEnum.Nearest,
            Alignment = HorizontalAlignment.Left, IconAlignment = HorizontalAlignment.Left,
            Text = text, Disabled = disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new(0, 84),
        };
        CombatHudController.StyleRpgButton(button, new Color("19243c"), new Color(color));
        button.AddThemeStyleboxOverride("disabled", button.GetThemeStylebox("normal"));
        button.AddThemeColorOverride("font_disabled_color", new Color("a2aec8"));
        var tint = ItemArt.Tint(key);
        foreach (var state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
            button.AddThemeColorOverride($"icon_{state}_color", state == "disabled" ? tint * new Color("dbe1f0") : tint);
        button.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 20 : 17);
        button.ExpandIcon = true;
        button.AddThemeConstantOverride("icon_max_width", OathUi.Touch ? 56 : 44);
        button.AddThemeConstantOverride("h_separation", 10);
        button.AddThemeConstantOverride("line_spacing", 3);
        return button;
    }

    private static string CompareStats(EquipmentDefinition item, EquipmentDefinition? worn)
    {
        var values = new List<string>();
        void Add(string stat, int value, int before, string unit = "")
        {
            if (value == 0 && before == 0) return;
            int diff = value - before;
            string change = worn == null || diff == 0 ? "" : $" ({diff:+0;-0}{unit})";
            values.Add($"{stat} {value}{unit}{change}");
        }
        Add("공격", item.Atk, worn?.Atk ?? 0);
        Add("방어", item.Def, worn?.Def ?? 0);
        Add("체력", item.Hp, worn?.Hp ?? 0);
        Add("치명", item.Crit, worn?.Crit ?? 0, "%");
        return values.Count == 0 ? "추가 효과 없음" : string.Join("  ", values);
    }
}
