using Godot;
using Sertz.Core.Combat;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// 게임 전용 최소 정보 전투 HUD (Phase 0 보고서 3절):
/// HP·보호막·검기/공명·4스킬 연계(출혈→낙인→기폭→일섬)·보스 바·시너지 폭발 알림만 노출한다.
/// </summary>
public partial class CombatHudController : Control
{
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

        if (GameState.Instance is not null)
        {
            GameState.Instance.WaveChanged += (_, title) => _waveLabel.Text = title;
            GameState.Instance.SynergyTriggered += OnSynergyTriggered;
            GameState.Instance.RelicProfileUpdated += RefreshRelicSummary;
        }
        RefreshRelicSummary();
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

        _jobLabel.Text = berserker
            ? "하루 [버서커 각성!] · 공명 폭주 중"
            : (resonance >= HaruSwordsmanship.MaxResonance ? "하루 [전사] · V키 버서커 각성 가능!" : "하루 [전사] · 무명의 고대검");
    }

    public void UpdateSkillCooldowns(HaruSwordsmanship sword)
    {
        _skill1Label.Text = FormatSkill("Q", HaruSwordsmanship.Skills[HaruSkillId.CrimsonSlash], sword.GetCooldownMs(HaruSkillId.CrimsonSlash));
        _skill2Label.Text = FormatSkill("E", HaruSwordsmanship.Skills[HaruSkillId.StarlightBrand], sword.GetCooldownMs(HaruSkillId.StarlightBrand));
        _skill3Label.Text = FormatSkill("R", HaruSwordsmanship.Skills[HaruSkillId.ResonanceDetonate], sword.GetCooldownMs(HaruSkillId.ResonanceDetonate));
        _skill4Label.Text = FormatSkill("F", HaruSwordsmanship.Skills[HaruSkillId.Issen], sword.GetCooldownMs(HaruSkillId.Issen));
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
        _bannerTimer = 2.0f;
    }

    private void OnSynergyTriggered(string displayName, string subtitle, int bonusDamage)
    {
        ShowSynergyBanner($"{displayName}! (+{bonusDamage})", subtitle);
    }

    private void RefreshRelicSummary()
    {
        var state = GameState.Instance;
        if (state is null) return;

        var profile = state.BuildProfile;
        if (profile.Equipped.Count == 0)
        {
            _relicSummaryLabel.Text = "장착 유물 없음 · 웨이브 클리어 시 3지선다 선택";
            return;
        }

        string syn = profile.ActiveSynergyNotes.Count > 0
            ? " | " + string.Join(", ", profile.ActiveSynergyNotes)
            : "";
        _relicSummaryLabel.Text = $"유물 {profile.Equipped.Count}종 · 최종 ×{profile.MultiplicativeDamage:0.00} · 시너지 ×{profile.SynergyPowerMultiplier:0.00}{syn}";
    }

    private static string FormatSkill(string key, HaruSkillSpec spec, int cdMs)
    {
        string cd = cdMs > 0 ? $" ({cdMs / 1000.0:0.0}s)" : "";
        return $"[{key}] {spec.Name}({spec.RoleTag}){cd}";
    }
}
