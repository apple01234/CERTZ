using Godot;

namespace Sertz.Godot.Ui;

/// <summary>
/// 도트 창틀. 둥근 모서리 대신 테두리 두께만 한 계단 두 칸으로 깎고, 그림자는 번짐 없이 한 도트만 내린다.
/// </summary>
[Tool, GlobalClass]
public partial class PixelBox : StyleBox
{
    [Export] public Color BgColor { get; set; } = Colors.Transparent;
    [Export] public Color BorderColor { get; set; } = Colors.White;
    [Export] public Color ShadowColor { get; set; } = Colors.Transparent;
    [Export] public int Border { get; set; } = 2;
    [Export] public int ExpandMargin { get; set; }
    public bool Inlay { get; set; }

    // The game's fixed palette is shared for the process lifetime. Releasing thousands of
    // managed StyleBoxes as menus leave the tree can race Godot 4.8's RefCounted finalizer.
    private readonly record struct Swatch(Color Fill, Color Edge, int Width, int X, int Y, Color Shadow, int Expand, bool Inlay);
    private static readonly Dictionary<Swatch, PixelBox> Palette = new();

    // Main-thread only. Callers must not modify a shared style after attaching it.
    internal static PixelBox Shared(Color fill, Color edge, int width = 2, int x = -1, int y = -1,
        Color shadow = default, int expand = 0, bool inlay = false)
    {
        var key = new Swatch(fill, edge, width, x, y, shadow, expand, inlay);
        if (Palette.TryGetValue(key, out var box)) return box;
        return Palette[key] = new PixelBox
        {
            BgColor = fill, BorderColor = edge, Border = width, ShadowColor = shadow, ExpandMargin = expand, Inlay = inlay,
            ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y,
        };
    }

    public override Rect2 _GetDrawRect(Rect2 rect) => rect.Grow(ExpandMargin + Border);

    public override void _Draw(Rid canvas, Rect2 rect)
    {
        var at = rect.Position.Round() - Vector2.One * ExpandMargin;
        var size = rect.Size.Round() + Vector2.One * ExpandMargin * 2;
        float d = Border, w = size.X, h = size.Y;
        if (w < d * 2 || h < d * 2) return;
        // Badges and thin bars lose one step instead of two.
        float cut = Mathf.Min(w, h) < d * 8 ? d : d * 2;

        void Fill(float x, float y, float width, float height, Color color)
        {
            if (width > 0 && height > 0 && color.A > 0)
                RenderingServer.CanvasItemAddRect(canvas, new Rect2(at + new Vector2(x, y), new Vector2(width, height)), color);
        }

        Fill(cut, h, w - cut * 2, d, ShadowColor);
        if (cut > d)
        {
            Fill(cut, d, w - cut * 2, d, BgColor);
            Fill(cut, h - cut, w - cut * 2, d, BgColor);
            foreach (float x in new[] { d, w - cut })
            {
                Fill(x, d, d, d, BorderColor);
                Fill(x, h - cut, d, d, BorderColor);
                Fill(x, h - d, d, d, ShadowColor);
            }
        }
        Fill(0, h - cut, d, d, ShadowColor);
        Fill(w - d, h - cut, d, d, ShadowColor);
        Fill(d, cut, w - d * 2, h - cut * 2, BgColor);
        Fill(cut, 0, w - cut * 2, d, BorderColor);
        Fill(cut, h - d, w - cut * 2, d, BorderColor);
        Fill(0, cut, d, h - cut * 2, BorderColor);
        Fill(w - d, cut, d, h - cut * 2, BorderColor);
        if (Inlay)
        {
            foreach (float x in new[] { 0f, w - 1 })
            foreach (float y in new[] { 0f, h - 1 })
            {
                float dx = x == 0 ? 1 : -1, dy = y == 0 ? 1 : -1;
                Fill(x + dx * (dx > 0 ? 5 : 38), y + dy * 4, 34, 1, OathUi.Gold);
                Fill(x + dx * 4, y + dy * (dy > 0 ? 5 : 17), 1, 13, OathUi.Gold);
                Fill(x + dx * 8 - 1, y + dy * 8 - 1, 3, 3, OathUi.Gold);
            }
        }
    }
}
