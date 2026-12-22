using Godot;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

// The two image layers share a transform, including during layout changes and speaker entrances.
internal partial class CastPortrait : Sprite2D
{
    private readonly Sprite2D _blink = new() { Centered = false, Position = new(195, 207), Visible = false };
    private BattleLook? _look;
    private Tween? _entrance;

    public override void _Ready()
    {
        Centered = false;
        TextureFilter = TextureFilterEnum.Linear;
        AddChild(_blink);
        var loop = CreateTween().SetLoops();
        loop.TweenInterval(3.7);
        loop.TweenCallback(Callable.From(_blink.Show));
        loop.TweenInterval(.12);
        loop.TweenCallback(Callable.From(_blink.Hide));
    }

    public void Pose(BattleLook look)
    {
        Show();
        if (_look == look) return;
        _look = look;
        Texture = GD.Load<Texture2D>($"res://assets/illustrations/{look.Id}.webp");
        _blink.Texture = GD.Load<Texture2D>($"res://assets/illustrations/{look.Id}-blink.webp");
        _entrance?.Kill();
        Modulate = new Color(1, 1, 1, .45f);
        _entrance = CreateTween();
        _entrance.TweenProperty(this, "modulate:a", 1f, .16);
    }

    public void Place(float center, float bottom, float height)
    {
        float scale = height / 880;
        Scale = Vector2.One * scale;
        Position = new Vector2(center - 365 * scale, bottom - height).Round();
    }
}
