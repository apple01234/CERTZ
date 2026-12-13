using Godot;
using Sertz.Core.Combat;
using Sertz.Core.World;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// 게임 전용 최소 정보 전투 HUD + 정본 캠페인 액션 바:
/// - 좌측 상단: HP·보호막·검기/공명·직업/레벨·골드
/// - 중앙 상단: 현재 정본 구역명·퀘스트 요약·보스 바
/// - 우측 상단: 보유 유물 + 이동 부적(M)/전직·정비(J)/HP물약(1)/마을 복귀(H)/다음 구역 포털(G)
/// - 하단 중앙: 현재 직업 4스킬 쿨타임
/// </summary>
public partial class CombatHudController : Control
{
    public event Action? WarpButtonPressed;
    public event Action? JobMenuButtonPressed;
    public event Action? GearMenuButtonPressed;
    public event Action? PotionButtonPressed;
    public event Action? VillageReturnButtonPressed;
    public event Action? ForwardPortalButtonPressed;

    private ProgressBar _hpBar = null!;
    private Label _hpLabel = null!;
    private ProgressBar _auraBar = null!;
    private ProgressBar _resonanceBar = null!;
    private Label _jobLabel = null!;
    private Label _waveLabel = null!;
    private Label _relicSummaryLabel = null!;

    private Label _skill1Label = null!;
    private Label _skill2Label = null!;
    private Label _skill3Label = null!;
    private Label _skill4Label = null!;

    private PanelContainer _bossPanel = null!;
    private Label _bossNameLabel = null!;
    private ProgressBar _bossHpBar = null!;
    private Label _bossPatternLabel = null!;

    private PanelContainer _synergyBanner = null!;
    private Label _synergyTitleLabel = null!;
    private Label _synergySubLabel = null!;
    private float _bannerTimer;

    // 정본 캠페인용 동적 UI (씬 깨짐 없이 자동 부착)
    private Label _questSummaryLabel = null!;
    private Button _portalButton = null!;
    private Button _potionButton = null!;
    private HBoxContainer _campaignActionRow = null!;

    public override void _Ready()
    {
        _hpBar = GetNode<ProgressBar>("TopLeft/VBox/HpBar");
        _hpLabel = GetNode<Label>("TopLeft/VBox/HpLabel");
        _auraBar = GetNode<ProgressBar>("TopLeft/VBox/AuraBar");
        _resonanceBar = GetNode<ProgressBar>("TopLeft/VBox/ResonanceBar");
        _jobLabel = GetNode<Label>("TopLeft/VBox/JobLabel");
        _waveLabel = GetNode<Label>("TopCenter/WaveLabel");
        _relicSummaryLabel = GetNode<Label>("TopRight/RelicSummaryLabel");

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

        BuildCampaignBar();

        if (GameState.Instance is not null)
        {
            GameState.Instance.WaveChanged += (_, title) => _waveLabel.Text = title;
            GameState.Instance.SynergyTriggered += OnSynergyTriggered;
            GameState.Instance.RelicProfileUpdated += RefreshRelicSummary;
            GameState.Instance.ProgressionUpdated += RefreshCampaignBar;
        }

        RefreshRelicSummary();
        RefreshCampaignBar();
    }

    private void BuildCampaignBar()
    {
        var topCenter = GetNode<VBoxContainer>("TopCenter");
        _questSummaryLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Text = "",
        };
        topCenter.AddChild(_questSummaryLabel);
        topCenter.MoveChild(_questSummaryLabel, 1);

        _portalButton = new Button
        {
            Text = "→ 다음 구역",
            Visible = false,
            CustomMinimumSize = new Vector2(260, 34),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        _portalButton.Pressed += () => ForwardPortalButtonPressed?.Invoke();
        topCenter.AddChild(_portalButton);
        topCenter.MoveChild(_portalButton, 2);

        var topRight = GetNode<VBoxContainer>("TopRight");
        _campaignActionRow = new HBoxContainer();
        _campaignActionRow.AddThemeConstantOverride("separation", 6);
        topRight.AddChild(_campaignActionRow);

        var warpBtn = new Button { Text = "이동(M)" };
        warpBtn.Pressed += () => WarpButtonPressed?.Invoke();
        _campaignActionRow.AddChild(warpBtn);

        var jobBtn = new Button { Text = "전직(K)" };
        jobBtn.Pressed += () => JobMenuButtonPressed?.Invoke();
        _campaignActionRow.AddChild(jobBtn);

        var gearBtn = new Button { Text = "정비(B)" };
        gearBtn.Pressed += () => GearMenuButtonPressed?.Invoke();
        _campaignActionRow.AddChild(gearBtn);

        _potionButton = new Button { Text = "물약(C)" };
        _potionButton.Pressed += () => PotionButtonPressed?.Invoke();
        _campaignActionRow.AddChild(_potionButton);

        var villageBtn = new Button { Text = "마을(H)" };
        villageBtn.Pressed += () => VillageReturnButtonPressed?.Invoke();
        _campaignActionRow.AddChild(villageBtn);
    }

