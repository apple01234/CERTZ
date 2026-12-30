using Godot;
using Sertz.Core.Narrative;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

public partial class TitleScreenController
{
    private readonly Node2D _stage = new(), _logo = new();
    private readonly CastPortrait _hero = new() { Name = "Lead" };
    private readonly HBoxContainer _looks = new() { Name = "BattleLooks" };
    private readonly Label _costume = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private static Texture2D Art(string layer) => GD.Load<Texture2D>($"res://assets/title/{layer}.webp");

    private void Poster(DesktopMenu settings)
    {
        _stage.TextureFilter = _logo.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        var poster = GetNode<Node2D>("Poster");
        poster.AddChild(_stage);
        var camera = new Node2D { Position = new Vector2(512, 354), Scale = Vector2.One };
        _stage.AddChild(camera);
        var world = new Node2D { Position = new Vector2(-512, -354) };
        camera.AddChild(world);

        void Plane(string layer, float travel, double duration)
        {
            var plane = new Sprite2D { Texture = Art(layer), Position = new Vector2(512 - travel, 285.5f) };
            world.AddChild(plane);
            Oscillate(plane, "position:x", 512 + travel, 512 - travel, duration);
        }

        Plane("sky", 5, 38);
        Plane("land", 1.3f, 4);
        Plane("front", 2.4f, 4);
        poster.AddChild(_hero);
        poster.AddChild(_logo);
        OutfitPicker(settings);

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

    private void OutfitPicker(DesktopMenu settings)
    {
        AddChild(_costume);
        AddChild(_looks);
        _costume.AddThemeFontSizeOverride("font_size", 25);
        _costume.VerticalAlignment = VerticalAlignment.Center;
        _costume.AddThemeStyleboxOverride("normal", new PixelBox { BgColor = new Color("201b3cf0"), BorderColor = new Color("8d7bb8") });
        _costume.AddThemeColorOverride("font_color", new Color("ffefc7"));
        _costume.AddThemeColorOverride("font_outline_color", new Color("211837"));
        _costume.AddThemeConstantOverride("outline_size", 3);
        BattleLookRow.Populate(_looks, (chosen, interactive) =>
        {
            if (interactive && GameState.Instance!.Look != chosen) settings.ChooseBattleLook(chosen);
            _hero.Pose(chosen, interactive ? Live2DReaction.Happy : Live2DReaction.Idle);
            _costume.Text = $"전투 외형   ·   {chosen.Name}";
        });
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
        // Both the landscape (3px art dots) and the logo (2px) land on whole screen pixels.
        float zoom = GetViewportTransform().Scale.Y;
        float cover = Mathf.Max(Size.X / 1024, Size.Y / 571);
        float scale = Mathf.Ceil(cover * 1.015f * 3 * zoom) / (3 * zoom);
        _stage.Scale = Vector2.One * scale;
        Vector2 crop = (Size - new Vector2(1024, 571) * scale) * .5f;
        _stage.Position = crop.Round();
        float right = Size.X * .715f;
        _hero.Place(right, Size.Y + 3, Mathf.Min(Size.Y * .995f, Size.X * .6f));
        var row = _looks.GetCombinedMinimumSize();
        _looks.Size = row;
        _looks.Position = new Vector2(right - row.X / 2, Size.Y - row.Y - 38).Round();
        _costume.Size = new Vector2(row.X, 44);
        _costume.Position = _looks.Position - new Vector2(0, 54);

        // Keep the menu below the title while the landscape covers the viewport.
        float center = Mathf.Max(221, Size.X * .276f);
        float logoScale = Mathf.Min(cover, Mathf.Min((Size.Y - 405) / 232, Size.X * .44f / 388));
        float dots = Mathf.Ceil(logoScale * 2 * zoom) / (2 * zoom);
        bool roomy = 388 * dots <= Size.X * .47f && 232 * dots + 346 <= Size.Y;
        logoScale = roomy ? dots : Mathf.Max(1, Mathf.Floor(logoScale * 2 * zoom)) / (2 * zoom);
        float y = Mathf.Max(26, (Size.Y - 232 * logoScale - 320) * .5f);
        _logo.Position = new Vector2(center - 194 * logoScale, y).Round();
        _logo.Scale = Vector2.One * logoScale;
        GetNode<PanelContainer>("Menu").Position = new Vector2(center - 195, y + 232 * logoScale + 22).Round();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        Vector2? tapPos = @event switch
        {
            InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click => click.Position,
            InputEventScreenTouch { Pressed: true } touch => touch.Position,
            _ => null,
        };
        if (tapPos is Vector2 pos && _hero.TryTap(pos))
        {
            if (_hero.CurrentLook is BattleLook active)
            {
                AudioManager.Instance?.PlayVoiceBlip(active.Name);
            }
            GetViewport().SetInputAsHandled();
        }
    }
}
