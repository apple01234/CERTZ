using Godot;

namespace Sertz.Godot.World;

/// <summary>
/// 월드 공간 플로팅 데미지·치명타·회복·교감(화해) 팝업 텍스트.
/// </summary>
public partial class FloatingPopup2D : Node2D
{
    private Label _label = null!;
    private float _elapsed;
    private float _duration = 0.72f;
    private Vector2 _velocity = new(0, -54f);

    public static void Spawn(Node parent, Vector2 globalPos, string text, Color color, int fontSize = 18)
    {
        var popup = new FloatingPopup2D
        {
            GlobalPosition = globalPos + new Vector2((float)GD.RandRange(-14.0, 14.0), -36f),
            ZIndex = 20,
        };
        popup._label = new Label
        {
            Text = text,
            Position = new Vector2(-90, -14),
            Size = new Vector2(180, 28),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        popup._label.AddThemeFontSizeOverride("font_size", fontSize);
        popup._label.AddThemeColorOverride("font_color", color);
        popup._label.AddThemeColorOverride("font_outline_color", new Color("0b0a14"));
        popup._label.AddThemeConstantOverride("outline_size", 5);
        popup.AddChild(popup._label);
        parent.AddChild(popup);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;
        Position += _velocity * dt;
        _velocity.Y *= 0.94f;

        float t = Mathf.Clamp(_elapsed / _duration, 0f, 1f);
        Modulate = new Color(1, 1, 1, 1f - t * t);
        if (_elapsed >= _duration)
        {
            QueueFree();
        }
    }
}
