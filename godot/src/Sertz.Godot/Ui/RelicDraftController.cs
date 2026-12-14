using Godot;
using Sertz.Core.Relics;

namespace Sertz.Godot.Ui;

/// <summary>
/// 직관적 3지선다 Balatro식 유물 빌드 카드 선택 UI.
/// 각 카드는 [고유 규칙] · [대가(트레이드오프)] · [시너지 태그]를 명확히 보여준다.
/// </summary>
public partial class RelicDraftController : Control
{
    [Signal] public delegate void RelicChosenEventHandler(string relicId);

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

        Button? first = null;
        foreach (var offer in offers)
        {
            var card = BuildCardButton(offer);
            _cardsRow.AddChild(card);
            first ??= card;
        }

        Visible = true;
        first?.GrabFocus();
        GetTree().Paused = true;
    }

    private Button BuildCardButton(RelicDraftOffer offer)
    {
        var relic = offer.Relic;
        string rarityLabel = relic.Rarity switch
        {
            RelicRarity.Ancient => "★ 고대 유물",
            RelicRarity.Resonant => "◆ 공명 유물",
            _ => "● 서약 유물",
        };

        string tags = string.Join(" · ", relic.Tags.Select(RelicCatalog.TagDisplayName));
        string synNote = offer.MatchesCurrentSynergy
            ? $"\n[시너지 공명! {string.Join(", ", offer.MatchedTags.Select(RelicCatalog.TagDisplayName))}]"
            : "";

        var btn = new Button
        {
            CustomMinimumSize = new Vector2(320, 260),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Alignment = HorizontalAlignment.Left,
            Text = $"{rarityLabel}\n{relic.Name}\n태그: {tags}{synNote}\n\n[규칙] {relic.RuleSummary}\n\n[대가] {relic.TradeoffSummary}",
        };

        btn.Pressed += () =>
        {
            Visible = false;
            GetTree().Paused = false;
            EmitSignal(SignalName.RelicChosen, relic.Id);
        };

        return btn;
    }
}
