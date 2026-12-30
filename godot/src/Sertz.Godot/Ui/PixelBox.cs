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
    }
}
