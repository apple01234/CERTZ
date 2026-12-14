using Godot;
using System.Collections.Generic;
using System.Text.Json;

namespace Sertz.Godot.World;

/// <summary>Lilac World locations. Coordinates are measured at the actors' feet.</summary>
public partial class StoryWorld : Node2D
{
    private const string Art = "res://assets/story/";
    private const float Clearance = 34;
    private sealed record Prop(string Key, float X, float Y, float Width);
    private sealed record Room(int Width, int Height, int Cols, int Rows, int Entry, int Focus, int Exit,
        bool[] Open, string Description, string Background, int[] Ground, int[] Border, int[] Detail, Prop[] Props);

    public Rect2 Bounds { get; private set; }
    public Vector2 Start { get; private set; }
    public Vector2 Npc { get; private set; }
    public Vector2 Entrance { get; private set; }
    public Sprite2D? Sword { get; private set; }
    public AnimatedSprite2D Gate { get; private set; } = null!;
    public Sprite2D Marker { get; private set; } = null!;
    public Vector2 Exit { get; private set; }
    public Vector2 Focus { get; private set; }
    public string Description { get; private set; } = "";

    private readonly List<Rect2> _walls = [];
    private readonly List<Rect2> _floor = [];
    private readonly AStarGrid2D _grid = new() { DiagonalMode = AStarGrid2D.DiagonalModeEnum.Never };
    private Vector2 _cell;

    public static bool HasRoom(string id) => global::Godot.FileAccess.FileExists(Art + id + ".json");

    public static Vector2 Waypoint(Node2D actor, Vector2 goal) =>
        actor.GetParent().GetNodeOrNull<StoryWorld>("StoryWorld")?.Waypoint(actor.GlobalPosition, goal) ?? goal;

