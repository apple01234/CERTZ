using Godot;

namespace Sertz.Godot.World;

/// <summary>
/// 원·고리·선을 부드러운 곡선 대신 필드 타일과 같은 굵기의 도트로 그린다. _Draw 안에서만 호출한다.
/// </summary>
internal static class PixelDraw
{
    public const float Dot = 3f;

    public static void Disc(CanvasItem item, Vector2 center, float radius, Color color, float dot = Dot)
        => Ring(item, center, radius / 2, radius, color, dot);

    /// <summary>radius는 고리 두께의 가운데를 지난다. 두께가 반지름의 두 배면 속이 찬 원이다.</summary>
    public static void Ring(CanvasItem item, Vector2 center, float radius, float width, Color color, float dot = Dot)
    {
        float outer = radius + width / 2, inner = Mathf.Max(0, radius - width / 2);
        if (outer <= 0) return;
        int rows = Mathf.CeilToInt(outer / dot);
        for (int row = -rows; row < rows; row++)
        {
            float y = (row + .5f) * dot;
            float far = Half(outer, y, dot), near = Half(inner, y, dot);
            if (far <= 0) continue;
            // A thin ring still needs one dot in every row it crosses.
            if (inner > 0 && near >= far) near = far - dot;
            if (near <= 0)
            {
                item.DrawRect(new Rect2(center + new Vector2(-far, row * dot), new Vector2(far * 2, dot)), color);
                continue;
            }
            item.DrawRect(new Rect2(center + new Vector2(-far, row * dot), new Vector2(far - near, dot)), color);
            item.DrawRect(new Rect2(center + new Vector2(near, row * dot), new Vector2(far - near, dot)), color);
        }
    }

    private static float Half(float radius, float y, float dot)
        => Mathf.Abs(y) >= radius ? 0 : Mathf.Round(Mathf.Sqrt(radius * radius - y * y) / dot) * dot;

    /// <summary>from에서 sweep(라디안)만큼의 호. 두께와 색은 진행도 0~1로 정한다.</summary>
    public static void Arc(CanvasItem item, Vector2 center, float radius, float from, float sweep,
        Func<float, float> width, Func<float, Color> color, float maxWidth)
    {
        if (Mathf.IsZeroApprox(sweep)) return;
        float sign = Mathf.Sign(sweep), span = Mathf.Abs(sweep);
        float outer = radius + maxWidth / 2, inner = Mathf.Max(0, radius - maxWidth / 2);
        int cells = Mathf.CeilToInt(outer / Dot);
        for (int y = -cells; y < cells; y++)
        {
            // Only scan the two strips that can touch the arc. Round outwards so the
            // original pixel-center test still decides exact boundary ties.
            float row = (y + .5f) * Dot;
            int end = Mathf.CeilToInt(Mathf.Sqrt(Mathf.Max(0, outer * outer - row * row)) / Dot);
            int start = Mathf.FloorToInt(Mathf.Sqrt(Mathf.Max(0, inner * inner - row * row)) / Dot);
            for (int x = start; x < end; x++)
            {
                DrawPixel(-x - 1, y);
                DrawPixel(x, y);
            }
        }

        void DrawPixel(int x, int y)
        {
            var p = new Vector2(x + .5f, y + .5f) * Dot;
            float off = Mathf.Abs(p.Length() - radius);
            if (off > maxWidth / 2) return;
            float t = Mathf.PosMod((p.Angle() - from) * sign, Mathf.Tau) / span;
            if (t <= 1 && off <= width(t) / 2)
                item.DrawRect(new Rect2(center + new Vector2(x, y) * Dot, Vector2.One * Dot), color(t));
        }
    }

    public static void Line(CanvasItem item, Vector2 from, Vector2 to, float width, Color color)
    {
        var step = to - from;
        int count = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(step.X), Mathf.Abs(step.Y)) / Dot);
        for (int i = 0; i < count; i++)
        {
            var p = ((from + step * i / count) / Dot).Round() * Dot;
            item.DrawRect(new Rect2(p - Vector2.One * width / 2, Vector2.One * width), color);
        }
    }

    /// <summary>볼록 다각형을 도트 줄로 채운다.</summary>
    public static void Fill(CanvasItem item, Vector2[] points, Color color)
    {
        float top = points.Min(p => p.Y), bottom = points.Max(p => p.Y);
        for (float row = Mathf.Floor(top / Dot) * Dot; row < bottom; row += Dot)
        {
            float y = row + Dot / 2, left = float.MaxValue, right = float.MinValue;
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 a = points[i], b = points[(i + 1) % points.Length];
                if (a.Y > y == b.Y > y) continue;
                float x = a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X);
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x);
            }
            left = Mathf.Round(left / Dot) * Dot;
            right = Mathf.Round(right / Dot) * Dot;
            if (right > left) item.DrawRect(new Rect2(left, row, right - left, Dot), color);
        }
    }
}
