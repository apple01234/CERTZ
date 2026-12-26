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
    private string _gearFilter = "";
    private string _flashKey = "";
    private readonly Dictionary<MenuTab, Button> _tabs = new();
    private MenuTab _activeTab = MenuTab.Warp;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var backdrop = new ColorRect { Color = new Color(0.03f, 0.04f, 0.08f, 0.80f) };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(976, 608) };
        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.06f, 0.125f, 0.96f),
            BorderColor = new Color("d8b26a"),
            ShadowColor = new Color(0, 0, 0, 0.65f),
            ShadowSize = 14,
        };
        panelStyle.SetBorderWidthAll(2);
        panelStyle.SetCornerRadiusAll(10);
        panel.AddThemeStyleboxOverride("panel", panelStyle);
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
        _headerLabel.AddThemeFontSizeOverride("font_size", 22);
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
        var closeBtn = new Button { Text = "닫기" };
        closeBtn.Pressed += Close;
        topBar.AddChild(closeBtn);
        _tabs[MenuTab.Warp] = warpTabBtn;
        _tabs[MenuTab.ClassJob] = jobTabBtn;
        _tabs[MenuTab.GearAndVillage] = gearTabBtn;
        _tabs[MenuTab.Shop] = shopTab;
        _tabs[MenuTab.Relics] = relicTab;
        _tabs[MenuTab.Challenge] = challengeTab;
        foreach (var (button, shortcut) in new[] { (warpTabBtn, "M"), (jobTabBtn, "K"), (gearTabBtn, "B / I"), (shopTab, "O"), (relicTab, "L"), (challengeTab, "U"), (closeBtn, "Esc") })
            button.TooltipText = $"{button.Text}   [{shortcut}]";
        foreach (var tab in topBar.GetChildren().OfType<Button>())
        {
            tab.CustomMinimumSize = new Vector2(79, 48);
            tab.AddThemeFontSizeOverride("font_size", 19);
            CombatHudController.StyleRpgButton(tab, new Color("1d2341"), new Color("71668a"));
        }

        _statusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        root.AddChild(_statusLabel);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        root.AddChild(scroll);

        _contentBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _contentBox.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_contentBox);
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
            if (_activeTab == MenuTab.Wardrobe) SwitchTab(MenuTab.GearAndVillage);
            else Close();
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
        if (_tabs.TryGetValue(tab, out var button)) button.GrabFocus();
    }

    public void Close()
    {
        if (_activeTab == MenuTab.Wardrobe) ClearContent();
        Visible = false;
        GetTree().Paused = false;
    }

    private void SwitchTab(MenuTab tab, string feedback = "")
    {
        _gearFilter = "";
        _activeTab = tab;
        Refresh(feedback);
        if (_tabs.TryGetValue(tab, out var button)) button.GrabFocus();
    }

    private void ClearContent()
    {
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
            CombatHudController.StyleRpgButton(tab, new Color(selected ? "473620" : "1d2341"), new Color(selected ? "edbe69" : "71668a"));
        }
        switch (_activeTab)
        {
            case MenuTab.Wardrobe:
                RenderWardrobe(gs);
                break;
            case MenuTab.Warp:
                _headerLabel.Text = "지역 이동 부적 · 정본 월드맵";
                RenderWarpTab(catalog, prog);
                break;
            case MenuTab.ClassJob:
                _headerLabel.Text = "직업 선택 · 전직관 (5계열 · 35직업)";
                RenderClassTab(catalog, prog);
                break;
            case MenuTab.GearAndVillage:
            case MenuTab.Shop:
                bool shop = _activeTab == MenuTab.Shop;
                _headerLabel.Text = shop ? "장비 상점" : "가방  ·  장비와 물약";
                _statusLabel.Text = feedback.Length > 0 ? feedback :
                    shop ? "구매하면 즉시 장착합니다. 괄호 안은 현재 장비와의 차이입니다." :
                           "보유한 장비는 무료로 교체할 수 있습니다. 물약을 선택하면 바로 사용합니다.";
                RenderGearAndVillageTab(catalog, prog);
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
        _headerLabel.Text = $"유물   ·   장착 {count}/{RelicLoadout.Capacity}   ·   수집 {gs.UnlockedRelicIds.Count}/{RelicCatalog.All.Count}";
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
        _contentBox.AddChild(summary);

        foreach (var relic in RelicCatalog.All.Where(r => gs.UnlockedRelicIds.Contains(r.Id)))
        {
            bool equipped = profile.Equipped.Contains(relic);
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 12);
            _contentBox.AddChild(row);
            var action = new Button
            {
                Text = equipped ? "해제" : full ? "빈 칸 필요" : "장착",
                Disabled = locked || (!equipped && full),
                CustomMinimumSize = new Vector2(126, 62),
            };
            action.AccessibilityName = $"{relic.Name} {action.Text}";
            CombatHudController.StyleRpgButton(action, new Color("1d2542"), new Color(equipped ? "ecc779" : "6d8ba6"));
            var picture = ItemArt.Picture(ItemArt.Icon(relic.Id), 64);
            row.AddChild(picture);
            if (_flashKey == relic.Id) ItemArt.Flash(picture);
            row.AddChild(action);
            string tags = string.Join(" · ", relic.Tags.Select(RelicCatalog.TagDisplayName));
            var info = new Label
            {
                Text = $"{(equipped ? "[장착 중]" : "[보관]")} {relic.Name}   ·   {tags}\n{relic.RuleSummary}   /   {relic.TradeoffSummary}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            if (equipped) info.AddThemeColorOverride("font_color", new Color("ffe2a0"));
            row.AddChild(info);
            action.Pressed += () =>
            {
                if (action.Disabled || !gs.ToggleRelic(relic)) return;
                ProgressionChanged?.Invoke();
                if (!equipped) _flashKey = relic.Id;
                Refresh($"{relic.Name} {(equipped ? "해제" : "장착")}");
            };
        }
    }

    private void RenderJourney(GameState gs, bool ending)
    {
        void Line(string text, int size, string color)
        {
            var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", new Color(color));
            _contentBox.AddChild(label);
        }
        void ActionRow(string text, Action action, bool locked = false, string art = "book")
        {
            var button = new Button { Text = text, Disabled = locked, CustomMinimumSize = new Vector2(0, 54) };
            CombatHudController.StyleRpgButton(button, new Color("1d2542"), new Color("5d6587"));
            button.Icon = ItemArt.Icon(art);
            button.TextureFilter = TextureFilterEnum.Nearest;
            button.AddThemeConstantOverride("icon_max_width", 42);
            button.AddThemeConstantOverride("h_separation", 14);
            button.AddThemeFontSizeOverride("font_size", 19);
            button.Pressed += () => { Close(); action(); };
            _contentBox.AddChild(button);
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
            gs.SaveCampaignProgress();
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

            var grid = new GridContainer { Columns = 2 };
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
                btn.Pressed += () =>
                {
                    Close();
                    StageWarpRequested?.Invoke(targetId);
                };
                grid.AddChild(btn);
            }
        }

        // 선택 수련 원정 (본편 입장과 독립)
        var trainHeader = new Label { Text = "■ 선택 수련 원정 (본편 서사·진행과 독립)" };
        trainHeader.AddThemeFontSizeOverride("font_size", 17);
        _contentBox.AddChild(trainHeader);

        var trainGrid = new GridContainer { Columns = 2 };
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
            CustomMinimumSize = new Vector2(0, 310),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        var frameStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.05f, 0.11f, 1f),
            BorderColor = new Color("d8b26a"),
        };
        frameStyle.SetBorderWidthAll(2);
        frameStyle.SetCornerRadiusAll(8);
        mapFrame.AddThemeStyleboxOverride("panel", frameStyle);
        _contentBox.AddChild(mapFrame);

        var mapRoot = new Control
        {
            CustomMinimumSize = new Vector2(820, 304),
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
        if (ResourceLoader.Exists("res://assets/ui/world_map_sertz.jpg"))
        {
            mapImg.Texture = ResourceLoader.Load<Texture2D>("res://assets/ui/world_map_sertz.jpg");
        }
        mapRoot.AddChild(mapImg);

        // Pin definitions aligned with the painted landmarks in world_map_sertz.jpg
        (string Title, string StageId, float Rx, float Ry, string ColorHex)[] pins =
        [
            ("시작 마을", "village", 0.22f, 0.74f, "ffe48a"),
            ("라일락 1~5장", "lilacworld1x1", 0.36f, 0.65f, "d9a8ff"),
            ("라일락 성채", "lilacworld6x1", 0.52f, 0.43f, "ffd27d"),
            ("스타게이트", "dlcstargate1", 0.24f, 0.25f, "66e3ff"),
            ("네오시티", "dlcneocity1", 0.12f, 0.27f, "74b8ff"),
            ("프라이즈프리즈마", "dlcprisma1", 0.33f, 0.15f, "f09eff"),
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
                Text = isCurrent ? $"★ {title}" : (unlocked ? $"✦ {title}" : $"🔒 {title}"),
                Disabled = !unlocked,
                FocusMode = FocusModeEnum.None,
                TooltipText = unlocked ? $"{title}(으)로 즉시 이동" : "라일락 월드 진행 후 개방됩니다",
            };
            pinBtn.AnchorLeft = rx;
            pinBtn.AnchorRight = rx;
            pinBtn.AnchorTop = ry;
            pinBtn.AnchorBottom = ry;
            pinBtn.OffsetLeft = -66;
            pinBtn.OffsetRight = 66;
            pinBtn.OffsetTop = -15;
            pinBtn.OffsetBottom = 15;
            pinBtn.AddThemeFontSizeOverride("font_size", 12);

            var pinStyle = new StyleBoxFlat
            {
                BgColor = isCurrent ? new Color(0.18f, 0.12f, 0.04f, 0.94f) : new Color(0.05f, 0.07f, 0.15f, 0.88f),
                BorderColor = isCurrent ? new Color("ffe48a") : (unlocked ? new Color(hex) : new Color("5a6070")),
            };
            pinStyle.SetBorderWidthAll(2);
            pinStyle.SetCornerRadiusAll(12);
            pinBtn.AddThemeStyleboxOverride("normal", pinStyle);
            pinBtn.AddThemeStyleboxOverride("hover", pinStyle);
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

    private void RenderClassTab(WorldCatalog catalog, CharacterProgression prog)
    {
        var cur = catalog.FindClass(prog.ClassKey);
        if (cur is not null)
        {
            var info = new Label
            {
                Text = $"{cur.Name} [{cur.Title}] ({cur.Tier}차) · {FamilyStyle.For(cur.Family).Hint}\n열상 → 낙인 → 기폭으로 초신성 · 출혈 또는 낙인 적에게 일섬은 확정 치명타\n기술 피해 ×{cur.SkillMult:0.##} · 재사용 시간 ×{cur.CdMult:0.##} · 보스 피해 +{cur.TotalBossDmgPct}%",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            _contentBox.AddChild(info);
        }

        if (cur is null || cur.Tier == 1)
        {
            var baseHeader = new Label { Text = "■ 1차 기본 계열 전환 (첫 전직 전까지 자유 전환)" };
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
                        "ranger" => "Q·E 사거리 +70",
                        "mage" => "Q 냉기",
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
                    Disabled = prog.ClassKey == def.Key,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                };
                CombatHudController.StyleRpgButton(btn, new Color("19243c"), new Color("6faadd"));
                btn.AddThemeFontSizeOverride("font_size", 16);
                btn.AddThemeStyleboxOverride("disabled", CombatHudController.MakeRpgPanel(new Color("3b3126"), new Color("e9b769"), 2, 6, 6));
                btn.AddThemeColorOverride("font_disabled_color", new Color("ffe1ac"));
                btn.AddThemeColorOverride("icon_disabled_color", Colors.White);
                string key = def.Key;
                btn.Pressed += () =>
                {
                    if (prog.TrySwitchBaseFamily(catalog, key))
                    {
                        GameState.Instance?.SaveCampaignProgress();
                        GameState.Instance?.NotifyProgressionChanged();
                        ProgressionChanged?.Invoke();
                        Refresh($"{def.Name} 계열로 전환했어요.");
                    }
                };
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
                Text = $"{opt.Name} [{opt.Title}] · 요구 Lv.{opt.ReqLevel} · 공격 +{opt.TotalAtkPct}% · HP +{opt.TotalHpAdd} · 보스피해 +{opt.TotalBossDmgPct}%",
                Disabled = !can,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            string key = opt.Key;
            btn.Pressed += () =>
            {
                if (prog.TryPromote(catalog, key))
                {
                    GameState.Instance?.SaveCampaignProgress();
                    GameState.Instance?.NotifyProgressionChanged();
                    ProgressionChanged?.Invoke();
                    AudioManager.Instance?.PlaySaveStarChime();
                    Refresh($"{opt.Name}({opt.Title}) 전직 완료!");
                }
            };
            _contentBox.AddChild(btn);
        }
    }

    private void RenderWardrobe(GameState gs)
    {
        _headerLabel.Text = "가방  ·  전투 외형";
        _statusLabel.Text = "전투 모습만 바뀌어요. 직업과 능력치, 이야기 속 인물은 그대로예요.";
        var layout = new HBoxContainer { Name = "Wardrobe" };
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
                TextureFilter = TextureFilterEnum.Linear,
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

    private void RenderGearAndVillageTab(WorldCatalog catalog, CharacterProgression prog)
    {
        var currentStage = catalog.FindStage(prog.CurrentStageId);
        if (currentStage is not null && currentStage.IsVillage)
        {
            var vHeader = new Label { Text = $"■ {currentStage.Name} — 휴식 및 주민 대화" };
            vHeader.AddThemeFontSizeOverride("font_size", 17);
            _contentBox.AddChild(vHeader);

            var vRow = new HBoxContainer();
            vRow.AddThemeConstantOverride("separation", 8);
            _contentBox.AddChild(vRow);

            var restBtn = new Button { Text = "여관 무료 휴식 (HP/검기 회복)" };
            restBtn.Pressed += () =>
            {
                VillageRestRequested?.Invoke();
                Refresh("여관에서 체력을 완전히 회복했어요.");
            };
            vRow.AddChild(restBtn);

            foreach (var npc in currentStage.VillageNpcs)
            {
                var npcBtn = new Button { Text = $"대화: {npc.Name}" };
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
        var layout = new HBoxContainer { CustomMinimumSize = new Vector2(0, currentStage?.IsVillage == true ? 382 : 460) };
        layout.AddThemeConstantOverride("separation", 16);
        _contentBox.AddChild(layout);

        var side = new VBoxContainer { CustomMinimumSize = new Vector2(252, 0) };
        layout.AddChild(side);
        side.AddThemeConstantOverride("separation", 8);
        var profile = new HBoxContainer();
        profile.AddThemeConstantOverride("separation", 10);
        side.AddChild(profile);
        profile.AddChild(ItemArt.Picture(shop ? ItemArt.Icon("shop") : GameState.Instance!.Look.Face, 76));
        var identity = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        profile.AddChild(identity);
        identity.AddChild(Caption($"{GameState.Instance!.Look.Name}  Lv.{prog.Level}  {stats.ClassName}", "f4f6ff", 17));
        var wallet = new HBoxContainer();
        wallet.AddChild(ItemArt.Picture(ItemArt.Icon("purse"), 32));
        wallet.AddChild(Caption($"{prog.Gold:N0} G", "ffcf78", 19));
        identity.AddChild(wallet);
        if (!shop)
        {
            bool touch = VirtualTouchControls.Enabled;
            var change = new Button { Text = "전투 외형 변경", CustomMinimumSize = new(0, touch ? 68 : 48) };
            change.AddThemeFontSizeOverride("font_size", touch ? 22 : 18);
            CombatHudController.StyleRpgButton(change, new Color("352959"), new Color("be9aee"));
            change.Pressed += () => SwitchTab(MenuTab.Wardrobe);
            side.AddChild(change);
        }
        side.AddChild(Caption($"공격 {stats.Attack}     방어 {stats.Defense}     HP {hero?.MaxHp ?? stats.MaxHp}", "99e1e8", 16));
        side.AddChild(new HSeparator());
        string EquippedKey(string kind) => kind switch
        {
            "weapon" => prog.EquippedWeaponKey,
            "armor" => prog.EquippedArmorKey,
            _ => prog.EquippedAccessoryKey,
        };
        (string Id, string Label)[] slots = [("weapon", "무기"), ("armor", "방어구"), ("accessory", "장신구")];
        foreach (var (id, label) in slots)
        {
            var item = catalog.FindEquipment(EquippedKey(id));
            var row = new HBoxContainer();
            side.AddChild(row);
            row.AddThemeConstantOverride("separation", 10);
            var art = ItemArt.Picture(ItemArt.Icon(item?.Key ?? id), 64, item == null);
            if (item != null) art.SelfModulate = ItemArt.Tint(item.Key);
            row.AddChild(art);
            if (item?.Key == _flashKey) ItemArt.Flash(art);
            var title = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            row.AddChild(title);
            title.AddChild(Caption(label, "9aabce", 14));
            title.AddChild(Caption(item?.Name ?? "미장착", item == null ? "8190ac" : "ffe0a1", 15));
        }
        side.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        var swap = new Button
        {
            Text = shop ? "내 가방 보기" : "상점 가기",
            Icon = shop ? GD.Load<Texture2D>("res://tiles/backpack_LVL_03.png") : ItemArt.Icon("shop"),
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new(0, 48),
        };
        swap.AddThemeConstantOverride("icon_max_width", 36);
        CombatHudController.StyleRpgButton(swap, new Color("392f25"), new Color("cd9c57"));
        swap.Pressed += () => SwitchTab(shop ? MenuTab.GearAndVillage : MenuTab.Shop);
        side.AddChild(swap);

        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 10);
        layout.AddChild(right);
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
            CombatHudController.StyleRpgButton(tab, new Color(_gearFilter == id ? "234050" : "182039"),
                new Color(_gearFilter == id ? "79d3d8" : "425575"));
            filters.AddChild(tab);
            tab.Pressed += () => { _gearFilter = id; Refresh(); };
        }

        var list = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, FollowFocus = true,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        right.AddChild(list);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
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
            var button = ItemButton(item.Key, $"{item.Name}\n{line}\n{rank}   {action}", active ? "eac375" : accent,
                active || locked || expensive);
            button.AccessibilityName = $"{item.Name} {line} {action}";
            button.TooltipText = $"{item.Name}   Lv.{item.ReqLevel}\n{line}\n{(shop ? $"가격 {item.Price:N0} G" : action)}";
            grid.AddChild(button);
            button.Pressed += () =>
            {
                bool ok = prog.TryBuyAndEquip(catalog, item.Key, out string msg);
                if (ok) _flashKey = item.Key;
                AfterTransaction(ok, msg);
            };
        }
        if (grid.GetChildCount() == 0)
        {
            var empty = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsVertical = SizeFlags.ExpandFill };
            grid.AddChild(empty);
            var art = ItemArt.Picture(ItemArt.Icon("shop"), 88);
            art.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            empty.AddChild(art);
            empty.AddChild(Caption(shop ? "현재 구매할 수 있는 장비가 없습니다." : "보유 장비가 없습니다. 상점에서 장비를 골라 보세요.", "a4b7d9", 16));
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
        label.AddThemeFontSizeOverride("font_size", size);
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
        button.AddThemeFontSizeOverride("font_size", 16);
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