    public void Setup(string id, string previous, string next)
    {
        var data = JsonSerializer.Deserialize<Room>(global::Godot.FileAccess.GetFileAsString(Art + id + ".json"))
            ?? throw new InvalidDataException($"Missing story world {id}");
        YSortEnabled = true;
        TextureFilter = TextureFilterEnum.Nearest;
        Bounds = new Rect2(0, 0, data.Width, data.Height);
        Description = data.Description;
        _cell = Bounds.Size / new Vector2(data.Cols, data.Rows);
        var light = new Color(id switch
        {
            "lilacworld1x3" => "bcbfdf",
            "lilacworld1x4" => "948dab",
            "lilacworld2x1" => "f7d5b5",
            "lilacworld2x2" => "d4a7ad",
            "lilacworld2x3" => "c69998",
            "lilacworld2x4" => "b5b5d1",
            _ => "fff9ee"
        });
        var stone = id is "lilacworld1x3" or "lilacworld1x4" or "lilacworld2x3";
        var grade = stone ? null : new ShaderMaterial { Shader = GD.Load<Shader>(Art + "Meadow.gdshader") };
        RenderingServer.SetDefaultClearColor(stone ? new Color("100f1b") : new Color(data.Background).Darkened(.75f));

        var atlas = new TileSetAtlasSource
        {
            Texture = GD.Load<Texture2D>(Art + "Overworld.png"), TextureRegionSize = new(16, 16)
        };
        int columns = atlas.Texture.GetWidth() / 16;
        var tiles = new TileSet { TileSize = new(16, 16) };
        tiles.AddSource(atlas, 0);
        if (id == "lilacworld1x1")
        {
            for (int row = 1; row <= 2; row++)
            {
                var wave = new Vector2I(0, row);
                atlas.CreateTile(wave);
                atlas.SetTileAnimationColumns(wave, 4);
                atlas.SetTileAnimationFramesCount(wave, 4);
                atlas.SetTileAnimationSpeed(wave, 3.5f);
                atlas.SetTileAnimationMode(wave, TileSetAtlasSource.TileAnimationMode.RandomStartTimes);
            }
        }
        void Layer(string name, int[] cells, int depth)
        {
            var layer = new TileMapLayer
            {
                Name = name, TileSet = tiles,
                Material = grade, SelfModulate = name == "Border" && id != "lilacworld1x1" ? light.Darkened(stone ? .29f : .14f) : light,
                Scale = _cell / (4 * 16), ZIndex = depth,
                TextureFilter = TextureFilterEnum.Nearest
            };
            AddChild(layer);
            int stride = data.Cols * 4;
            for (int i = 0; i < cells.Length; i++)
            {
                int id = cells[i];
                if (id < 0) continue;
                var uv = new Vector2I(id % columns, id / columns);
                if (!atlas.HasTile(uv)) atlas.CreateTile(uv);
                layer.SetCell(new(i % stride, i / stride), 0, uv);
            }
        }
        Layer("Border", data.Border, -10);
        Layer("Ground", data.Ground, -9);
        Layer("Detail", data.Detail, -8);

        var solids = new StaticBody2D { Name = "Walls", CollisionLayer = 1, CollisionMask = 0 };
        AddChild(solids);
        BuildPaths(data, solids);
        foreach (var prop in data.Props) Place(prop, light);
        Vector2 Center(int cell) => new Vector2(cell % data.Cols + .5f, cell / data.Cols + .5f) * _cell;
        Entrance = Center(data.Entry);
        Start = SafePoint(Entrance + Vector2.Right * 115);
        Exit = Center(data.Exit);
        Focus = Center(data.Focus);
        Gate = Portal(Exit, next);
        if (previous.Length > 0) Portal(Entrance, previous);
        if (id is "lilacworld1x1" or "lilacworld1x2")
        {
            bool cliff = id == "lilacworld1x1";
            Npc = SafePoint(Start + new Vector2(188, -12));
            var actor = new Sprite2D
            {
                Texture = GD.Load<Texture2D>(Art + (cliff ? "lilac.png" : "register.png")),
                Hframes = 4, Vframes = 4, Position = Npc, Offset = new(0, -42)
            };
            AddChild(actor);
            AddShadow(actor);
            Caption(actor, cliff ? "라일락" : "레지스터", -102);
            var idle = actor.CreateTween().SetLoops();
            idle.TweenInterval(.6);
            idle.TweenCallback(Callable.From(() => actor.Frame = 1 - actor.Frame));
        }
        if (id == "lilacworld1x4")
        {
            Sword = Icon("item_wpn_greatsword", 64);
            Sword.Position = Focus + Vector2.Up * 30;
            var gleam = new Sprite2D
            {
                Texture = GD.Load<Texture2D>(Art + "glow.png"), ShowBehindParent = true,
                SelfModulate = new Color("7fdffff0"),
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add }
            };
            Sword.AddChild(gleam);
            var pulse = gleam.CreateTween().SetLoops().SetTrans(Tween.TransitionType.Sine);
            pulse.TweenProperty(gleam, "scale", Vector2.One * 1.55f, .94);
            pulse.TweenProperty(gleam, "scale", Vector2.One, .94);
        }
        Marker = Icon("quest_mark", 30);
        Marker.ZIndex = 5;
        Marker.Hide();
    }

    public static void AddShadow(Node2D actor)
    {
        actor.AddChild(new Sprite2D
        {
            Texture = GD.Load<Texture2D>(Art + "fx_ground_shadow.png"),
            Position = new Vector2(0, 3), ZIndex = -5, Scale = new Vector2(.48f, .36f)
        });
    }

    private static readonly Dictionary<string, Rect2> Regions = new()
    {
        ["house"] = new(96, 0, 80, 80), ["stall"] = new(288, 352, 80, 96),
        ["fence"] = new(40, 272, 32, 16), ["tree"] = new(80, 256, 32, 31),
        ["oak"] = new(224, 192, 32, 32), ["reef"] = new(179, 116, 29, 22),
        ["gate"] = new(409, 360, 62, 95), ["tower"] = new(0, 336, 48, 116),
        ["statue"] = new(128, 497, 32, 46), ["arch"] = new(168, 504, 48, 40),
        ["bars"] = new(400, 0, 16, 32), ["bones"] = new(433, 34, 15, 13),
        ["produce"] = new(416, 320, 16, 24), ["planter"] = new(512, 16, 16, 32),
        ["fountain"] = new(400, 144, 48, 48), ["crate"] = new(480, 0, 16, 16),
        ["barrel"] = new(529, 5, 16, 24), ["flag"] = new(54, 464, 26, 32),
        ["banner"] = new(80, 432, 16, 32), ["rocks"] = new(144, 181, 32, 26)
    };

    private void Place(Prop prop, Color tint)
    {
        var point = new Vector2(prop.X, prop.Y);
        if (prop.Key == "torch")
        {
            var torch = new Sprite2D
            {
                Texture = GD.Load<Texture2D>(Art + "cv_torch.png"), Position = point, Offset = new(0,-7),
                Hframes = 4, Scale = Vector2.One * prop.Width / 16
            };
            AddChild(torch);
            var halo = new Sprite2D
            {
                Texture = GD.Load<Texture2D>(Art + "glow.png"), Position = point + Vector2.Up * 23,
                SelfModulate = new Color("ff9a414d"), Scale = Vector2.One * 4, ZIndex = 1,
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add }
            };
            AddChild(halo);
            var flame = torch.CreateTween().SetLoops();
            flame.TweenInterval(.12);
            flame.TweenCallback(Callable.From(() =>
            {
                torch.Frame = (torch.Frame + 1) % 4;
                halo.Scale = Vector2.One * (torch.Frame % 2 == 0 ? 3.8f : 4.2f);
            }));
            return;
        }
        var region = Regions[prop.Key];
        var sprite = new Sprite2D
        {
            Texture = GD.Load<Texture2D>(Art + (prop.Key == "oak" ? "objects.png" : "Overworld.png")),
            RegionEnabled = true, RegionRect = region, SelfModulate = tint,
            Offset = Vector2.Up * region.Size.Y / 2, Position = point, Scale = Vector2.One * prop.Width / region.Size.X
        };
        if (prop.Key is "house" or "tree" or "oak" or "tower")
        {
            AddChild(new Sprite2D
            {
                Texture = GD.Load<Texture2D>(Art + "fx_ground_shadow.png"),
                Position = point, ZIndex = -6, SelfModulate = new Color(1,1,1,.42f),
                Scale = new Vector2(prop.Width / 126, prop.Width / 220)
            });
        }
        AddChild(sprite);
        var footprint = new Rect2(point + (sprite.Offset - region.Size / 2) * sprite.Scale, region.Size * sprite.Scale);
        if (prop.Width >= 85 && _floor.Exists(cell => cell.Grow(Clearance).Intersects(footprint)))
            FadeRoof(sprite);
    }

    private Sprite2D Icon(string name, int width)
    {
        var texture = GD.Load<Texture2D>(Art + name + ".webp");
        var sprite = new Sprite2D { Texture = texture, Scale = Vector2.One * width / texture.GetWidth() };
        AddChild(sprite);
        return sprite;
    }

    private AnimatedSprite2D Portal(Vector2 position, string label)
    {
        var frames = new SpriteFrames();
        for (int i = 0; i < 8; i++)
            frames.AddFrame("default", GD.Load<Texture2D>($"{Art}portal{i}.webp"));
        frames.SetAnimationSpeed("default", 10);
        var gate = new AnimatedSprite2D { SpriteFrames = frames, Position = position, Offset = new(0, -22) };
        AddChild(gate);
        gate.Play();
        Caption(gate, label, -81);
        return gate;
    }

    private static void Caption(Node2D parent, string text, int y)
    {
        var label = new Label
        {
            Text = text, Position = new(-135, y), Size = new(270, 26), ZIndex = 3,
            MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center
        };
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", new Color("fff0b8"));
        label.AddThemeColorOverride("font_outline_color", new Color("141224"));
        label.AddThemeConstantOverride("outline_size", 5);
        parent.AddChild(label);
    }

    // Village roofs extend past the blocked cells and over the northern alley.
    private static void FadeRoof(Sprite2D sprite)
    {
        var roof = new Area2D
        {
            CollisionLayer = 0, CollisionMask = 2 | 4, Monitorable = false, Position = sprite.Offset
        };
        roof.AddChild(new CollisionShape2D { Shape = new RectangleShape2D { Size = sprite.RegionRect.Size } });
        int occupants = 0;
        var initial = sprite.SelfModulate;
        roof.BodyEntered += _ =>
        {
            if (++occupants == 1) sprite.SelfModulate = new Color(1, 1, 1, .33f);
        };
        roof.BodyExited += _ =>
        {
            if (--occupants == 0) sprite.SelfModulate = initial;
        };
        sprite.AddChild(roof);
    }

    private void BuildPaths(Room data, StaticBody2D body)
    {
        _walls.Clear();
        _floor.Clear();
        _grid.Clear();
        _grid.Region = new(0, 0, data.Cols, data.Rows);
        _grid.CellSize = _cell;
        _grid.Offset = _cell / 2;
        _grid.Update();
        for (int y = 0; y < data.Rows; y++)
        {
            // Merge horizontal runs. The pathfinder, physical walls and spawn checks use one mask.
            int run = -1;
            for (int x = 0; x <= data.Cols; x++)
            {
                if (x < data.Cols && !data.Open[y * data.Cols + x])
                {
                    _grid.SetPointSolid(new(x, y), true);
                    if (run < 0) run = x;
                    continue;
                }
                if (x < data.Cols)
                    _floor.Add(new Rect2(new Vector2(x, y) * _cell, _cell).Grow(-Clearance));
                if (run < 0) continue;
                var wall = new Rect2(new Vector2(run, y) * _cell, new Vector2(x - run, 1) * _cell);
                run = -1;
                _walls.Add(wall);
                body.AddChild(new CollisionShape2D
                {
                    Position = wall.GetCenter(), Shape = new RectangleShape2D { Size = wall.Size }
                });
            }
        }
    }

    private bool Clear(Vector2 from, Vector2 to)
    {
        var passage = new Rect2(from, to - from).Abs().Grow(Clearance);
        foreach (var wall in _walls)
            if (wall.Intersects(passage)) return false;
        return true;
    }

    public bool IsOpen(Vector2 point) => Bounds.HasPoint(point) && Clear(point, point);

    public Vector2 SafePoint(Vector2 desired)
    {
        if (IsOpen(desired)) return desired;
        float best = float.PositiveInfinity;
        var result = Start;
        foreach (var cell in _floor)
        {
            var p = desired.Clamp(cell.Position, cell.End);
            float distance = p.DistanceSquaredTo(desired);
            if (distance < best) { best = distance; result = p; }
        }
        return result;
    }

    public Vector2 Waypoint(Vector2 from, Vector2 to)
    {
        var goal = SafePoint(to);
        var origin = SafePoint(from);
        if (Clear(origin, goal)) return goal;
        var path = _grid.GetPointPath((Vector2I)(origin / _cell), (Vector2I)(goal / _cell));
        // Skip aligned intermediate cells but keep a body-width gap at turns.
        for (int i = path.Length - 1; i > 0; i--)
            if (Clear(origin, path[i])) return path[i];
        return path.Length > 0 ? path[0] : origin;
    }
}
