using Godot;
using Sertz.Core.Combat;
using Sertz.Core.Narrative;
using Sertz.Core.World;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// 판타지 MMORPG 스타일 전투 HUD + 정본 캠페인 도크 (ControllerIcons 연동):
/// - 좌측 상단: 골드 프레임 하루 초상화 + 레벨 배지 + HP/검기/공명 게이지 + 골드
/// - 중앙 상단: 현재 정본 구역 배너·퀘스트 요약·포털/상호작용 버튼·레이드 보스 바
/// - 우측 상단(미니맵 하단): 보유 유물 요약
/// - 하단 중앙: 원소 테두리 4스킬 핫바(ControllerIcons 자동 전환) + RPG 기능 도크(가방·전직·기억·지도·물약·마을·교감·MMO)
/// </summary>
public partial class CombatHudController : Control
{
    public event Action? WarpButtonPressed;
    public event Action? ChallengeButtonPressed;
    public event Action? JobMenuButtonPressed;
    public event Action? GearMenuButtonPressed;
    public event Action? PotionButtonPressed;
    public event Action? VillageReturnButtonPressed;
    public event Action? ForwardPortalButtonPressed;
    public event Action? ActMercyButtonPressed;
    public event Action? JournalButtonPressed;
    public event Action? MmoHubButtonPressed;
    public event Action? PauseRequested;

    private ProgressBar _hpBar = null!;
    private Label _hpLabel = null!;
    private ProgressBar _auraBar = null!;
    private ProgressBar _resonanceBar = null!;
    private Label _jobLabel = null!;
    private Label _levelBadgeLabel = null!;
    private Label _waveLabel = null!;
    private Label _relicSummaryLabel = null!;

    private Label _skill1Label = null!;
    private Label _skill2Label = null!;
    private Label _skill3Label = null!;
    private Label _skill4Label = null!;
    private readonly List<(TextureRect IconRect, PanelContainer Card, string ActionPath, Color Accent)> _skillSlots = [];
    private readonly List<(Button Button, string IconPath)> _iconButtons = [];

    private PanelContainer _bossPanel = null!;
    private Label _bossNameLabel = null!;
    private ProgressBar _bossHpBar = null!;
    private Label _bossPatternLabel = null!;

    private PanelContainer _synergyBanner = null!;
    private Label _synergyTitleLabel = null!;
    private Label _synergySubLabel = null!;
    private float _bannerTimer;
    private Label? _comboLabel;
    private int _comboCount;
    private float _comboDecayTimer;

    private TextureRect? _battlePortrait;
    private ShaderMaterial? _battlePortraitMat;
    private int _lastHp = -1;
    private float _portraitTime;
    private float _portraitPulse;
    private float _portraitSway;
    private float _portraitHurtTimer;
    private Live2DCharacterProfile _portraitProfile = null!;

    private Label _questSummaryLabel = null!;
    private Button _portalButton = null!;
    private string _portalLabel = "", _interaction = "";
    private Button _potionButton = null!;
    private PanelContainer _dockPanel = null!;
    private HBoxContainer _campaignActionRow = null!;
    private Callable _inputTypeChangedCallable;

