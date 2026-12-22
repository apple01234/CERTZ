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

        Plane("sky", 7, 38);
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
        _looks.AddThemeConstantOverride("separation", 12);
        _costume.AddThemeFontSizeOverride("font_size", 25);
        var ribbon = new TextureRect { MouseFilter = MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = new GradientTexture2D { Gradient = new Gradient {
                Offsets = [0, .26f, .74f, 1],
                Colors = [new Color("201b3c00"), new Color("201b3cf0"), new Color("201b3cf0"), new Color("201b3c00")] } } };
        _costume.AddChild(ribbon);
        ribbon.ShowBehindParent = true;
        ribbon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _costume.AddThemeColorOverride("font_color", new Color("ffefc7"));
        _costume.AddThemeColorOverride("font_outline_color", new Color("211837"));
        _costume.AddThemeConstantOverride("outline_size", 3);
        static StyleBoxFlat Frame(string edge, int width)
        {
            var box = new StyleBoxFlat { BgColor = new Color("231d42ed"), BorderColor = new Color(edge),
                ShadowSize = 5, ShadowColor = new Color("15123288") };
            box.SetCornerRadiusAll(12);
            box.SetBorderWidthAll(width);
            box.SetContentMarginAll(5);
            return box;
        }
        void ShowLook(BattleLook chosen, bool interactive = false)
        {
            _hero.Pose(chosen, interactive ? Live2DReaction.Happy : Live2DReaction.Idle);
            _costume.Text = $"전투 외형   ·   {chosen.Name}";
            foreach (Button item in _looks.GetChildren())
            {
                bool active = item.Name == chosen.Id;
                item.ButtonPressed = active;
                item.Modulate = active ? Colors.White : new Color("d6d3e7");
                item.Scale = Vector2.One * (active ? 1.09f : 1);
            }
        }
        var normal = Frame("c0c8eb", 2);
        var chosen = Frame("ffdb88", 5);
        var hover = Frame("fffdef", 3);
        foreach (var look in BattleLook.Choices)
        {
            var item = new Button { Name = look.Id, CustomMinimumSize = new(84,84), PivotOffset = new(42,42),
                Icon = look.Face, IconAlignment = HorizontalAlignment.Center, ExpandIcon = true,
                TextureFilter = TextureFilterEnum.Linear, ToggleMode = true, AccessibilityName = $"{look.Name} 전투 외형",
                TooltipText = $"{look.Name} 외형으로 전투 · 이야기와 능력치는 그대로예요" };
            item.AddThemeStyleboxOverride("normal", normal);
            item.AddThemeStyleboxOverride("pressed", chosen);
            item.AddThemeStyleboxOverride("hover_pressed", chosen);
            item.AddThemeStyleboxOverride("hover", hover);
            item.AddThemeStyleboxOverride("focus", new StyleBoxFlat { BgColor = new Color("ffffff30") });
            item.Pressed += () =>
            {
                if (GameState.Instance!.Look != look) settings.ChooseBattleLook(look);
                ShowLook(look, interactive: true);
                AudioManager.Instance?.PlayVoiceBlip(look.Name);
            };
            _looks.AddChild(item);
        }
        ShowLook(GameState.Instance!.Look);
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
        _stage.Position = crop;
        float right = Size.X * .715f;
        _hero.Place(right, Size.Y + 3, Mathf.Min(Size.Y * .995f, Size.X * .6f));
        var row = _looks.GetCombinedMinimumSize();
        _looks.Size = row;
        _looks.Position = new Vector2(right - row.X / 2, Size.Y - row.Y - 38).Round();
        _costume.Size = new Vector2(row.X, 44);
        _costume.Position = _looks.Position - new Vector2(0, 54);

        // Keep the menu below the title while the landscape covers the viewport.
        float center = Mathf.Max(221, Size.X * .276f);
        float logoScale = Mathf.Min(scale, Mathf.Min((Size.Y - 405) / 232, Size.X * .44f / 388));
        float y = Mathf.Max(26, (Size.Y - 232 * logoScale - 320) * .5f);
        _logo.Position = new Vector2(center - 194 * logoScale, y);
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