    public override void _Process(double delta)
    {
        if (_bannerTimer > 0f)
        {
            _bannerTimer -= (float)delta;
            if (_bannerTimer <= 0f)
            {
                _synergyBanner.Visible = false;
            }
        }
    }

    public void UpdatePlayerStats(int hp, int maxHp, int shield, double swordAura, double resonance, bool berserker)
    {
        _hpBar.MaxValue = maxHp;
        _hpBar.Value = hp;
        _hpLabel.Text = shield > 0 ? $"HP {hp}/{maxHp} (+보호막 {shield})" : $"HP {hp}/{maxHp}";

        _auraBar.MaxValue = HaruSwordsmanship.MaxSwordAura;
        _auraBar.Value = swordAura;

        _resonanceBar.MaxValue = HaruSwordsmanship.MaxResonance;
        _resonanceBar.Value = resonance;

        var gs = GameState.Instance;
        var stats = gs?.GetEffectiveCombatStats();
        int lv = gs?.Progression.Level ?? 1;
        int gold = gs?.Progression.Gold ?? 0;
        string clsName = stats?.ClassName ?? "전사";

        _jobLabel.Text = berserker
            ? $"Lv.{lv} {clsName} [각성 폭주!] · {gold:N0}G"
            : (resonance >= HaruSwordsmanship.MaxResonance
                ? $"Lv.{lv} {clsName} · V키 각성 가능! · {gold:N0}G"
                : $"Lv.{lv} {clsName} ({stats?.ClassTitle ?? "검사"}) · {gold:N0}G");
    }

    public void UpdateSkillCooldowns(HaruSwordsmanship sword)
    {
        var names = GameState.Instance?.GetEffectiveCombatStats().SkillNames;
        string s1 = names is { Count: > 0 } ? names[0] : HaruSwordsmanship.Skills[HaruSkillId.CrimsonSlash].Name;
        string s2 = names is { Count: > 1 } ? names[1] : HaruSwordsmanship.Skills[HaruSkillId.StarlightBrand].Name;
        string s3 = names is { Count: > 2 } ? names[2] : HaruSwordsmanship.Skills[HaruSkillId.ResonanceDetonate].Name;
        string s4 = names is { Count: > 3 } ? names[3] : HaruSwordsmanship.Skills[HaruSkillId.Issen].Name;

        _skill1Label.Text = FormatSkillName("Q", s1, sword.GetCooldownMs(HaruSkillId.CrimsonSlash));
        _skill2Label.Text = FormatSkillName("E", s2, sword.GetCooldownMs(HaruSkillId.StarlightBrand));
        _skill3Label.Text = FormatSkillName("R", s3, sword.GetCooldownMs(HaruSkillId.ResonanceDetonate));
        _skill4Label.Text = FormatSkillName("F", s4, sword.GetCooldownMs(HaruSkillId.Issen));
    }

    public void UpdateCampaignHud(string questSummary, PortalPreview portalPreview, bool showCampaignControls)
    {
        _campaignActionRow.Visible = showCampaignControls;
        _questSummaryLabel.Visible = showCampaignControls && !string.IsNullOrEmpty(questSummary);
        _questSummaryLabel.Text = questSummary;

        _portalButton.Visible = showCampaignControls && !string.IsNullOrEmpty(portalPreview.DestinationId);
        _portalButton.Text = portalPreview.IsLocked ? portalPreview.Label : $"[G] {portalPreview.Label}";
        _portalButton.Disabled = portalPreview.IsLocked;

        RefreshCampaignBar();
    }

    public void UpdateBossStats(string bossName, int hp, int maxHp, int phase, string patternName, bool counterOpen)
    {
        _bossPanel.Visible = hp > 0;
        _bossNameLabel.Text = $"{bossName} (Phase {phase})";
        _bossHpBar.MaxValue = maxHp;
        _bossHpBar.Value = hp;
        _bossPatternLabel.Text = counterOpen
            ? "★ 반격 기회! 지금 공격·기폭 시 추가 피해 ★"
            : (string.IsNullOrEmpty(patternName) ? "전조를 주시하세요" : $"패턴: {patternName}");
    }

    public void HideBossBar() => _bossPanel.Visible = false;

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
    }

    private void RefreshRelicSummary()
    {
        var relics = GameState.Instance?.EquippedRelics;
        if (relics is null || relics.Count == 0)
        {
            _relicSummaryLabel.Text = "유물: 없음 (구역 완료 시 3지선다 선택)";
            return;
        }

        var profile = GameState.Instance!.BuildProfile;
        string names = string.Join(" · ", relics.Select(r => r.Name));
        _relicSummaryLabel.Text = $"유물({relics.Count}) ×{profile.MultiplicativeDamage:0.00} : {names}";
    }

    private void RefreshCampaignBar()
    {
        if (_potionButton is null) return;
        int hpPots = GameState.Instance?.Progression.HpPotions ?? 0;
        _potionButton.Text = $"물약({hpPots})";
        _potionButton.Disabled = hpPots <= 0;
    }

    private static string FormatSkillName(string key, string name, int cooldownMs)
    {
        if (cooldownMs <= 0) return $"[{key}] {name}\n준비됨";
        return $"[{key}] {name}\n{cooldownMs / 1000.0:0.0}초";
    }
}
