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
/// - PC는 단축 기술 막대, 모바일은 두 엄지 조작. 모험 메뉴를 열면 전투 입력 중지.
/// </summary>
public partial class CombatHudController : Control
{
    public event Action? WarpButtonPressed;
    public event Action? ChallengeButtonPressed;
    public event Action? JobMenuButtonPressed;
    public event Action? GearMenuButtonPressed;
    public event Action? ShopRequested;
    public event Action? RelicsRequested;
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
    private readonly List<(TextureRect IconRect, PanelContainer Card, string ActionPath, TextureRect Art)> _skillSlots = [];
    private FamilyStyle? _shownStyle;
    private VirtualTouchControls? _pad;

    private PanelContainer _bossPanel = null!;
    private Label _bossNameLabel = null!;
    private ProgressBar _bossHpBar = null!;
    private Label _bossPatternLabel = null!;
    private Control _beat = null!;
    private float _beatFill, _dodgeZone;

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
    private Control _dockPanel = null!, _questPanel = null!;
    private GridContainer _campaignActionRow = null!;
    private Button _menuButton = null!;
    private bool _campaign, _folded;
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
            _pad = new VirtualTouchControls { Name = "VirtualTouchControls" };
            AddChild(_pad);
            _pad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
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
        var inset = OathUi.Inset(this);
        topLeft.Position = inset + new Vector2(16, 16);
        topLeft.Size = new Vector2(360, 116);
        topLeft.AddThemeStyleboxOverride("panel", OathUi.Frame(12));
        OathUi.Text(_jobLabel, 17, OathUi.Gold);
        OathUi.Text(_hpLabel, 16, new Color("f0efff"));
        _jobLabel.ClipText = _hpLabel.ClipText = true;
        foreach (var (bar, color) in new[] { (_hpBar, "f56680"), (_auraBar, "54d4ec"), (_resonanceBar, "bc8cff"), (_bossHpBar, "ff5467") })
        {
            bar.AddThemeStyleboxOverride("background", new PixelBox { BgColor = new Color("32334e"), BorderColor = new Color("080920"), Border = 1 });
            bar.AddThemeStyleboxOverride("fill", new PixelBox { BgColor = new Color(color), BorderColor = new Color(color).Lightened(.22f), Border = 1 });
        }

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
        portraitFrame.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.11f, 0.08f, 0.18f, 0.98f), new Color("f4cb78"), 2, 3));
        row.AddChild(portraitFrame);

        var portraitStack = new Control { CustomMinimumSize = new Vector2(72, 72) };
        portraitFrame.AddChild(portraitStack);

        var activeLook = GameState.Instance!.Look;
        var portrait = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            Texture = activeLook.Face,
            PivotOffset = new Vector2(36, 36),
            Name = "BattlePortrait",
        };
        _battlePortrait = portrait;
        _portraitProfile = Live2DCharacterProfile.For(activeLook.Id);
        if (ResourceLoader.Exists("res://assets/shaders/live2d_portrait.gdshader"))
        {
            _battlePortraitMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/live2d_portrait.gdshader") };
            _battlePortraitMat.SetShaderParameter("rim_color", _portraitProfile.RimColor);
            _battlePortraitMat.SetShaderParameter("rim_strength", 0.30f);
            _battlePortraitMat.SetShaderParameter("art_pixel", 1f);
            portrait.Material = _battlePortraitMat;
        }
        portraitStack.AddChild(portrait);
        portrait.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var lvBg = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
        };
        lvBg.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.08f, 0.06f, 0.14f, 0.94f), new Color("f4cb78"), 1, 2));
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
        _levelBadgeLabel.AddThemeFontSizeOverride("font_size", 14);
        _levelBadgeLabel.AddThemeColorOverride("font_color", new Color("ffe48a"));
        lvBg.AddChild(_levelBadgeLabel);
        portraitStack.AddChild(lvBg);

        oldVBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(oldVBox);

        // Keep the relic summary in the player column, clear of the objectives.
        var topRight = GetNode<PanelContainer>("TopRight");
        topRight.SetAnchorsPreset(LayoutPreset.TopLeft);
        topRight.Position = topLeft.Position + new Vector2(0, 124);
        topRight.Size = new Vector2(360, 44);
        _relicSummaryLabel.MaxLinesVisible = 2;
        _relicSummaryLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        topRight.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.055f, 0.065f, 0.13f, 0.86f), new Color("c9a55c"), 2, 8));

        // 3) Boss Raid Bar (Crimson-Gold Frame)
        _bossPanel.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.14f, 0.03f, 0.07f, 0.94f), new Color("ff5c72"), 2, 10));
        _bossNameLabel.AddThemeFontSizeOverride("font_size", 18);
        _bossNameLabel.AutowrapMode = _bossPatternLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _bossNameLabel.AddThemeColorOverride("font_color", new Color("ffe8b8"));
        _bossHpBar.CustomMinimumSize = new Vector2(0, 12);
        _bossPatternLabel.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 23 : 21);
        _bossPatternLabel.AddThemeColorOverride("font_color", new Color("ffc4d0"));
        _beat = new Control { Name = "Timing", CustomMinimumSize = new(0, 9), MouseFilter = MouseFilterEnum.Ignore };
        _beat.Draw += DrawBossTiming;
        _bossPatternLabel.GetParent().AddChild(_beat);

        // PC hotbar, with an input-device badge on each skill.
        var bottomCenter = GetNode<PanelContainer>("BottomCenter");
        bottomCenter.Visible = !VirtualTouchControls.Enabled;
        bottomCenter.OffsetLeft = -338;
        bottomCenter.OffsetTop = -100;
        bottomCenter.OffsetRight = 338;
        bottomCenter.OffsetBottom = -16;
        bottomCenter.AddThemeStyleboxOverride("panel", OathUi.Frame(10));

        var skillsRow = GetNode<HBoxContainer>("BottomCenter/Skills");
        skillsRow.AddThemeConstantOverride("separation", 8);

        (Label Label, string Action, Color Accent)[] defs =
        [
            (_skill1Label, "skill_1", new Color("ff6b4a")),
            (_skill2Label, "skill_2", new Color("5ad2ff")),
            (_skill3Label, "skill_3", new Color("c77dff")),
            (_skill4Label, "skill_4", new Color("ffd166")),
        ];

        foreach (var (lbl, action, accent) in defs)
        {
            skillsRow.RemoveChild(lbl);
            var card = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(130, 52),
            };
            card.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color(0.07f, 0.08f, 0.15f, 0.95f), accent, 2, 4));

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 6);
            card.AddChild(hbox);

            var artSlot = new Control
            {
                CustomMinimumSize = new Vector2(48, 48),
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
            artSlot.AddChild(artRect);

            var iconRect = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            iconRect.SetAnchorsPreset(LayoutPreset.BottomRight);
            iconRect.OffsetLeft = -30;
            iconRect.OffsetTop = -27;
            iconRect.OffsetRight = 6;
            iconRect.OffsetBottom = 9;
            artSlot.AddChild(iconRect);

            hbox.AddChild(artSlot);

            lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            lbl.HorizontalAlignment = HorizontalAlignment.Left;
            lbl.AddThemeFontSizeOverride("font_size", 17);
            lbl.AddThemeColorOverride("font_color", new Color("f4f6ff"));
            hbox.AddChild(lbl);

            skillsRow.AddChild(card);
            _skillSlots.Add((iconRect, card, action, artRect));
        }
    }

    private void BuildCampaignBar()
    {
        var topCenter = GetNode<VBoxContainer>("TopCenter");
        var inset = OathUi.Inset(this);
        topCenter.OffsetTop = 16 + inset.Y;
        if (OathUi.Touch)
        {
            void FitCenter()
            {
                float width = Math.Clamp(Size.X - 2 * (inset.X + 392), 320, 530);
                topCenter.OffsetLeft = -width / 2;
                topCenter.OffsetRight = width / 2;
            }
            Resized += FitCenter;
            FitCenter();
        }
        _waveLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _waveLabel.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        _waveLabel.AddThemeConstantOverride("outline_size", 6);
        _waveLabel.AddThemeColorOverride("font_outline_color", new Color("111129"));
        _waveLabel.AddThemeColorOverride("font_color", new Color("ffefc7"));
        GetNode<Label>("TopCenter/SaveWarning").Text = "저장 실패 · 공간을 확보한 뒤 설정에서 저장을 다시 시도하세요";
        GetNode<Label>("TopCenter/SaveWarning").AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _questSummaryLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MaxLinesVisible = 2,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        _questSummaryLabel.AddThemeColorOverride("font_color", new Color("e8ecff"));
        BuildObjectives();

        _portalButton = new Button
        {
            FocusMode = FocusModeEnum.None,
            ClipText = true,
            Visible = false,
            CustomMinimumSize = new Vector2(264, 50),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        OathUi.Button(_portalButton, true, 20);
        _portalButton.Pressed += () => ForwardPortalButtonPressed?.Invoke();
        topCenter.AddChild(_portalButton);
        topCenter.MoveChild(_portalButton, 1);
        // Keep the warning in the same place even if a star or gate enters range.
        topCenter.MoveChild(_bossPanel, 1);
        _synergyBanner.Reparent(topCenter, false);
        _synergyBanner.AddThemeStyleboxOverride("panel", MakeRpgPanel(new Color("12142be8"), new Color("ceae75"), 2, 7));
        _synergyTitleLabel.AddThemeFontSizeOverride("font_size", 18);
        _synergyTitleLabel.AddThemeColorOverride("font_color", new Color("ffe397"));
        _synergySubLabel.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 19 : 16);
        _synergySubLabel.AutowrapMode = _synergyTitleLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        BuildMenu();
    }

    private void RefreshControllerIcons()
    {
        bool touchVisible = VirtualTouchControls.Enabled;
        foreach (var (iconRect, _, actionPath, _) in _skillSlots)
        {
            iconRect.Texture = touchVisible ? null : ControllerIconHelper.ResolveIcon(this, actionPath);
        }
        if (!touchVisible) ControllerIconHelper.ApplyToButton(_portalButton, "key/g", 34);
    }

    public override void _Process(double delta)
    {
        if (_missTimer > 0) _missTimer -= delta;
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
            TextureFilter = TextureFilterEnum.Nearest,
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
        _pad?.SetActionHint("awaken", berserker ? "사용 중" : resonance >= HaruSwordsmanship.MaxResonance
            ? "준비" : $"{(int)resonance}%", !berserker && resonance >= HaruSwordsmanship.MaxResonance);

        _levelBadgeLabel.Text = $"Lv.{lv}";
        _jobLabel.Text = berserker ? $"{actor}   ·   각성 폭주!" : resonance >= HaruSwordsmanship.MaxResonance
            ? $"{actor}   ·   {(OathUi.Touch ? "" : "[V] ")}각성 가능" : $"{actor} [{clsName}] · {gold:N0}G";
    }

    private readonly (int Tenths, int Cost, bool Ready, string Hint, string Title)?[] _skillDisplay = new (int, int, bool, string, string)?[4];
    private HaruSkillId _missedSkill;
    private double _missTimer;
    private int _dashTenths;

    public void ShowNoSkillTarget(HaruSkillId skill)
    {
        _missedSkill = skill;
        _missTimer = .95;
    }

    public void UpdateSkillCooldowns(HaruSwordsmanship sword, int dashCooldownMs)
    {
        if (_shownStyle != sword.Style)
        {
            _shownStyle = sword.Style;
            _missTimer = 0;
            for (int slot = 0; slot < _skillSlots.Count; slot++)
            {
                var art = ItemArt.Skill(_shownStyle.Family, slot);
                _skillSlots[slot].Art.Texture = art;
                _pad?.SetSkillArt(slot, art);
            }
        }
        int dash = (dashCooldownMs + 99) / 100;
        if (_pad is not null && _dashTenths != dash)
        {
            _dashTenths = dash;
            _pad.SetActionHint("dash", dash > 0 ? $"{dash / 10.0:0.0}초" : "", dash == 0);
        }
        UpdateSlot(0, _skill1Label, HaruSkillId.CrimsonSlash);
        UpdateSlot(1, _skill2Label, HaruSkillId.StarlightBrand);
        UpdateSlot(2, _skill3Label, HaruSkillId.ResonanceDetonate);
        UpdateSlot(3, _skill4Label, HaruSkillId.Issen);

        void UpdateSlot(int index, Label label, HaruSkillId id)
        {
            var skill = sword.Style.Skill(id);
            int tenths = (sword.GetCooldownMs(id) + 99) / 100;
            int cost = sword.AuraCost(id);
            bool ready = tenths == 0 && sword.SwordAura >= cost;
            bool missed = ready && _missTimer > 0 && _missedSkill == id;
            string info = missed ? "대상 없음" : skill.RoleTag;
            if (_skillDisplay[index] == (tenths, cost, ready, info, skill.Label)) return;
            _skillDisplay[index] = (tenths, cost, ready, info, skill.Label);
            string resource = cost == 0 ? $"+{skill.SwordAuraGain}" : $"−{cost}";
            string hint = tenths > 0 ? $"{tenths / 10.0:0.0}초" : ready ? info : "검기 부족";
            if (_pad is not null)
            {
                _pad.SetActionHint(_skillSlots[index].ActionPath,
                    tenths > 0 || missed ? hint : ready ? resource : $"{cost} 필요", ready && !missed, skill.Label);
                return;
            }
            label.Text = $"{skill.Label} {resource}\n{hint}";
            _skillSlots[index].Card.Modulate = tenths > 0 ? new Color("9299af") :
                ready ? Colors.White : new Color("ffb79a");
        }
    }

    public void UpdateCampaignHud(string questSummary, PortalPreview portalPreview, bool showCampaignControls)
    {
        _campaign = showCampaignControls;
        _menuButton.Text = _campaign ? "메뉴" : "설정";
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
        bool fighting = _bossPanel.Visible;
        _waveLabel.Visible = !fighting;
        _questPanel.Visible = _campaign && !fighting && _questSummaryLabel.Text.Length > 0;
        _questSummaryLabel.Visible = !_folded;
        string label = _interaction.Length == 0 ? _portalLabel : _interaction;
        _portalButton.Visible = _campaign && label.Length != 0 && !(fighting && label == "길 확인");
        _portalButton.Text = $" {label}";
    }

    private (string Name, int Hp, int MaxHp, int Phase, string Pattern, bool Counter, int Tenths)? _lastBoss;

    // Projectiles still have to travel: show launch progress, never promise a dodge at launch.
    private void DrawBossTiming()
    {
        if (_beatFill < 0 || _lastBoss is not { } boss) return;
        float width = _beat.Size.X;
        float cursor = Mathf.Round(width * _beatFill);
        var gold = new Color("ffda75");
        _beat.DrawRect(new Rect2(0, 2, width, 5), new Color("1b1027"));
        _beat.DrawRect(new Rect2(0, 2, cursor, 5), boss.Counter ? gold : new Color("ff7a69"));
        if (_dodgeZone > 0)
        {
            float zone = Mathf.Round(width * _dodgeZone);
            var target = new Rect2(width - zone, 0, zone, 9);
            if (cursor >= width - zone) _beat.DrawRect(target, gold);
            else _beat.DrawRect(target, gold, false, 2);
        }
        _beat.DrawRect(new Rect2(Mathf.Clamp(cursor - 2, 0, width - 4), 0, 4, 9), new Color("fff5dc"));
    }

    public void UpdateBossStats(string bossName, int hp, int maxHp, int phase, string patternName, bool counterOpen,
        int remainingMs, int durationMs, bool contact)
    {
        int tenths = counterOpen ? (remainingMs + 99) / 100 : 0;
        var next = (bossName, hp, maxHp, phase, patternName, counterOpen, tenths);
        if (durationMs > 0 || _lastBoss != next)
        {
            float duration = Math.Max(1, durationMs);
            float left = Math.Clamp(remainingMs / duration, 0, 1);
            _beatFill = durationMs <= 0 ? -1 : counterOpen ? left : 1 - left;
            _dodgeZone = !counterOpen && contact
                ? Math.Min(1, World.TelegraphRing2D.DodgeWindowMs / duration) : 0;
            _beat.QueueRedraw();
        }
        if (_lastBoss == next) return;
        if (_lastBoss?.Counter != counterOpen)
            _bossPatternLabel.AddThemeColorOverride("font_color", new Color(counterOpen ? "ffda75" : "ffc4d0"));
        _lastBoss = next;
        if (_bossPanel.Visible != (hp > 0))
        {
            _bossPanel.Visible = hp > 0;
            RefreshInteraction();
        }
        _bossNameLabel.Text = $"{bossName}  ·  {phase}단계  ·  {hp:N0}/{maxHp:N0}";
        _bossHpBar.MaxValue = maxHp;
        _bossHpBar.Value = hp;
        _bossPatternLabel.Text = counterOpen ? $"◆ 반격 기회 · {tenths / 10.0:0.0}초" :
            durationMs > 0 ? $"!  {patternName}" :
            patternName.Length > 0 ? patternName : "발밑 화살표가 금빛으로 좁혀질 때 회피";
    }

    public void HideBossBar()
    {
        _lastBoss = null;
        _bossPanel.Visible = false;
        RefreshInteraction();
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

    public void ShowSynergyBanner(string title, string subtitle, float seconds = 2.4f)
    {
        _synergyTitleLabel.Text = title;
        _synergySubLabel.Text = subtitle;
        _synergyBanner.Visible = true;
        _bannerTimer = seconds;
    }

    private void OnSynergyTriggered(string displayName, string subtitle, int bonusDamage)
    {
        ShowSynergyBanner($"{displayName} (+{bonusDamage})", subtitle);
        TriggerBattlePortraitReaction(Live2DProfileCatalog.SelectCombatReaction(_comboCount, false, synergyTriggered: true, false, false));
    }

    private void RefreshRelicSummary()
    {
        var relics = GameState.Instance?.EquippedRelics;
        GetNode<PanelContainer>("TopRight").Visible = !OathUi.Touch && relics is { Count: > 0 };
        if (relics is null || relics.Count == 0) return;

        var profile = GameState.Instance!.BuildProfile;
        string names = string.Join(" · ", relics.Select(r => r.Name));
        _relicSummaryLabel.Text = $"✦ 유물 {relics.Count} (×{profile.MultiplicativeDamage:0.00})\n{names}";
    }

    private void RefreshCampaignBar()
    {
        if (_potionButton is null) return;
        int hpPots = GameState.Instance?.Progression.HpPotions ?? 0;
        _potionButton.Text = $"물약 ×{hpPots}" + (OathUi.Touch ? "" : "   C");
        _potionButton.Disabled = hpPots <= 0;
    }

    internal static PixelBox MakeRpgPanel(Color bg, Color border, int borderW, int margin = 8)
    {
        var sb = new PixelBox { BgColor = bg, BorderColor = border };
        sb.Border = borderW;
        sb.ContentMarginLeft = margin;
        sb.ContentMarginRight = margin;
        sb.ContentMarginTop = Math.Max(4, margin - 2);
        sb.ContentMarginBottom = Math.Max(4, margin - 2);
        sb.ShadowColor = new Color(0, 0, 0, 0.55f);
        return sb;
    }

    internal static void StyleRpgButton(Button btn, Color bg, Color border)
    {
        var normal = MakeRpgPanel(bg, border, 2, 6);
        var hover = MakeRpgPanel(bg.Lerp(OathUi.Lilac, .54f), OathUi.Light, 2, 6);
        var pressed = MakeRpgPanel(bg.Darkened(0.12f), new Color("ffe48a"), 2, 6);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("focus", new PixelBox { BorderColor = OathUi.Gold, Border = 2, ExpandMargin = 2 });
        btn.AddThemeStyleboxOverride("disabled", MakeRpgPanel(new Color("181c33"), new Color("393e5c"), 2, 6));
        btn.AddThemeColorOverride("font_disabled_color", new Color("9da3c2"));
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
        _comboLabel.SetAnchorsPreset(OathUi.Touch ? LayoutPreset.TopLeft : LayoutPreset.TopRight);
        _comboLabel.OffsetLeft = OathUi.Touch ? 28 + OathUi.Inset(this).X : -260;
        _comboLabel.OffsetRight = _comboLabel.OffsetLeft + 236;
        _comboLabel.OffsetTop = OathUi.Touch ? 348 : 324;
        _comboLabel.OffsetBottom = _comboLabel.OffsetTop + 48;
        if (OathUi.Touch) _comboLabel.HorizontalAlignment = HorizontalAlignment.Left;
        else _comboLabel.PivotOffset = new(236, 24);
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
