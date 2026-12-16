using Godot;

namespace Sertz.Godot.Ui;

// Coordinates and pivots come from TitlePoster.tsx and the original 1024 × 571 kit.

public partial class TitleScreenController
{
    private readonly Node2D _stage = new(), _logo = new();
    private static Texture2D Art(string layer) => GD.Load<Texture2D>($"res://assets/title/{layer}.webp");

    private void Poster()
    {
        _stage.TextureFilter = _logo.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        var poster = GetNode<Node2D>("Poster");
        poster.AddChild(_stage);
        var camera = new Node2D { Position = new Vector2(512, 354), Scale = Vector2.One * 1.012f };
        _stage.AddChild(camera);
        var world = new Node2D { Position = new Vector2(-512, -354) };
        camera.AddChild(world);
        Oscillate(camera, "scale", Vector2.One * 1.03f, Vector2.One * 1.012f, 11);

        void Plane(string layer, float travel, double duration)
        {
            var plane = new Sprite2D { Texture = Art(layer), Position = new Vector2(512 - travel, 285.5f) };
            world.AddChild(plane);
            if (layer == "sky") plane.Scale = Vector2.One * 1.045f;
            Oscillate(plane, "position:x", 512 + travel, 512 - travel, duration);
        }

        void Character(string layer, int x, int y, int footX, int footY, double phase)
        {
            var actor = new Sprite2D
            {
                Texture = Art(layer), Centered = false, Position = new Vector2(footX, footY),
                Offset = new Vector2(x - footX, y - footY)
            };
            world.AddChild(actor);
            if (layer == "slime")
            {
                Oscillate(actor, "scale", new Vector2(1.045f, .945f), new Vector2(.955f, 1.055f), 1);
                return;
            }
            Oscillate(actor, "position:y", footY - 1.8f, footY + 1.8f, 2).CustomStep(phase);
            Oscillate(actor, "rotation_degrees", .65f, -.65f, 4).CustomStep(phase * 2);
        }

        Plane("sky", 7, 38);
        Plane("land", 1.3f, 4);
        Plane("front", 2.4f, 4);
        Character("mage", 504, 275, 603, 449, 0);
        Character("hero", 670, 247, 743, 461, .89);
        Character("archer", 797, 275, 875, 455, 1.72);
        Character("slime", 586, 415, 625, 471, 0);

        poster.AddChild(_logo);

        void Word(string name, int x, int y, double delay)
        {
            var part = new Sprite2D { Centered = false, Texture = Art(name), Position = new Vector2(x, y + 14),
                Modulate = new Color(1, 1, 1, 0) };
            _logo.AddChild(part);
            var rise = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            rise.TweenProperty(part, "position:y", y, .9).SetDelay(delay);
            rise.TweenProperty(part, "modulate:a", 1f, .75).SetDelay(delay);
        }
        Word("ornament", 5, 67, .4);
        Word("line1", 88, 0, .4);
        Word("line2", 0, 87, .62);
        Word("line3", 103, 167, .84);
    }

    private Tween Oscillate(Node target, string property, Variant high, Variant low, double seconds)
    {
        var tween = CreateTween().SetLoops().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(target, property, high, seconds);
        tween.TweenProperty(target, property, low, seconds);
        return tween;
    }

    private void LayoutPoster()
    {
        float scale = Mathf.Max(Size.X / 1024, Size.Y / 571);
        _stage.Scale = Vector2.One * scale;
        Vector2 crop = (Size - new Vector2(1024, 571) * scale) * .5f;
        // At 32:9 a centered crop cuts off the party's feet. Shift the landscape, not the logo.
        crop.Y = Mathf.Min(crop.Y, Size.Y - 490 * scale);
        _stage.Position = crop;

        // Keep the menu below the title while the landscape covers the viewport.
        float center = Mathf.Max(221, Size.X * .276f);
        float logoScale = Mathf.Min(scale, Mathf.Min((Size.Y - 405) / 232, Size.X * .44f / 388));
        float y = Mathf.Max(26, (Size.Y - 232 * logoScale - 320) * .5f);
        _logo.Position = new Vector2(center - 194 * logoScale, y);
        _logo.Scale = Vector2.One * logoScale;
        GetNode<PanelContainer>("Menu").Position = new Vector2(center - 195, y + 232 * logoScale + 22).Round();
    }
}
