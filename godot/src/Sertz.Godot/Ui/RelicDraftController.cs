using Godot;
using Sertz.Core.Relics;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// 직관적 3지선다 Balatro식 유물 빌드 카드 선택 UI.
/// 각 카드는 [고유 규칙] · [대가(트레이드오프)] · [시너지 태그]를 명확히 보여준다.
/// </summary>
public partial class RelicDraftController : Control
{
    [Signal] public delegate void RelicChosenEventHandler(string relicId);

    public bool EquipOnClaim { get; private set; }
    private HBoxContainer _cardsRow = null!;

    public override void _Ready()
    {
        _cardsRow = GetNode<HBoxContainer>("Backdrop/Center/VBox/CardsRow");
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
    }

    public void ShowOffers(IReadOnlyList<RelicDraftOffer> offers)
    {
        foreach (Node child in _cardsRow.GetChildren())
        {
            child.QueueFree();
        }

        var gs = GameState.Instance!;
        int count = gs.EquippedRelics.Count;
        bool canEquip = count < RelicLoadout.Capacity;
        bool campaign = gs.RunMode == GameRunMode.StoryCampaign;
        GetNode<Label>("Backdrop/Center/VBox/Header").Text = $"유물 하나를 고르세요   ·   장착 {count} / {RelicLoadout.Capacity}";
        GetNode<Label>("Backdrop/Center/VBox/Hint").Text = !campaign
            ? "수련에서 선택한 유물은 이번 수련에만 적용됩니다."
            : canEquip ? "카드를 누르면 바로 장착합니다. 전투가 끝나면 가방 → 유물에서 바꿀 수 있어요."
                       : "빈 칸이 없어 선택한 유물을 보관합니다. 가방 → 유물에서 교체하세요.";
        Button? first = null;
        foreach (var offer in offers)
        {
            var column = new VBoxContainer();
            column.AddThemeConstantOverride("separation", 10);
            _cardsRow.AddChild(column);
            var card = BuildCardButton(offer, gs, canEquip);
            column.AddChild(card);
            first ??= card;
            if (!canEquip) continue;
            var keep = new Button
            {
                Text = campaign ? "보관만" : "장착 없이 다음 전투",
                CustomMinimumSize = new Vector2(0, 48),
                AccessibilityName = $"{offer.Relic.Name} 장착하지 않기",
            };
            CombatHudController.StyleRpgButton(keep, new Color("1d2542"), new Color("767da6"));
            keep.Pressed += () => Choose(offer.Relic.Id, false);
            column.AddChild(keep);
        }

        Visible = true;
        first?.GrabFocus();
        GetTree().Paused = true;
    }

    private Button BuildCardButton(RelicDraftOffer offer, GameState gs, bool canEquip)
    {
        var relic = offer.Relic;
        string rarityLabel = relic.Rarity switch
        {
            RelicRarity.Ancient => "★ 고대 유물",
            RelicRarity.Resonant => "◆ 공명 유물",
            _ => "● 서약 유물",
        };

        string tags = string.Join(" · ", relic.Tags.Select(RelicCatalog.TagDisplayName));
        string synNote = canEquip && offer.MatchesCurrentSynergy
            ? $"\n공명  {string.Join(" · ", offer.MatchedTags.Select(RelicCatalog.TagDisplayName))}"
            : "";
        int hp = gs.GetEffectiveCombatStats().MaxHp;
        var before = canEquip ? gs.BuildProfile : RelicCatalog.BuildProfile([]);
        var after = RelicCatalog.BuildProfile(before.Equipped.Append(relic));
        string preview = $"{(canEquip ? "장착 후" : "단독 장착 시")}   최대 HP {before.MaxHealth(hp)} → {after.MaxHealth(hp)}\n"
            + $"받는 피해 ×{before.IncomingDamageTakenMultiplier:0.##} → ×{after.IncomingDamageTakenMultiplier:0.##}\n"
            + $"시너지 피해 ×{before.SynergyPowerMultiplier:0.##} → ×{after.SynergyPowerMultiplier:0.##}";

        var btn = new Button
        {
            CustomMinimumSize = new Vector2(370, 437),
            Icon = ItemArt.Icon(relic.Id),
            IconAlignment = HorizontalAlignment.Center,
            VerticalIconAlignment = VerticalAlignment.Top,
            TextureFilter = TextureFilterEnum.Nearest,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Alignment = HorizontalAlignment.Left,
            Text = $"{rarityLabel}   ·   {(canEquip ? "장착" : "보관")}\n{relic.Name}\n{tags}{synNote}\n\n[규칙] {relic.RuleSummary}\n\n[대가] {relic.TradeoffSummary}\n\n{preview}",
        };

        Color border = new(relic.Rarity switch
        {
            RelicRarity.Ancient => "eabe73",
            RelicRarity.Resonant => "c39afc",
            _ => "77c5d8",
        });
        CombatHudController.StyleRpgButton(btn, new Color("151c35"), border);
        foreach (var state in new[] { "normal", "hover", "pressed", "focus" })
        {
            var panel = btn.GetThemeStylebox(state);
            panel.ContentMarginLeft = panel.ContentMarginRight = 18;
        }
        btn.AddThemeFontSizeOverride("font_size", 17);
        btn.AddThemeConstantOverride("line_spacing", 4);
        btn.Pressed += () => Choose(relic.Id, canEquip);

        return btn;
    }

    private void Choose(string id, bool equip)
    {
        if (!Visible) return;
        EquipOnClaim = equip;
        Visible = false;
        GetTree().Paused = false;
        EmitSignal(SignalName.RelicChosen, id);
    }
}
