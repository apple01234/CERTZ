using Godot;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

// The title applies each pick immediately. The bag uses the same row for previews only.
internal static class BattleLookRow
{
    public static void Populate(HBoxContainer row, Action<BattleLook, bool> select)
    {
        row.AddThemeConstantOverride("separation", 12);
        static StyleBoxFlat Frame(string edge, int width)
        {
            var box = new StyleBoxFlat { BgColor = new Color("231d42ed"), BorderColor = new Color(edge),
                ShadowSize = 5, ShadowColor = new Color("19163677") };
            box.SetCornerRadiusAll(12);
            box.SetBorderWidthAll(width);
            box.SetContentMarginAll(5);
            return box;
        }
        void ShowLook(BattleLook chosen, bool interactive)
        {
            foreach (Button item in row.GetChildren())
            {
                bool active = item.Name == chosen.Id;
                item.ButtonPressed = active;
                item.Modulate = active ? Colors.White : new Color("d6d3e7");
                item.Scale = Vector2.One * (active ? 1.07f : 1);
            }
            select(chosen, interactive);
            if (interactive) AudioManager.Instance?.PlayVoiceBlip(chosen.Name);
        }
        var normal = Frame("c0c8eb", 2);
        var chosen = Frame("ffdb88", 5);
        var hover = Frame("fffdef", 3);
        var focus = Frame("b3faff", 2);
        focus.BgColor = Colors.Transparent;
        focus.SetExpandMarginAll(4);
        foreach (var look in BattleLook.Choices)
        {
            var item = new Button { Name = look.Id, CustomMinimumSize = new(84,84), PivotOffset = new(42,42),
                Icon = look.Face, IconAlignment = HorizontalAlignment.Center, ExpandIcon = true,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear, ToggleMode = true, AccessibilityName = $"{look.Name} 전투 외형",
                TooltipText = $"{look.Name} 전투 외형" };
            item.AddThemeStyleboxOverride("normal", normal);
            item.AddThemeStyleboxOverride("pressed", chosen);
            item.AddThemeStyleboxOverride("hover_pressed", chosen);
            item.AddThemeStyleboxOverride("hover", hover);
            item.AddThemeStyleboxOverride("focus", focus);
            item.Pressed += () => ShowLook(look, true);
            row.AddChild(item);
        }
        ShowLook(GameState.Instance!.Look, false);
    }
}
