using Godot;
using Sertz.Core.Progression;
using Sertz.Core.World;
using Sertz.Godot.Autoload;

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
        Challenge,
        Ending,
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
    public bool ChallengeUnderway { get; set; }
    public bool InChallenge { get; set; }
    public string ChallengeResult { get; set; } = "";

    private Label _headerLabel = null!;
    private Label _statusLabel = null!;
    private VBoxContainer _contentBox = null!;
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

        var gearTabBtn = new Button { Text = "정비" };
        gearTabBtn.Pressed += () => SwitchTab(MenuTab.GearAndVillage);
        topBar.AddChild(gearTabBtn);

        var challengeTab = new Button { Text = "도전" };
        challengeTab.Pressed += () => SwitchTab(MenuTab.Challenge);
        topBar.AddChild(challengeTab);
        var closeBtn = new Button { Text = "닫기" };
        closeBtn.Pressed += Close;
        topBar.AddChild(closeBtn);
        foreach (var tab in topBar.GetChildren().OfType<Button>())
        {
            tab.CustomMinimumSize = new Vector2(86, 52);
            tab.AddThemeFontSizeOverride("font_size", 19);
            CombatHudController.StyleRpgButton(tab, new Color("1d2341"), new Color("71668a"));
        }

        _statusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        root.AddChild(_statusLabel);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        root.AddChild(scroll);

        _contentBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _contentBox.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_contentBox);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;
        if (@event.IsActionPressed("ui_cancel"))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public void Open(MenuTab tab)
    {
        _activeTab = tab;
        Visible = true;
        GetTree().Paused = true;
        Refresh();
    }

    public void Close()
    {
        Visible = false;
        GetTree().Paused = false;
    }

    private void SwitchTab(MenuTab tab)
    {
        _activeTab = tab;
        Refresh();
    }

    private void Refresh(string feedback = "")
    {
        if (feedback.Length == 0) ((ScrollContainer)_contentBox.GetParent()).ScrollVertical = 0;
        foreach (Node child in _contentBox.GetChildren())
        {
            child.QueueFree();
        }

        var gs = GameState.Instance;
        var catalog = gs?.Catalog;
        if (gs is null || catalog is null) return;

        var prog = gs.Progression;
        var stats = prog.ComputeCombatStats(catalog);
        int invSlots = gs.InventoryPlugin.IsReady ? gs.InventoryPlugin.UsedSlotCount() : prog.OwnedEquipmentKeys.Count;
        _statusLabel.Text = string.IsNullOrEmpty(feedback)
            ? $"Lv.{prog.Level} {stats.ClassName}({stats.ClassTitle}) · 골드 {prog.Gold:N0}G · ATK {stats.Attack} · DEF {stats.Defense} · HP물약 {prog.HpPotions} / MP물약 {prog.MpPotions} · 인벤토리 {invSlots}슬롯"
            : $"{feedback}  |  Lv.{prog.Level} · 골드 {prog.Gold:N0}G";

        switch (_activeTab)
        {
            case MenuTab.Warp:
                _headerLabel.Text = "지역 이동 부적 · 정본 월드맵";
                RenderWarpTab(catalog, prog);
                break;
            case MenuTab.ClassJob:
                _headerLabel.Text = "직업 선택 · 전직관 (5계열 · 35직업)";
                RenderClassTab(catalog, prog);
                break;
            case MenuTab.GearAndVillage:
                _headerLabel.Text = "확정형 장비 상점 · 마을 휴식 및 주민 대화";
                RenderGearAndVillageTab(catalog, prog);
                break;
            case MenuTab.Challenge:
            case MenuTab.Ending:
                RenderJourney(gs, _activeTab == MenuTab.Ending);
                break;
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
        void ActionRow(string text, Action action, bool locked = false)
        {
            var button = new Button { Text = text, Disabled = locked, CustomMinimumSize = new Vector2(0, 54) };
            CombatHudController.StyleRpgButton(button, new Color("1d2542"), new Color("5d6587"));
            button.AddThemeFontSizeOverride("font_size", 19);
            button.Pressed += () => { Close(); action(); };
            _contentBox.AddChild(button);
        }
        var p = gs.Progression;
        var c = gs.Challenges;
        if (ending)
        {
            _headerLabel.Text = "에필로그 · 네오시티";
            Line("기억의 서약", 36, "ffe2a0");
            Line("“이 그림은 과거를 보여줘. 미래를 보여주는 그림은 아니야.”\n리안과 할아버지의 기억 · 그랜드 플레닛 기록 끝", 19, "e1eaff");
            Line($"방문 {p.VisitedStages.Count}구역   ·   격퇴한 보스 {p.DefeatedBossKeys.Count}종   ·   유물 {gs.EquippedRelics.Count}개", 17, "8be3ef");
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
            ActionRow($"무한의 서약 탑   {c.TowerFloor} / 100층     ·     최고 {c.TowerBestFloor}층", () => TowerRequested?.Invoke(), ChallengeUnderway);
            ActionRow($"보스 러시   {c.BossRushIndex + 1} / {gs.Catalog!.Document.Bosses.Count}   ·   {c.GetCurrentBossRushTarget(gs.Catalog)?.Name}     ·     최고 {c.BossRushBest}연전", () => RushRequested?.Invoke(), ChallengeUnderway);
            ActionRow("다음 난이도로 변경", () => { TierRequested?.Invoke(); Open(MenuTab.Challenge); }, ChallengeUnderway);
            ActionRow("망토 · 날개 · 왕관 바꾸기", () => AccessoryRequested?.Invoke());
            if (InChallenge) ActionRow("본편으로 돌아가기", () => StageWarpRequested?.Invoke(p.CurrentStageId));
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
                Text = $"현재 직업: {cur.Name} [{cur.Title}] ({cur.Tier}차)\n{cur.Desc}\n스킬: {string.Join(" · ", cur.Skills)}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            _contentBox.AddChild(info);
        }

        if (cur is null || cur.Tier == 1)
        {
            var baseHeader = new Label { Text = "■ 1차 기본 계열 전환 (Lv.1~9 자유 전환)" };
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
                    Text = $"{def.Name} ({def.Title})",
                    Disabled = prog.ClassKey == def.Key,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                };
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
            Text = nextOptions.Count > 0 ? "■ 다음 전직 분기" : "■ 최종 5차 전직에 도달했습니다",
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
                    Refresh($"{opt.Name}({opt.Title}) 전직 완료!");
                }
            };
            _contentBox.AddChild(btn);
        }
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

        // 물약 구매
        var potHeader = new Label { Text = "■ 보급 물약 (확정 가격)" };
        potHeader.AddThemeFontSizeOverride("font_size", 17);
        _contentBox.AddChild(potHeader);

        var potRow = new HBoxContainer();
        potRow.AddThemeConstantOverride("separation", 8);
        _contentBox.AddChild(potRow);

        foreach (var con in catalog.Document.Consumables)
        {
            var btn = new Button
            {
                Text = $"{con.Name} ({con.Price:N0}G)",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            string key = con.keySafe();
            btn.Pressed += () =>
            {
                prog.TryBuyPotion(catalog, key, out string msg);
                GameState.Instance?.SaveCampaignProgress();
                GameState.Instance?.NotifyProgressionChanged();
                ProgressionChanged?.Invoke();
                Refresh(msg);
            };
            potRow.AddChild(btn);
        }

        // 확정형 장비 (무기·방어구·장신구)
        foreach (var (kind, label) in new[] { ("weapon", "무기"), ("armor", "방어구"), ("accessory", "장신구") })
        {
            var eqHeader = new Label { Text = $"■ {label} (실패·파괴 없는 확정 제작/구매)" };
            eqHeader.AddThemeFontSizeOverride("font_size", 17);
            _contentBox.AddChild(eqHeader);

            var items = catalog.Document.Equipment
                .Where(e => e.Kind == kind && e.ReqLevel <= prog.Level + 15)
                .Take(6)
                .ToList();

            foreach (var item in items)
            {
                bool equipped = item.Key == prog.EquippedWeaponKey
                    || item.Key == prog.EquippedArmorKey
                    || item.Key == prog.EquippedAccessoryKey;
                bool owned = prog.OwnedEquipmentKeys.Contains(item.Key);
                string statText = $"공격+{item.Atk} 방어+{item.Def} HP+{item.Hp} 치명+{item.Crit}%";
                string action = equipped ? "[장착 중]" : owned ? "[장착]" : $"[{item.Price:N0}G]";

                var btn = new Button
                {
                    Text = $"{action} {item.Name} (Lv.{item.ReqLevel}) · {statText}",
                    Disabled = equipped,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                };
                string key = item.Key;
                btn.Pressed += () =>
                {
                    prog.TryBuyAndEquip(catalog, key, out string msg);
                    GameState.Instance?.SaveCampaignProgress();
                    GameState.Instance?.NotifyProgressionChanged();
                    ProgressionChanged?.Invoke();
                    Refresh(msg);
                };
                _contentBox.AddChild(btn);
            }
        }
    }
}

internal static class ConsumableKeyExt
{
    public static string keySafe(this ConsumableDefinition c) => c.Key;
}
