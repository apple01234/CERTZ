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
    }

    public event Action<string>? StageWarpRequested;
    public event Action<TrainingRegionDefinition>? TrainingRequested;
    public event Action<VillageNpcDefinition>? VillageNpcTalkRequested;
    public event Action? VillageRestRequested;
    public event Action? ProgressionChanged;

    private Label _headerLabel = null!;
    private Label _statusLabel = null!;
    private VBoxContainer _contentBox = null!;
    private MenuTab _activeTab = MenuTab.Warp;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;
        SetAnchorsPreset(LayoutPreset.FullRect);

        var backdrop = new ColorRect { Color = new Color(0.03f, 0.04f, 0.08f, 0.80f) };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(820, 520) };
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

        var warpTabBtn = new Button { Text = "이동 부적 (M)" };
        warpTabBtn.Pressed += () => SwitchTab(MenuTab.Warp);
        topBar.AddChild(warpTabBtn);

        var jobTabBtn = new Button { Text = "직업 · 전직 (K)" };
        jobTabBtn.Pressed += () => SwitchTab(MenuTab.ClassJob);
        topBar.AddChild(jobTabBtn);

        var gearTabBtn = new Button { Text = "장비 · 마을 정비 (B)" };
        gearTabBtn.Pressed += () => SwitchTab(MenuTab.GearAndVillage);
        topBar.AddChild(gearTabBtn);

        var closeBtn = new Button { Text = "닫기 (ESC)" };
        closeBtn.Pressed += Close;
        topBar.AddChild(closeBtn);

        _statusLabel = new Label { Text = "" };
        root.AddChild(_statusLabel);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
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
        foreach (Node child in _contentBox.GetChildren())
        {
            child.QueueFree();
        }

        var gs = GameState.Instance;
        var catalog = gs?.Catalog;
        if (gs is null || catalog is null) return;

        var prog = gs.Progression;
        var stats = prog.ComputeCombatStats(catalog);
        _statusLabel.Text = string.IsNullOrEmpty(feedback)
            ? $"Lv.{prog.Level} {stats.ClassName}({stats.ClassTitle}) · 골드 {prog.Gold:N0}G · 공격력 {stats.Attack} · 방어력 {stats.Defense} · HP물약 {prog.HpPotions} / MP물약 {prog.MpPotions}"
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
        }
    }

    private void RenderWarpTab(WorldCatalog catalog, CharacterProgression prog)
    {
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
