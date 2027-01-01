using Godot;
using Sertz.Core.Combat;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.World;

// One short-lived pixel trace per cast, independent of the number of enemies hit.
internal partial class SkillTrace2D : Node2D
{
    private Vector2 _source;
    private string _family = "";
    private HaruSkillSpec _skill = null!;
    private float _age;

    public static void ShowCast(Node parent, Vector2 origin, Vector2 target, string family, HaruSkillSpec spec)
    {
        float intensity = (float)(AccessibilitySettings.Instance?.Current.ClampedFlash ?? 1);
        if (intensity <= 0) return;
        var center = spec.Aim == SkillAim.Around ? origin : target;
        var trace = new SkillTrace2D
        {
            Position = center + Vector2.Up * 24, ZIndex = 8, _source = origin - center,
            _family = family, _skill = spec, Modulate = new Color(1, 1, 1, intensity)
        };
        parent.AddChild(trace);
        var tween = trace.CreateTween().SetParallel();
        tween.TweenMethod(Callable.From<float>(age => { trace._age = age; trace.QueueRedraw(); }), 0f, 1f, .27);
        tween.TweenProperty(trace, "modulate:a", 0f, .27).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Chain().TweenCallback(Callable.From(trace.QueueFree));
    }

    public override void _Draw()
    {
        var color = new Color(_family switch
        {
            "ranger" => "63eebe", "mage" => _skill.Id == HaruSkillId.ResonanceDetonate ? "bc85ff" : "60cfff",
            _ => _skill.Id is HaruSkillId.Issen or HaruSkillId.ResonanceDetonate ? "4cdde7" : "ffb456"
        });
        void Ray(Vector2 from, Vector2 to)
        {
            PixelDraw.Line(this, from, to, 9, new Color(color, .65f));
            PixelDraw.Line(this, from, to, 3, Colors.White);
        }
        if (_skill.Aim is SkillAim.Single or SkillAim.Pierce)
        {
            var axis = -_source.Normalized();
            var tip = _skill.Aim == SkillAim.Pierce ? _source + axis * _skill.Reach : Vector2.Zero;
            Ray(_source.Lerp(tip, .72f * _age), tip);
            for (int i = -1; i <= 1; i += 2) Ray(tip - axis * 24 + axis.Orthogonal() * (i * 12), tip);
            if (_family == "ranger" && _skill.Aim == SkillAim.Single)
                PixelDraw.Ring(this, Vector2.Zero, 42 - 21 * _age, 5, color);
            return;
        }
        float radius = _skill.Aim == SkillAim.Burst ? HaruSkillSpec.BurstRadius : _skill.Reach;
        PixelDraw.Ring(this, Vector2.Zero, radius * (.28f + .72f * _age), 5, color);
        if (_family == "mage" && _skill.Id == HaruSkillId.ResonanceDetonate)
        {
            Ray(new(12, -126), new(-21, -60));
            Ray(new(-21, -60), new(12, -72));
            Ray(new(12, -72), Vector2.Zero);
        }
        else if (_family == "mage")
        {
            for (int i = 0; i < 6; i++)
            {
                var axis = Vector2.Up.Rotated(Mathf.Tau * i / 6);
                var tip = axis * radius * (.6f + .4f * _age);
                Ray(axis * radius * _age, tip);
                Ray(tip - axis.Rotated(.6f) * 18, tip);
                Ray(tip - axis.Rotated(-.6f) * 18, tip);
            }
        }
        else if (_skill.Aim == SkillAim.Around)
            PixelDraw.Ring(this, Vector2.Zero, radius * (.14f + .58f * _age), 9, new Color("b6ffff", .8f));
        else
            for (int i = -2; i <= 2; i++)
            {
                var tip = new Vector2(32 * i, Mathf.Abs(i) * -15 + _age * 64);
                Ray(tip + new Vector2(21, -78), tip);
            }
    }
}