    public override void _Ready()
    {
        _hpBar = GetNode<ProgressBar>("TopLeft/VBox/HpBar");
        _hpLabel = GetNode<Label>("TopLeft/VBox/HpLabel");
        _auraBar = GetNode<ProgressBar>("TopLeft/VBox/AuraBar");
        _resonanceBar = GetNode<ProgressBar>("TopLeft/VBox/ResonanceBar");
        _jobLabel = GetNode<Label>("TopLeft/VBox/JobLabel");
        _waveLabel = GetNode<Label>("TopCenter/WaveLabel");
        _relicSummaryLabel = GetNode<Label>("TopRight/VBox/RelicSummaryLabel");

        _skill1Label = GetNode<Label>("BottomCenter/Skills/Skill1");
        _skill2Label = GetNode<Label>("BottomCenter/Skills/Skill2");
        _skill3Label = GetNode<Label>("BottomCenter/Skills/Skill3");
        _skill4Label = GetNode<Label>("BottomCenter/Skills/Skill4");

        _bossPanel = GetNode<PanelContainer>("TopCenter/BossPanel");
        _bossNameLabel = GetNode<Label>("TopCenter/BossPanel/VBox/BossName");
        _bossHpBar = GetNode<ProgressBar>("TopCenter/BossPanel/VBox/BossHpBar");
        _bossPatternLabel = GetNode<Label>("TopCenter/BossPanel/VBox/BossPattern");

        _synergyBanner = GetNode<PanelContainer>("SynergyBanner");
        _synergyTitleLabel = GetNode<Label>("SynergyBanner/VBox/Title");
        _synergySubLabel = GetNode<Label>("SynergyBanner/VBox/Subtitle");

        _bossPanel.Visible = false;
        _synergyBanner.Visible = false;

        UpgradeFantasyHudChrome();
        BuildCampaignBar();
        BuildComboCounter();
        if (SaveManager.Instance is { } saves)
        {
            saves.WriteStatusChanged += DisplaySaveStatus;
            DisplaySaveStatus(!saves.LastWriteFailed);
        }
        if (VirtualTouchControls.Enabled)
        {
            var pad = new VirtualTouchControls { Name = "VirtualTouchControls" };
            AddChild(pad);
            pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        RefreshControllerIcons();

        var ci = ControllerIconHelper.GetAutoload(this);
        if (ci is not null)
        {
            _inputTypeChangedCallable = Callable.From<int, int>((_, _) => RefreshControllerIcons());
            if (!ci.IsConnected("input_type_changed", _inputTypeChangedCallable))
                ci.Connect("input_type_changed", _inputTypeChangedCallable);
        }

        if (GameState.Instance is not null)
        {
            GameState.Instance.WaveChanged += SetWave;
            GameState.Instance.SynergyTriggered += OnSynergyTriggered;
            GameState.Instance.RelicProfileUpdated += RefreshRelicSummary;
            GameState.Instance.ProgressionUpdated += RefreshCampaignBar;
        }

        RefreshRelicSummary();
        RefreshCampaignBar();
    }

    private void SetWave(int number, string title) => _waveLabel.Text = title;

    private void DisplaySaveStatus(bool saved) => GetNode<Label>("TopCenter/SaveWarning").Visible = !saved;

    public override void _ExitTree()
    {
        if (SaveManager.Instance is { } saves) saves.WriteStatusChanged -= DisplaySaveStatus;
        var ci = ControllerIconHelper.GetAutoload(this);
        if (ci is not null && _inputTypeChangedCallable.Target is not null && ci.IsConnected("input_type_changed", _inputTypeChangedCallable))
        {
            ci.Disconnect("input_type_changed", _inputTypeChangedCallable);
        }

        if (GameState.Instance is not { } gs) return;
        gs.WaveChanged -= SetWave;
        gs.SynergyTriggered -= OnSynergyTriggered;
        gs.RelicProfileUpdated -= RefreshRelicSummary;
        gs.ProgressionUpdated -= RefreshCampaignBar;
    }

    private void UpgradeFantasyHudChrome()
    {
        // 1) Top-Left Character Portrait + Gold-Rimmed Status Card
        var topLeft = GetNode<PanelContainer>("TopLeft");
        topLeft.OffsetLeft = 14;
        topLeft.OffsetTop = 14;
        topLeft.OffsetRight = 382;
        topLeft.OffsetBottom = 132;
        topLeft.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.055f, 0.065f, 0.13f, 0.92f), new Color("d8b26a"), 2, 8));

        var oldVBox = GetNode<VBoxContainer>("TopLeft/VBox");
        topLeft.RemoveChild(oldVBox);

        var row = new HBoxContainer { Name = "PortraitRow" };
        row.AddThemeConstantOverride("separation", 10);
        topLeft.AddChild(row);

        var portraitFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(74, 74),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        portraitFrame.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.11f, 0.08f, 0.18f, 0.98f), new Color("f4cb78"), 2, 8, 3));
        row.AddChild(portraitFrame);

        var portraitStack = new Control { CustomMinimumSize = new Vector2(68, 68) };
        portraitFrame.AddChild(portraitStack);

        var activeLook = GameState.Instance!.Look;
        var portrait = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Linear,
            Texture = activeLook.Face,
            PivotOffset = new Vector2(34, 34),
            Name = "BattlePortrait",
        };
        _battlePortrait = portrait;
        _portraitProfile = Live2DCharacterProfile.For(activeLook.Id);
        if (ResourceLoader.Exists("res://assets/shaders/live2d_portrait.gdshader"))
        {
            _battlePortraitMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/live2d_portrait.gdshader") };
            _battlePortraitMat.SetShaderParameter("rim_color", _portraitProfile.RimColor);
            _battlePortraitMat.SetShaderParameter("rim_strength", 0.30f);
            portrait.Material = _battlePortraitMat;
        }
        portraitStack.AddChild(portrait);
        portrait.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var lvBg = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
        };
        lvBg.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.08f, 0.06f, 0.14f, 0.94f), new Color("f4cb78"), 1, 4, 2));
        lvBg.SetAnchorsPreset(LayoutPreset.CenterBottom);
        lvBg.OffsetLeft = -24;
        lvBg.OffsetTop = -15;
        lvBg.OffsetRight = 24;
        lvBg.OffsetBottom = 2;
        _levelBadgeLabel = new Label
        {
            Text = "Lv.1",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _levelBadgeLabel.AddThemeFontSizeOverride("font_size", 11);
        _levelBadgeLabel.AddThemeColorOverride("font_color", new Color("ffe48a"));
        lvBg.AddChild(_levelBadgeLabel);
        portraitStack.AddChild(lvBg);

        oldVBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(oldVBox);

        // 2) Top-Right Relic Summary sits cleanly beneath the Top-Right Gold Minimap
        var topRight = GetNode<PanelContainer>("TopRight");
        topRight.OffsetLeft = -236;
        topRight.OffsetTop = 194;
        topRight.OffsetRight = -16;
        topRight.OffsetBottom = 248;
        topRight.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.055f, 0.065f, 0.13f, 0.86f), new Color("c9a55c"), 2, 6, 8));

        // 3) Boss Raid Bar (Crimson-Gold Frame)
        _bossPanel.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.14f, 0.03f, 0.07f, 0.94f), new Color("ff5c72"), 2, 8, 10));
        _bossNameLabel.AddThemeFontSizeOverride("font_size", 17);
        _bossNameLabel.AddThemeColorOverride("font_color", new Color("ffe8b8"));
        _bossPatternLabel.AddThemeFontSizeOverride("font_size", 16);
        _bossPatternLabel.AddThemeColorOverride("font_color", new Color("ffc4d0"));

        // 4) Bottom-Center Elemental Skill Cards with AAA Skill Art + ControllerIcons Badge
        var bottomCenter = GetNode<PanelContainer>("BottomCenter");
        bottomCenter.OffsetLeft = -286;
        bottomCenter.OffsetTop = -145;
        bottomCenter.OffsetRight = 286;
        bottomCenter.OffsetBottom = -79;
        bottomCenter.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.045f, 0.055f, 0.115f, 0.90f), new Color("c8a45c"), 2, 8, 6));

        var skillsRow = GetNode<HBoxContainer>("BottomCenter/Skills");
        skillsRow.AddThemeConstantOverride("separation", 8);

        (Label Label, string Action, Color Accent, string ArtPath)[] defs =
        [
            (_skill1Label, "skill_1", new Color("ff6b4a"), "res://assets/ui/phaser_skill_crimson.webp"),
            (_skill2Label, "skill_2", new Color("5ad2ff"), "res://assets/ui/phaser_skill_starlight.webp"),
            (_skill3Label, "skill_3", new Color("c77dff"), "res://assets/ui/phaser_skill_resonance.webp"),
            (_skill4Label, "skill_4", new Color("ffd166"), "res://assets/ui/phaser_skill_issen.webp"),
        ];

        foreach (var (lbl, action, accent, artPath) in defs)
        {
            skillsRow.RemoveChild(lbl);
            var card = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(130, 52),
            };
            card.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.07f, 0.08f, 0.15f, 0.95f), accent, 2, 6, 4));

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 6);
            card.AddChild(hbox);

            var artSlot = new Control
            {
                CustomMinimumSize = new Vector2(40, 40),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            var artRect = new TextureRect
            {
                TextureFilter = TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            artRect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            if (ResourceLoader.Exists(artPath))
                artRect.Texture = ResourceLoader.Load<Texture2D>(artPath);
            artSlot.AddChild(artRect);

            var iconRect = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            iconRect.SetAnchorsPreset(LayoutPreset.BottomRight);
            iconRect.OffsetLeft = -20;
            iconRect.OffsetTop = -20;
            iconRect.OffsetRight = 2;
            iconRect.OffsetBottom = 2;
            artSlot.AddChild(iconRect);

            hbox.AddChild(artSlot);

            lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            lbl.HorizontalAlignment = HorizontalAlignment.Left;
            lbl.AddThemeFontSizeOverride("font_size", 13);
            lbl.AddThemeColorOverride("font_color", new Color("f4f6ff"));
            hbox.AddChild(lbl);

            skillsRow.AddChild(card);
            _skillSlots.Add((iconRect, card, action, accent));
        }
    }

    private void BuildCampaignBar()
    {
        var topCenter = GetNode<VBoxContainer>("TopCenter");
        _questSummaryLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MaxLinesVisible = 2,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        _questSummaryLabel.AddThemeFontSizeOverride("font_size", 14);
        _questSummaryLabel.AddThemeColorOverride("font_color", new Color("e8ecff"));
        _questSummaryLabel.AddThemeConstantOverride("outline_size", 5);
        _questSummaryLabel.AddThemeColorOverride("font_outline_color", new Color("12101f"));
        topCenter.AddChild(_questSummaryLabel);
        topCenter.MoveChild(_questSummaryLabel, 1);

        _portalButton = new Button
        {
            FocusMode = FocusModeEnum.None,
            ClipText = true,
            Visible = false,
            CustomMinimumSize = new Vector2(360, 52),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        StyleRpgButton(_portalButton, new Color("192444"), new Color("66d9ff"));
        _portalButton.Pressed += () => ForwardPortalButtonPressed?.Invoke();
        topCenter.AddChild(_portalButton);
        topCenter.MoveChild(_portalButton, 2);
        _iconButtons.Add((_portalButton, "key/g"));

        // Bottom-Center MMORPG Icon Dock (가방/정비·캐릭터/전직·기억/퀘스트·세계지도·물약·마을·교감·MMO)
        _dockPanel = new PanelContainer
        {
            Name = "RpgActionDock",
        };
        _dockPanel.SetAnchorsPreset(LayoutPreset.CenterBottom);
        _dockPanel.OffsetLeft = -370;
        _dockPanel.OffsetTop = -74;
        _dockPanel.OffsetRight = 370;
        _dockPanel.OffsetBottom = -10;
        _dockPanel.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.05f, 0.06f, 0.12f, 0.92f), new Color("d8b26a"), 2, 8, 5));
        AddChild(_dockPanel);

        _campaignActionRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _campaignActionRow.AddThemeConstantOverride("separation", 5);
        _dockPanel.AddChild(_campaignActionRow);

        Button ActionButton(string label, string keyIconPath, Action pressed)
        {
            var button = new Button
            {
                Text = label,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0, 46),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            StyleRpgButton(button, new Color("13182b"), new Color("c49f59"));
            button.AddThemeFontSizeOverride("font_size", 16);
            button.Pressed += pressed;
            _campaignActionRow.AddChild(button);
            if (keyIconPath.Length > 0) _iconButtons.Add((button, keyIconPath));
            return button;
        }

        ActionButton("가방", "key/b", () => GearMenuButtonPressed?.Invoke());
        ActionButton("전직", "key/k", () => JobMenuButtonPressed?.Invoke());
        ActionButton("기억", "key/n", () => JournalButtonPressed?.Invoke());
        ActionButton("지도", "key/m", () => WarpButtonPressed?.Invoke());
        ActionButton("도전", "", () => ChallengeButtonPressed?.Invoke()).AddThemeColorOverride("font_color", new Color("ffe297"));
        _potionButton = ActionButton("물약", "key/c", () => PotionButtonPressed?.Invoke());
        ActionButton("마을", "key/h", () => VillageReturnButtonPressed?.Invoke());
        ActionButton("교감", "key/t", () => ActMercyButtonPressed?.Invoke());
        ActionButton("MMO", "key/p", () => MmoHubButtonPressed?.Invoke());
        ActionButton("설정", "key/esc", () => PauseRequested?.Invoke());
    }

    private void RefreshControllerIcons()
    {
        bool touchVisible = VirtualTouchControls.Enabled;
        foreach (var (iconRect, _, actionPath, _) in _skillSlots)
        {
            iconRect.Texture = touchVisible ? null : ControllerIconHelper.ResolveIcon(this, actionPath);
        }
        foreach (var (btn, iconPath) in _iconButtons)
        {
            if (touchVisible) { btn.Icon = null; continue; }
            ControllerIconHelper.ApplyToButton(btn, iconPath, 18);
        }
    }

    public override void _Process(double delta)
    {
        if (_comboDecayTimer > 0f)
        {
            _comboDecayTimer -= (float)delta;
            if (_comboDecayTimer <= 0f && _comboLabel is not null)
            {
                _comboCount = 0;
                _comboLabel.Visible = false;
            }
        }
        if (_bannerTimer > 0f)
        {
            _bannerTimer -= (float)delta;
            if (_bannerTimer <= 0f)
            {
                _synergyBanner.Visible = false;
            }
        }
        UpdateBattlePortraitLive2D((float)delta);
    }

    private void UpdateBattlePortraitLive2D(float dt)
    {
        if (_battlePortraitMat is null || _battlePortrait is null) return;
        var profile = _portraitProfile;
        _portraitTime += Mathf.Clamp(dt, 0.001f, 0.05f);
        _portraitPulse = Mathf.MoveToward(_portraitPulse, 0f, dt * 1.8f);
        _portraitSway = Mathf.MoveToward(_portraitSway, 0f, dt * 3.4f);
        _portraitHurtTimer = Mathf.MoveToward(_portraitHurtTimer, 0f, dt);

        float breath = 0.5f + 0.5f * Mathf.Sin(_portraitTime * profile.BreathSpeed);
        float groove = Mathf.Sin(_portraitTime * profile.RhythmTempo) * profile.RhythmAmplitude * 0.45f;
        float flashScale = (float)(AccessibilitySettings.Instance?.FlashIntensityScale ?? 1.0);
        Color rim = _portraitHurtTimer > 0f ? new Color("ff5c7c") : profile.RimColor;

        _battlePortraitMat.SetShaderParameter("time_sec", _portraitTime);
        _battlePortraitMat.SetShaderParameter("breath", breath);
        _battlePortraitMat.SetShaderParameter("rhythm_sway", groove + _portraitSway);
        _battlePortraitMat.SetShaderParameter("hair_sway", _portraitSway);
        _battlePortraitMat.SetShaderParameter("angle_x", _portraitSway * 0.45f);
        _battlePortraitMat.SetShaderParameter("reaction_pulse", _portraitPulse * Mathf.Clamp(flashScale, 0.2f, 1.0f));
        _battlePortraitMat.SetShaderParameter("rim_color", rim);
        _battlePortraitMat.SetShaderParameter("rim_strength", (0.28f + _portraitPulse * 0.35f) * Mathf.Clamp(flashScale, 0.2f, 1.0f));
    }

    private void TriggerBattlePortraitReaction(Live2DReaction reaction)
    {
        if (_battlePortrait is null || reaction == Live2DReaction.Idle) return;
        float shake = (float)(AccessibilitySettings.Instance?.ScreenShakeScale ?? 1.0);
        switch (reaction)
        {
            case Live2DReaction.Hurt:
                _portraitHurtTimer = 0.38f;
                _portraitPulse = 0.95f;
                _portraitSway = -0.9f;
                _battlePortrait.Scale = new Vector2(0.92f, 1.08f);
                _battlePortrait.RotationDegrees = -6f * shake;
                PostProcessingRig.Instance?.TriggerPulse(0.75f, new Color("ff5c7c"));
                break;
            case Live2DReaction.Awaken:
                _portraitPulse = 1.0f;
                _portraitSway = 0.85f;
                _battlePortrait.Scale = new Vector2(1.18f, 1.18f);
                _battlePortrait.RotationDegrees = 0f;
                PostProcessingRig.Instance?.TriggerPulse(0.95f, _portraitProfile.RimColor);
                break;
            case Live2DReaction.Happy:
                _portraitPulse = 0.85f;
                _portraitSway = 0.65f;
                _battlePortrait.Scale = new Vector2(1.12f, 1.12f);
                _battlePortrait.RotationDegrees = 3.5f * shake;
                PostProcessingRig.Instance?.TriggerPulse(0.45f, _portraitProfile.RimColor);
                break;
            case Live2DReaction.Focus:
                _portraitPulse = 0.55f;
                _portraitSway = 0.42f;
                _battlePortrait.Scale = new Vector2(1.07f, 1.07f);
                _battlePortrait.RotationDegrees = 2f * shake;
                break;
        }
        var tw = _battlePortrait.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(_battlePortrait, "scale", Vector2.One, 0.22);
        tw.TweenProperty(_battlePortrait, "rotation_degrees", 0f, 0.22);
    }

    private bool _awakened;

    // Only the start of awakening gets a cut-in. Keep the middle and both thumb zones clear.
    private void ShowAwakening(BattleLook actor)
    {
        if (AccessibilitySettings.Instance?.FlashIntensityScale <= 0) return;
        var strip = new Node2D { Name = "Awakening", Position = new Vector2(-145, 223) };
        AddChild(strip);
        var tint = new Color(actor.Color);
        Vector2[] points = [new(0, -58), new(395, -81), new(302, 57), new(0, 73)];
        strip.AddChild(new Polygon2D { Polygon = points, Color = new Color("231b43") });
        var cutinPortrait = new Polygon2D {
            Polygon = points, Texture = GD.Load<Texture2D>($"res://assets/illustrations/{actor.Id}.webp"),
            TextureFilter = TextureFilterEnum.Linear,
            UV = points.Select(p => p * .9f + new Vector2(197, 296)).ToArray(),
        };
        if (ResourceLoader.Exists("res://assets/shaders/live2d_portrait.gdshader"))
        {
            var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/live2d_portrait.gdshader") };
            mat.SetShaderParameter("rim_color", tint);
            mat.SetShaderParameter("rim_strength", 0.52f);
            mat.SetShaderParameter("reaction_pulse", 1.0f);
            mat.SetShaderParameter("hair_sway", 0.85f);
            mat.SetShaderParameter("angle_x", 0.35f);
            cutinPortrait.Material = mat;
        }
        strip.AddChild(cutinPortrait);
        strip.AddChild(new Line2D { Points = [points[0], points[1], points[2], points[3]], Width = 4, DefaultColor = tint });
        strip.AddChild(new Line2D { Points = [new(0,-68), new(416,-92), new(348,6)], Width = 2, DefaultColor = Colors.Cornsilk });
        var tween = strip.CreateTween();
        tween.TweenProperty(strip, "position:x", 0, .15).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        if (cutinPortrait.Material is ShaderMaterial sm)
        {
            var fxTween = cutinPortrait.CreateTween();
            fxTween.TweenMethod(Callable.From<float>(t =>
            {
                sm.SetShaderParameter("time_sec", t * 3.5f);
                sm.SetShaderParameter("breath", 0.5f + 0.5f * Mathf.Sin(t * 7f));
                sm.SetShaderParameter("hair_sway", Mathf.Cos(t * 9f) * 0.9f);
                sm.SetShaderParameter("reaction_pulse", Mathf.Clamp(1.1f - t, 0f, 1f));
            }), 0f, 1f, .76);
        }
        tween.TweenProperty(strip, "position:x", -16, .42);
        tween.TweenProperty(strip, "modulate:a", 0, .19);
        tween.Parallel().TweenProperty(strip, "position:x", -105, .19);
        tween.TweenCallback(Callable.From(strip.QueueFree));
    }

    public void UpdatePlayerStats(int hp, int maxHp, int shield, double swordAura, double resonance, bool berserker)
    {
        _hpBar.MaxValue = maxHp;
        _hpBar.Value = hp;
        _hpLabel.Text = shield > 0 ? $"HP {hp}/{maxHp} (+{shield}) · 검기 {(int)swordAura}" : $"HP {hp}/{maxHp} · 검기 {(int)swordAura}";

        _auraBar.MaxValue = HaruSwordsmanship.MaxSwordAura;
        _auraBar.Value = swordAura;

        _resonanceBar.MaxValue = HaruSwordsmanship.MaxResonance;
        _resonanceBar.Value = resonance;

        var gs = GameState.Instance;
        var stats = gs?.GetEffectiveCombatStats();
        int lv = gs?.Progression.Level ?? 1;
        int gold = gs?.Progression.Gold ?? 0;
        string clsName = stats?.ClassName ?? "전사";
        string actor = gs?.Look.Name ?? "하루";
        if (_battlePortrait is not null && gs is not null && _portraitProfile.Id != gs.Look.Id)
        {
            _portraitProfile = Live2DCharacterProfile.For(gs.Look.Id);
            _battlePortrait.Texture = gs.Look.Face;
        }
        bool tookDamage = _lastHp >= 0 && hp < _lastHp;
        _lastHp = hp;
        bool newlyAwakened = berserker && !_awakened;
        if (newlyAwakened && gs is not null) ShowAwakening(gs.Look);
        if (newlyAwakened || tookDamage)
        {
            TriggerBattlePortraitReaction(Live2DProfileCatalog.SelectCombatReaction(_comboCount, false, false, tookDamage, newlyAwakened));
        }
        _awakened = berserker;

        _levelBadgeLabel.Text = $"Lv.{lv}";
        _jobLabel.Text = berserker
            ? $"{actor} [{clsName}] 각성 폭주! · {gold:N0}G"
            : (resonance >= HaruSwordsmanship.MaxResonance
                ? $"{actor} [{clsName}] {(VirtualTouchControls.Enabled ? "" : "[V] ")}각성 가능 · {gold:N0}G"
                : $"{actor} [{clsName}] · {gold:N0}G");
    }

    private readonly (int Tenths, int Cost, bool Ready)?[] _skillDisplay = new (int, int, bool)?[4];

    public void UpdateSkillCooldowns(HaruSwordsmanship sword)
    {
        UpdateSlot(0, _skill1Label, HaruSkillId.CrimsonSlash, "열상", sword.Style.FrostSlash ? "출혈·냉기" : "출혈 +2");
        UpdateSlot(1, _skill2Label, HaruSkillId.StarlightBrand, "낙인", "출혈 연계");
        UpdateSlot(2, _skill3Label, HaruSkillId.ResonanceDetonate, "기폭", "감전 폭발");
        UpdateSlot(3, _skill4Label, HaruSkillId.Issen, "일섬", "출혈·낙인");

        void UpdateSlot(int index, Label label, HaruSkillId id, string title, string effect)
        {
            int tenths = (sword.GetCooldownMs(id) + 99) / 100;
            int cost = sword.AuraCost(id);
            bool ready = sword.SwordAura >= cost;
            if (_skillDisplay[index] == (tenths, cost, ready)) return;
            _skillDisplay[index] = (tenths, cost, ready);
            string resource = cost == 0 ? "+18" : $"−{cost}";
            string hint = tenths > 0 ? $"{tenths / 10.0:0.0}초" : ready ? effect : "검기 부족";
            label.Text = $"{title} {resource}\n{hint}";
            _skillSlots[index].Card.Modulate = tenths > 0 ? new Color("9299af") :
                ready ? Colors.White : new Color("ffb79a");
        }
    }

    public void UpdateCampaignHud(string questSummary, PortalPreview portalPreview, bool showCampaignControls)
    {
        _dockPanel.Visible = showCampaignControls;
        _campaignActionRow.Visible = showCampaignControls;
        _questSummaryLabel.Visible = showCampaignControls && !string.IsNullOrEmpty(questSummary);
        _questSummaryLabel.Text = questSummary;

        _portalLabel = string.IsNullOrEmpty(portalPreview.DestinationId)
            ? ""
            : portalPreview.Label.Replace(" (구역 목표 완료 필요)", "");
        _portalButton.TooltipText = portalPreview.IsLocked ? portalPreview.LockReason : portalPreview.Label;
        RefreshInteraction();
        RefreshCampaignBar();
    }

    public void SetInteraction(string label)
    {
        if (label == _interaction) return;
        _interaction = label;
        RefreshInteraction();
    }

    private void RefreshInteraction()
    {
        string label = _interaction.Length == 0 ? _portalLabel : _interaction;
        _portalButton.Visible = _campaignActionRow.Visible && label.Length != 0;
        _portalButton.Text = $" {label}";
    }

    private (string Name, int Hp, int MaxHp, int Phase, string Pattern, bool Counter)? _lastBoss;

    public void UpdateBossStats(string bossName, int hp, int maxHp, int phase, string patternName, bool counterOpen)
    {
        var next = (bossName, hp, maxHp, phase, patternName, counterOpen);
        if (_lastBoss == next) return;
        if (_lastBoss?.Counter != counterOpen)
            _bossPatternLabel.AddThemeColorOverride("font_color", new Color(counterOpen ? "ffda75" : "ffc4d0"));
        _lastBoss = next;
        _bossPanel.Visible = hp > 0;
        _bossNameLabel.Text = $"{bossName}  ·  {phase}단계  ·  {hp:N0}/{maxHp:N0}";
        _bossHpBar.MaxValue = maxHp;
        _bossHpBar.Value = hp;
        _bossPatternLabel.Text = counterOpen
            ? "반격 기회 · 금빛 고리가 사라지기 전에 공격하세요"
            : (string.IsNullOrEmpty(patternName) ? "다음 공격을 주시하세요" : patternName);
    }

    public void HideBossBar()
    {
        _lastBoss = null;
        _bossPanel.Visible = false;
    }

    public void ResetEncounter()
    {
        HideBossBar();
        ClearBanner();
        if (_comboLabel is not null)
            _comboLabel.Visible = false;
        _comboCount = 0;
        _comboDecayTimer = 0;
    }

    public void ClearBanner()
    {
        _bannerTimer = 0;
        _synergyBanner.Visible = false;
    }

    public void ShowSynergyBanner(string title, string subtitle)
    {
        _synergyTitleLabel.Text = title;
        _synergySubLabel.Text = subtitle;
        _synergyBanner.Visible = true;
        _bannerTimer = 2.4f;
    }

    private void OnSynergyTriggered(string displayName, string subtitle, int bonusDamage)
    {
        ShowSynergyBanner($"{displayName} (+{bonusDamage})", subtitle);
        TriggerBattlePortraitReaction(Live2DProfileCatalog.SelectCombatReaction(_comboCount, false, synergyTriggered: true, false, false));
    }

    private void RefreshRelicSummary()
    {
        var relics = GameState.Instance?.EquippedRelics;
        if (relics is null || relics.Count == 0)
        {
            _relicSummaryLabel.Text = "✦ 장착 유물 없음";
            return;
        }

        var profile = GameState.Instance!.BuildProfile;
        string names = string.Join(" · ", relics.Select(r => r.Name));
        _relicSummaryLabel.Text = $"✦ 유물 {relics.Count} (×{profile.MultiplicativeDamage:0.00})\n{names}";
    }

    private void RefreshCampaignBar()
    {
        if (_potionButton is null) return;
        int hpPots = GameState.Instance?.Progression.HpPotions ?? 0;
        _potionButton.Text = $"물약×{hpPots}";
        _potionButton.Disabled = hpPots <= 0;
    }

    internal static StyleBoxFlat MakeRpgPanel(Color bg, Color border, int borderW, int radius, int margin = 8)
    {
        var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
        sb.SetBorderWidthAll(borderW);
        sb.SetCornerRadiusAll(radius);
        sb.ContentMarginLeft = margin;
        sb.ContentMarginRight = margin;
        sb.ContentMarginTop = Math.Max(4, margin - 2);
        sb.ContentMarginBottom = Math.Max(4, margin - 2);
        sb.ShadowColor = new Color(0, 0, 0, 0.45f);
        sb.ShadowSize = 6;
        return sb;
    }

    internal static void StyleRpgButton(Button btn, Color bg, Color border)
    {
        var normal = MakeRpgPanel(bg, border, 2, 6, 6);
        var hover = MakeRpgPanel(bg.Lightened(0.14f), border.Lightened(0.2f), 2, 6, 6);
        var pressed = MakeRpgPanel(bg.Darkened(0.12f), new Color("ffe48a"), 2, 6, 6);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("focus", hover);
        btn.AddThemeColorOverride("font_color", new Color("f4f6ff"));
        btn.AddThemeColorOverride("font_hover_color", new Color("ffe48a"));
    }

    private void BuildComboCounter()
    {
        _comboLabel = new Label
        {
            Visible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _comboLabel.SetAnchorsPreset(LayoutPreset.TopRight);
        _comboLabel.OffsetLeft = -260;
        _comboLabel.OffsetTop = 254;
        _comboLabel.OffsetRight = -24;
        _comboLabel.OffsetBottom = 302;
        _comboLabel.AddThemeFontSizeOverride("font_size", 32);
        _comboLabel.AddThemeColorOverride("font_color", new Color("ffe168"));
        _comboLabel.AddThemeColorOverride("font_outline_color", new Color("1a0a1e"));
        _comboLabel.AddThemeConstantOverride("outline_size", 7);
        AddChild(_comboLabel);
    }

    public void RegisterComboHit(bool isCritical)
    {
        if (_comboLabel is null) return;
        _comboCount++;
        _comboDecayTimer = 3.5f;
        _comboLabel.Visible = true;
        _comboLabel.Text = _comboCount >= 25 ? $"{_comboCount} HITS! ★" : $"{_comboCount} HITS!";
        Color col = _comboCount >= 25 ? new Color("ff5c7c") : (_comboCount >= 10 || isCritical ? new Color("ffd166") : new Color("fff7e0"));
        _comboLabel.AddThemeColorOverride("font_color", col);
        _comboLabel.Scale = new Vector2(1.26f, 1.26f);
        var tw = _comboLabel.CreateTween();
        tw.TweenProperty(_comboLabel, "scale", Vector2.One, 0.14f);
        var reaction = Live2DProfileCatalog.SelectCombatReaction(_comboCount, isCritical, false, false, false);
        if (reaction != Live2DReaction.Idle) TriggerBattlePortraitReaction(reaction);
    }
}
