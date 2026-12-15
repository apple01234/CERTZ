using Godot;

namespace Sertz.Godot.World;

/// <summary>
/// AntialiasedLine2D 플러그인을 활용해 선명한 판타지 액션 RPG 검기 궤적(Slash Arc)을 생성한다.
/// - 1·2·3단 콤보 방향과 버서커 각성 여부에 따라 호의 반경·방향·색상이 달라진다.
/// </summary>
public static class CombatSlashTrail2D
{
    private const string AntialiasedLineScriptPath = "res://addons/antialiased_line2d/antialiased_line2d.gd";

    public static void SpawnSlash(Node parent, Vector2 origin, Vector2 facing, int comboStep, bool berserker)
    {
        Vector2 dir = facing.LengthSquared() > 0.001f ? facing.Normalized() : Vector2.Right;
        float baseAngle = dir.Angle();

        var line = new Line2D
        {
            GlobalPosition = origin + new Vector2(0, -16f),
            Width = comboStep >= 3 ? 11f : 7.5f,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true,
            ZIndex = 12,
        };

        if (ResourceLoader.Exists(AntialiasedLineScriptPath)
            && ResourceLoader.Load<GDScript>(AntialiasedLineScriptPath) is { } aaScript)
        {
            line.SetScript(aaScript);
        }

        float radius = comboStep switch
        {
            1 => 54f,
            2 => 60f,
            _ => 72f,
        };
        float sweep = comboStep >= 3 ? 2.15f : 1.55f;
        float sign = comboStep == 2 ? -1f : 1f;

        const int segments = 12;
        var pts = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float angle = baseAngle + sign * Mathf.Lerp(-sweep * 0.5f, sweep * 0.5f, t);
            pts[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        line.Points = pts;

        var widthCurve = new Curve();
        widthCurve.AddPoint(new Vector2(0f, 0.15f));
        widthCurve.AddPoint(new Vector2(0.55f, 1.0f));
        widthCurve.AddPoint(new Vector2(1f, 0.10f));
        line.WidthCurve = widthCurve;

        var grad = new Gradient();
        if (berserker)
        {
            grad.SetColor(0, new Color(0.95f, 0.22f, 0.36f, 0.0f));
            grad.AddPoint(0.5f, new Color(1.0f, 0.42f, 0.48f, 0.92f));
            grad.SetColor(grad.GetPointCount() - 1, new Color(1.0f, 0.86f, 0.55f, 0.95f));
        }
        else
        {
            grad.SetColor(0, new Color(0.55f, 0.72f, 0.96f, 0.0f));
            grad.AddPoint(0.5f, new Color(0.85f, 0.70f, 0.42f, 0.88f));
            grad.SetColor(grad.GetPointCount() - 1, new Color(1.0f, 0.95f, 0.78f, 0.96f));
        }
        line.Gradient = grad;

        parent.AddChild(line);

        var tween = line.CreateTween().SetParallel(true);
        tween.TweenProperty(line, "modulate:a", 0.0f, 0.18f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(line, "scale", new Vector2(1.16f, 1.16f), 0.18f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.Chain().TweenCallback(Callable.From(() => line.QueueFree()));
    }
}
