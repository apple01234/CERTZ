using Godot;

namespace Sertz.Godot.Ui;

internal static class OathUi
{
    internal static bool Touch => VirtualTouchControls.Enabled;
    internal static readonly Color Ink = new("10112af9"), Slate = new("222545"), Edge = new("575982"),
        Lilac = new("64459e"), Light = new("cebaff"), Gold = new("ffda87");

    // Count cutouts once, in canvas units. Android safe areas are in display pixels.
    internal static Vector2 Inset(Control control)
    {
        if (!OS.HasFeature("mobile")) return Vector2.Zero;
        var safe = DisplayServer.GetDisplaySafeArea();
        var screen = DisplayServer.ScreenGetSize();
        if (!safe.HasArea() || screen.X <= 0 || screen.Y <= 0) return Vector2.Zero;
        var padding = safe.Position.Max(screen - safe.End);
        return ((Vector2)padding * control.GetViewportRect().Size / (Vector2)screen).Ceil();
    }

    internal static void Window(Control owner, PanelContainer panel, Vector2 desktop, int mobileGap = 12)
    {
        panel.AddThemeStyleboxOverride("panel", Frame());
        void Fit()
        {
            var margin = Inset(owner) + Vector2.One * mobileGap;
            var available = owner.Size - margin * 2;
            panel.CustomMinimumSize = Touch ? available : desktop.Min(available);
        }
        owner.Resized += Fit;
        Fit();
    }

    internal static PixelBox Frame(int margin = 0)
    {
        var box = new PixelBox { BgColor = Ink, BorderColor = new Color("8781be"), Border = 2,
            ShadowColor = new Color("07081bbf"), Inlay = true };
        box.SetContentMarginAll(margin);
        return box;
    }

    internal static void Button(Button button, bool active = false, int size = 18)
    {
        CombatHudController.StyleRpgButton(button, active ? Lilac : Slate, active ? Light : Edge);
        button.AddThemeFontSizeOverride("font_size", Touch ? Math.Max(20, size) : size);
        button.AddThemeColorOverride("font_color", active ? new Color("fff4d1") : new Color("e6e7ff"));
        if (Touch) button.CustomMinimumSize = button.CustomMinimumSize.Max(new Vector2(0, 56));
    }

    internal static void Text(Label label, int size, Color color)
    {
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
    }
}
