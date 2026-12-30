using Godot;

namespace Sertz.Godot.World;

/// <summary>
/// 검기 궤적(Slash Arc)과 저스트 회피·보스 페이즈 전환 충격파 링(Shockwave Ring)을 도트로 그린다.
/// 노드를 확대하면 도트까지 커지므로 반지름만 키운다.
/// </summary>
public partial class CombatSlashTrail2D : Line2D
{
    private float _radius, _from, _sweep;
    private Color[] _steps = [];

    public static void SpawnSlash(Node parent, Vector2 origin, Vector2 facing, int comboStep, bool berserker)
    {
        Vector2 dir = facing.LengthSquared() > 0.001f ? facing.Normalized() : Vector2.Right;
        float radius = comboStep switch
        {
            1 => 54f,
            2 => 60f,
            _ => 72f,
        };
        float sweep = (comboStep >= 3 ? 2.15f : 1.55f) * (comboStep == 2 ? -1f : 1f);
        Color[] steps = berserker
            ? [new(0.95f, 0.22f, 0.36f, 0.45f), new(1.0f, 0.42f, 0.48f, 0.92f), new(1.0f, 0.86f, 0.55f, 0.95f)]
            : [new(0.55f, 0.72f, 0.96f, 0.45f), new(0.85f, 0.70f, 0.42f, 0.88f), new(1.0f, 0.95f, 0.78f, 0.96f)];
        new CombatSlashTrail2D
        {
            GlobalPosition = origin + new Vector2(0, -16f), Width = comboStep >= 3 ? 13f : 10f, ZIndex = 12,
            _from = dir.Angle() - sweep / 2, _sweep = sweep, _steps = steps,
        }.Play(parent, radius, radius * 1.16f, 0.18f, Tween.TransitionType.Quad);
    }

    public static void SpawnShockwave(Node parent, Vector2 origin, Color color, float startRadius = 24f, float endScale = 3.2f, float duration = 0.32f)
        => new CombatSlashTrail2D
        {
            GlobalPosition = origin + new Vector2(0, -14f), Width = 6, ZIndex = 13, DefaultColor = color,
        }.Play(parent, startRadius, startRadius * endScale, duration, Tween.TransitionType.Cubic);

    private void Play(Node parent, float start, float end, float duration, Tween.TransitionType growth)
    {
        _radius = start;
        parent.AddChild(this);
        var tween = CreateTween().SetParallel();
        tween.TweenMethod(Callable.From<float>(radius =>
        {
            _radius = radius;
            QueueRedraw();
        }), start, end, duration).SetTrans(growth).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "modulate:a", 0.0f, duration).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.Chain().TweenCallback(Callable.From(QueueFree));
    }

    public override void _Draw()
    {
        if (_steps.Length == 0)
        {
            PixelDraw.Ring(this, Vector2.Zero, _radius, Width, DefaultColor);
            return;
        }
        PixelDraw.Arc(this, Vector2.Zero, _radius, _from, _sweep,
            t => Width * Mathf.Max(.3f, 1 - Mathf.Abs(t - .55f) * 1.7f),
            t => _steps[Mathf.Min((int)(t * _steps.Length), _steps.Length - 1)], Width);
    }
}
