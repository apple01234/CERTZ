using Godot;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.World;

/// <summary>
/// 트라우마 기반 Camera2D 셰이크.
/// AccessibilitySettings의 흔들림 강도(0~100%)를 항상 반영한다.
/// </summary>
public partial class CameraShake2D : Camera2D
{
    [Export] public float MaxOffsetPx { get; set; } = 18f;
    [Export] public float DecayPerSecond { get; set; } = 2.6f;

    private double _trauma;

    public void AddTrauma(double amount, bool alreadyScaled = false)
    {
        double scale = alreadyScaled ? 1 : AccessibilitySettings.Instance?.Current.ClampedShake ?? 1.0;
        if (scale <= 0.001) return;
        _trauma = Math.Clamp(_trauma + amount * scale, 0.0, 1.0);
    }

    public override void _Process(double delta)
    {
        if (_trauma <= 0.001)
        {
            Offset = Vector2.Zero;
            return;
        }

        _trauma = Math.Max(0.0, _trauma - DecayPerSecond * delta);
        float shake = (float)(_trauma * _trauma) * MaxOffsetPx;
        Offset = new Vector2(
            (float)GD.RandRange(-shake, shake),
            (float)GD.RandRange(-shake, shake)
        );
    }
}
