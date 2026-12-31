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
    private readonly Button _equip = new() { Name = "EquipReward", Text = "장착하기" };
    private readonly Button _keep = new() { Name = "KeepReward" };
    private readonly Label _selection = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private string? _pending;

    public override void _Ready()
    {
        _cardsRow = GetNode<HBoxContainer>("Backdrop/Center/VBox/CardsRow");
        var stack = GetNode<VBoxContainer>("Backdrop/Center/VBox");
        stack.AddThemeConstantOverride("separation", 12);
        OathUi.Text(stack.GetNode<Label>("Header"), 30, OathUi.Gold);
        OathUi.Text(stack.GetNode<Label>("Hint"), OathUi.Touch ? 21 : 18, new Color("e1ddff"));
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 14);
        stack.AddChild(actions);
        OathUi.Text(_selection, 22, OathUi.Gold);
        actions.AddChild(_selection);
        foreach (var button in new[] { _keep, _equip })
        {
            button.CustomMinimumSize = new(244, OathUi.Touch ? 64 : 52);
            OathUi.Button(button, button == _equip, 21);
            button.Pressed += () => { if (!button.Disabled && _pending is { } id) Choose(id, button == _equip); };
            actions.AddChild(button);
        }
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
    }

    public void ShowOffers(IReadOnlyList<RelicDraftOffer> offers)
    {
        foreach (Node child in _cardsRow.GetChildren())
        {
            _cardsRow.RemoveChild(child);
            child.QueueFree();
        }

        var gs = GameState.Instance!;
        int count = gs.EquippedRelics.Count;
        bool canEquip = count < RelicLoadout.Capacity;
        bool campaign = gs.RunMode == GameRunMode.StoryCampaign;
        GetNode<Label>("Backdrop/Center/VBox/Header").Text = $"유물 하나를 고르세요   ·   장착 {count} / {RelicLoadout.Capacity}";
        GetNode<Label>("Backdrop/Center/VBox/Hint").Text = !campaign
            ? "수련에서 선택한 유물은 이번 수련에만 적용됩니다."
            : canEquip ? "카드를 선택한 뒤 장착하거나 보관하세요. 전투가 끝나면 유물 메뉴에서 바꿀 수 있어요."
                       : "장착 칸이 가득 찼어요. 보관할 유물을 고르세요.";
        _pending = null;
        _equip.Visible = canEquip;
        _keep.Text = campaign ? "보관만 하기" : "장착 없이 다음 전투";
        _equip.Disabled = _keep.Disabled = true;
        _selection.Text = "유물을 선택하세요";
        var group = new ButtonGroup();
        Button? first = null;
        foreach (var offer in offers)
        {
            var card = BuildCardButton(offer, gs, canEquip);
            card.ToggleMode = true;
            card.ButtonGroup = group;
            card.Pressed += () =>
            {
                _pending = offer.Relic.Id;
                _selection.Text = $"선택   ·   {offer.Relic.Name}";
                _equip.Disabled = !canEquip;
                _keep.Disabled = false;
            };
            _cardsRow.AddChild(card);
            first ??= card;
        }

        Visible = true;
        if (!OathUi.Touch) first?.GrabFocus();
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
            CustomMinimumSize = OathUi.Touch ? new((Size.X - 100 - 2 * OathUi.Inset(this).X) / 3, 438) : new(380, 448),
            Icon = ItemArt.Icon(relic.Id),
            IconAlignment = HorizontalAlignment.Center,
            VerticalIconAlignment = VerticalAlignment.Top,
            TextureFilter = TextureFilterEnum.Nearest,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Alignment = HorizontalAlignment.Left,
            Text = $"{rarityLabel}   ·   {relic.Name}\n{tags}{synNote}\n\n규칙   {relic.RuleSummary}\n대가   {relic.TradeoffSummary}\n\n{preview}",
        };

        Color border = new(relic.Rarity switch
        {
            RelicRarity.Ancient => "eabe73",
            RelicRarity.Resonant => "c39afc",
            _ => "77c5d8",
        });
        CombatHudController.StyleRpgButton(btn, new Color("1b1c39"), border);
        btn.AddThemeStyleboxOverride("pressed", CombatHudController.MakeRpgPanel(new Color("402f62"), OathUi.Gold, 3, 6));
        foreach (var state in new[] { "normal", "hover", "pressed", "focus" })
        {
            var panel = btn.GetThemeStylebox(state);
            panel.ContentMarginLeft = panel.ContentMarginRight = 18;
        }
        btn.AddThemeFontSizeOverride("font_size", OathUi.Touch ? 20 : 18);
        btn.AddThemeConstantOverride("line_spacing", 4);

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
