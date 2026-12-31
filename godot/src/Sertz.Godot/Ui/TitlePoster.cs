using Godot;
using Sertz.Core.Narrative;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

public partial class TitleScreenController
{
    private readonly Node2D _stage = new(), _logo = new();
    private readonly CastPortrait _hero = new() { Name = "Lead" };
    private readonly BoxContainer _looks = new() { Name = "BattleLooks", Vertical = !OathUi.Touch };
    private Button _outfits = null!;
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
        _costume.AddThemeFontSizeOverride("font_size", 22);
        if (OathUi.Touch)
        {
            _looks.Hide();
            _outfits = new Button { Name = "Outfits", Text = "외형 변경" };
            AddChild(_outfits);
            OathUi.Button(_outfits, true, 23);
            _outfits.Pressed += () =>
            {
                _looks.Visible = !_looks.Visible;
                _outfits.Text = _looks.Visible ? "접기" : "외형 변경";
            };
        }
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
        if (!IsInsideTree()) return;
        // Both the landscape (3px art dots) and the logo (2px) land on whole screen pixels.
        float zoom = GetViewportTransform().Scale.Y;
        float cover = Mathf.Max(Size.X / 1024, Size.Y / 571);
        float scale = Mathf.Ceil(cover * 1.015f * 3 * zoom) / (3 * zoom);
        _stage.Scale = Vector2.One * scale;
        Vector2 crop = (Size - new Vector2(1024, 571) * scale) * .5f;
        _stage.Position = crop.Round();
        var inset = OathUi.Inset(this);
        float right = Size.X * (OathUi.Touch ? .722f : .68f);
        _hero.Place(right, Size.Y + 3, Mathf.Min(Size.Y * .995f, Size.X * .6f));
        var row = _looks.GetCombinedMinimumSize();
        _looks.Size = row;
        _looks.Position = OathUi.Touch ? new Vector2(Math.Min(right - row.X / 2, Size.X - inset.X - row.X - 24), Size.Y - row.Y - 110 - inset.Y).Round()
            : new Vector2(Size.X - row.X - 42, (Size.Y - row.Y) / 2).Round();
        _costume.Size = new Vector2(280, OathUi.Touch ? 64 : 50);
        _costume.Position = new Vector2(right - (OathUi.Touch ? 232 : 140), Size.Y - _costume.Size.Y - 30 - inset.Y).Round();
        if (OathUi.Touch)
        {
            _outfits.Size = new Vector2(170, 64);
            _outfits.Position = _costume.Position + new Vector2(290, 0);
        }

        // Keep the menu below the title while the landscape covers the viewport.
        var menu = GetNode<PanelContainer>("Menu");
        var min = menu.GetCombinedMinimumSize();
        float center = Mathf.Max(inset.X + min.X / 2 + 24, Size.X * .26f);
        float available = Size.Y - inset.Y * 2 - min.Y - 80;
        // A single physical pixel per logo dot can exceed the whole window at tiny sizes.
        float fit = Mathf.Clamp(available / 232, 0, 1.35f);
        float dots = Mathf.Floor(fit * 2 * zoom);
        float logoScale = dots >= 1 ? dots / (2 * zoom) : fit;
        float y = Mathf.Max(inset.Y + 12, (Size.Y - 232 * logoScale - min.Y - 35) * .5f);
        _logo.Position = new Vector2(center - 194 * logoScale, y).Round();
        _logo.Scale = Vector2.One * logoScale;
        menu.Size = min;
        menu.Position = new Vector2(center - min.X / 2, y + 232 * logoScale + 30).Round();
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
