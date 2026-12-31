using Godot;

namespace Sertz.Godot.Ui;

public partial class CombatHudController
{
    private Action<bool> _toggleMenu = null!;
    internal bool CloseMenu()
    {
        if (!_dockPanel.Visible) return false;
        _toggleMenu(false);
        return true;
    }
    private void BuildObjectives()
    {
        bool mobile = OathUi.Touch;
        var inset = OathUi.Inset(this);
        var stack = new VBoxContainer { Name = "Objectives" };
        _questPanel = stack;
        AddChild(stack);
        stack.SetAnchorsPreset(LayoutPreset.TopRight);
        stack.OffsetRight = -16 - inset.X;
        stack.OffsetLeft = stack.OffsetRight - (mobile ? 304 : 276);
        stack.OffsetTop = (mobile ? 162 : 188) + inset.Y;
        stack.OffsetBottom = stack.OffsetTop + 1;
        var fold = new Button { Name = "Fold", FocusMode = FocusModeEnum.None, CustomMinimumSize = new(0, 34) };
        OathUi.Button(fold, false, 16);
        stack.AddChild(fold);
        _questSummaryLabel.HorizontalAlignment = HorizontalAlignment.Left;
        _questSummaryLabel.MaxLinesVisible = mobile && inset.Y > 6 ? 2 : 3;
        _questSummaryLabel.AddThemeStyleboxOverride("normal", MakeRpgPanel(OathUi.Ink, OathUi.Edge, 1, 12));
        _questSummaryLabel.AddThemeFontSizeOverride("font_size", mobile ? 19 : 17);
        _questSummaryLabel.AddThemeConstantOverride("outline_size", 0);
        stack.AddChild(_questSummaryLabel);
        void Fold(bool collapsed)
        {
            _folded = collapsed;
            fold.Text = collapsed ? "목표 펼치기  +" : "현재 목표   −";
            _questSummaryLabel.Visible = !collapsed;
        }
        Fold(false);
        fold.Pressed += () => Fold(!_folded);
    }

    private void BuildMenu()
    {
        bool mobile = OathUi.Touch;
        var inset = OathUi.Inset(this);
        _menuButton = new Button { Name = "AdventureMenu", Text = "메뉴", Icon = ItemArt.Icon("book"),
            ExpandIcon = true, FocusMode = FocusModeEnum.None };
        AddChild(_menuButton);
        _menuButton.SetAnchorsPreset(mobile ? LayoutPreset.TopRight : LayoutPreset.BottomRight);
        _menuButton.OffsetRight = -16 - inset.X;
        _menuButton.OffsetLeft = _menuButton.OffsetRight - (mobile ? 124 : 150);
        _menuButton.OffsetTop = mobile ? 16 + inset.Y : -80;
        _menuButton.OffsetBottom = _menuButton.OffsetTop + 64;
        _menuButton.AddThemeConstantOverride("icon_max_width", 36);
        OathUi.Button(_menuButton, true, 22);

        var shade = new ColorRect { Name = "RpgActionDock", Visible = false, Color = new Color("060621b8"),
            ProcessMode = ProcessModeEnum.Always, ZIndex = 8 };
        _dockPanel = shade;
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        shade.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", OathUi.Frame(22));
        center.AddChild(panel);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 18);
        panel.AddChild(box);
        var header = new HBoxContainer();
        box.AddChild(header);
        var title = new Label { Text = "모험 메뉴", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        OathUi.Text(title, 28, OathUi.Gold);
        header.AddChild(title);
        var close = new Button { Text = mobile ? "닫기" : "닫기   Esc", CustomMinimumSize = new(140, 44) };
        OathUi.Button(close);
        header.AddChild(close);
        _campaignActionRow = new GridContainer { Columns = mobile ? 4 : 3 };
        _campaignActionRow.AddThemeConstantOverride("h_separation", 12);
        _campaignActionRow.AddThemeConstantOverride("v_separation", 12);
        box.AddChild(_campaignActionRow);

        void Toggle(bool open)
        {
            if (_dockPanel.Visible == open) return;
            _dockPanel.Visible = open;
            GetTree().Paused = open;
            if (_pad != null) _pad.Visible = !open;
            if (open && !mobile) _campaignActionRow.GetChild<Button>(0).GrabFocus();
        }
        _toggleMenu = Toggle;
        _menuButton.Pressed += () => { if (_campaign) Toggle(true); else PauseRequested?.Invoke(); };
        close.Pressed += () => Toggle(false);
        shade.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } or InputEventScreenTouch { Pressed: false })
                Toggle(false);
        };
        void KeyPress(InputEvent e)
        {
            if (e.IsActionPressed("ui_cancel")) { Toggle(false); GetViewport().SetInputAsHandled(); }
        }
        close.GuiInput += KeyPress;
        Button Entry(string label, string key, string art, Action pressed)
        {
            var b = new Button { Text = mobile ? label : $"{label}   {key}", Icon = ItemArt.Icon(art), ExpandIcon = true,
                CustomMinimumSize = mobile ? new(236, 114) : new(210, 78),
                TextureFilter = TextureFilterEnum.Nearest, VerticalIconAlignment = mobile ? VerticalAlignment.Top : VerticalAlignment.Center,
                IconAlignment = mobile ? HorizontalAlignment.Center : HorizontalAlignment.Left };
            OathUi.Button(b, false, mobile ? 23 : 19);
            b.AddThemeConstantOverride("icon_max_width", mobile ? 52 : 40);
            b.AddThemeConstantOverride("h_separation", 8);
            b.GuiInput += KeyPress;
            b.Pressed += () => { Toggle(false); pressed(); };
            _campaignActionRow.AddChild(b);
            return b;
        }
        Entry("가방", "B", "purse", () => GearMenuButtonPressed?.Invoke());
        Entry("전직", "K", "weapon", () => JobMenuButtonPressed?.Invoke());
        Entry("기억", "N", "book", () => JournalButtonPressed?.Invoke());
        Entry("지도", "M", "oath_frost_finisher_seal", () => WarpButtonPressed?.Invoke());
        Entry("도전", "U", "resonant_executioner_brand", () => ChallengeButtonPressed?.Invoke());
        Entry("유물", "L", "resonant_mirror_step", () => RelicsRequested?.Invoke());
        Entry("상점", "O", "shop", () => ShopRequested?.Invoke());
        _potionButton = Entry("물약", "C", "hp", () => PotionButtonPressed?.Invoke());
        Entry("마을", "H", "ancient_nameless_resonance", () => VillageReturnButtonPressed?.Invoke());
        Entry("교감", "T", "pendant_arcane", () => ActMercyButtonPressed?.Invoke());
        Entry("MMO", "P", "armor", () => MmoHubButtonPressed?.Invoke());
        Entry("설정", "Esc", "resonant_chain_capacitor", () => PauseRequested?.Invoke());
    }
}
