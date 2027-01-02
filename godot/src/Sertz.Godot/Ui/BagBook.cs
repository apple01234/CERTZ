using Godot;
using Sertz.Core.Progression;
using Sertz.Godot.Autoload;
using Sertz.Godot.Entities;

namespace Sertz.Godot.Ui;

/// <summary>Two equal parchment leaves, even when the comparison takes the portrait's place.</summary>
internal static class BagBook
{
    internal static readonly Color Ink = new("482b26");

    internal static MarginContainer Page(HBoxContainer spread)
    {
        var sheet = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (var edge in new[] { "left", "top", "right", "bottom" })
            sheet.AddThemeConstantOverride("margin_" + edge, edge is "left" or "right" ? 34 : 26);
        spread.AddChild(sheet);
        return sheet;
    }

    internal static void Bind(HBoxContainer spread)
    {
        spread.AddThemeConstantOverride("separation", 0);
        spread.Draw += () =>
        {
            int w = (int)spread.Size.X, h = (int)spread.Size.Y;
            void Bar(int x, int y, int width, int height, string color) =>
                spread.DrawRect(new Rect2(x, y, width, height), new Color(color));
            Bar(0, 12, w, h - 12, "2e1c25");
            Bar(3, 7, w - 6, h - 11, "86432a");
            Bar(6, 10, w - 12, h - 18, "d6944f");
            Bar(9, 12, w - 18, h - 22, "532f26");
            int fold = (int)spread.GetChild<Control>(1).Position.X;
            foreach (bool right in new[] { false, true })
            {
                int x = right ? fold + 2 : 11, width = right ? w - x - 11 : fold - x - 2;
                Bar(x, 5, width, h-17, "a57646");
                Bar(x+3, 5, width-6, h-19, "ead198");
                Bar(x+5, 2, width-10, h-19, "b18958");
                Bar(x+7, 0, width-14, h-20, "fff1c7");
                Bar(x+7, 4, width-14, h-25, right ? "f4e3b9" : "f8eac3");
                int edge = right ? x : x + width;
                foreach (var (offset, color) in new[] { (19,"e6cc98"), (12,"d8b37d"), (6,"b08659") })
                    Bar(right ? edge : edge-offset, 6, offset, h-24, color);
                for (int i = 0; i < 6; i++)
                {
                    int left = right ? x + width-21 : x+7, y = i%2 == 0 ? 4 : h-25;
                    Bar(left + i*2, y, 3, 4 + i%3*2, "cfb381");
                }
            }
            // Bound thread and a two-tailed ribbon along the spine.
            for (int y = 25; y < h-42; y+=24) Bar(fold-1,y,2,10,"cf9b61");
            Bar(fold-11, 1, 22, 44, "962f31");
            Bar(fold-7, 1, 3, 42, "efae51");
            for (int i=0;i<5;i++)
            {
                Bar(fold-11,45+i*2,10-i*2,2,"962f31");
                Bar(fold+1+i*2,45+i*2,10-i*2,2,"962f31");
            }
        };
        spread.SortChildren += spread.QueueRedraw;
    }

    internal static PixelBox Tile(string bg, string edge, int padding = 6)
    {
        return PixelBox.Shared(new Color(bg), new Color(edge), 2, padding, Math.Max(4, padding - 2), new Color("96744488"));
    }

    internal static void Button(Button button, bool active = false)
    {
        button.AddThemeStyleboxOverride("normal", active ? Tile("874330", "5b3029") : Tile("edd098", "aa7847"));
        button.AddThemeStyleboxOverride("hover", Tile("fff1ba", "a65a2a"));
        button.AddThemeStyleboxOverride("pressed", Tile("ae5130", "542622"));
        button.AddThemeStyleboxOverride("disabled", Tile("decba2", "af936d"));
        button.AddThemeStyleboxOverride("focus", PixelBox.Shared(Colors.Transparent, new Color("1f7064"), 3, expand: 2));
        button.AddThemeColorOverride("font_color", active ? new Color("fff2cb") : Ink);
        button.AddThemeColorOverride("font_disabled_color", new Color("65523d"));
        button.AddThemeColorOverride("font_hover_color", Ink);
        button.AddThemeColorOverride("font_focus_color", active ? new Color("fff2cb") : Ink);
    }

    internal static void Slots(ScrollContainer list, GridContainer grid)
    {
        int count = grid.GetChildCount();
        grid.Name = "BagSlots";
        // Two rows on a short page; keep the last row aligned even when filtering or resizing.
        for (int i = 0; i < Math.Max(3, 8 - count); i++)
        {
            var slot = new Panel { CustomMinimumSize = new(0, 120), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            slot.AddThemeStyleboxOverride("panel", Tile("d8c396", "b29563"));
            grid.AddChild(slot);
        }
        void Fit()
        {
            // Account for canvas stretch: a phone and a tablet can have identical logical viewports.
            float width = list.Size.X - list.GetVScrollBar().GetCombinedMinimumSize().X;
            float physical = width * list.GetViewport().GetScreenTransform().Scale.X;
            int columns = Math.Clamp((int)((width + 10) / (OathUi.Touch ? 166 : 156)), 2, 4);
            if (OathUi.Touch) columns = Math.Min(columns, Math.Max(2, (int)(physical / 142)));
            grid.Columns = columns;
            int total = Math.Max(2, (count + columns - 1) / columns) * columns;
            for (int i = count; i < grid.GetChildCount(); i++) grid.GetChild<Control>(i).Visible = i < total;
        }
        list.Resized += Fit;
        var viewport = list.GetViewport();
        viewport.SizeChanged += Fit;
        list.TreeExiting += () => viewport.SizeChanged -= Fit;
        Fit();
    }

    internal static void Portrait(VBoxContainer side, BattleLook look, EffectiveCombatStats stats, int hp)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 18);
        side.AddChild(row);
        var frame = new PanelContainer { CustomMinimumSize = new(173, 164) };
        frame.AddThemeStyleboxOverride("panel", Tile("efd494", "825039", 5));
        row.AddChild(frame);
        var view = new Control { ClipContents = true };
        frame.AddChild(view);
        foreach (string layer in new[] { "sky", "land" })
        {
            var landscape = new TextureRect { Texture = GD.Load<Texture2D>($"res://assets/title/{layer}.webp"),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered };
            view.AddChild(landscape);
            landscape.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
        var model = new Sprite2D { Position = new(81, 143) };
        view.AddChild(model);
        _ = new CastAnimation(model, look.Id, 1.78f);
        var values = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        values.AddThemeConstantOverride("separation", 3);
        row.AddChild(values);
        int index = 0;
        foreach (var (name, value) in new[] { ("최대 체력", $"{hp:N0}"), ("공격력", $"{stats.Attack:N0}"),
            ("방어력", $"{stats.Defense:N0}"), ("치명타 확률", $"{stats.CritRate*100:0.#}%"),
            ("보스 피해", $"{stats.BossDamageMultiplier*100:0.#}%") })
        {
            var bg = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            bg.AddThemeStyleboxOverride("panel", PixelBox.Shared(new Color(index++%2==0 ? "e6ce9e" : "f1dfb5"), Colors.Transparent, 0));
            values.AddChild(bg);
            var bar = new HBoxContainer();
            bg.AddChild(bar);
            var key = new Label { Text = "  "+name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var score = new Label { Text = value+"  " };
            OathUi.Text(key, OathUi.Touch ? 20 : 17, Ink);
            OathUi.Text(score, OathUi.Touch ? 20 : 17, new Color("773521"));
            bar.AddChild(key);
            bar.AddChild(score);
        }
    }
}
