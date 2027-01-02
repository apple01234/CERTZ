using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Sertz.Godot.Ui;
using Sertz.Core.Narrative;
using Sertz.Godot.Entities;

namespace Sertz.Godot.World;

/// <summary>Lilac World locations. Coordinates are measured at the actors' feet.</summary>
public partial class StoryWorld : Node2D
{
    private const string Art = "res://assets/story/";
    private const float Clearance = 34;

    private sealed record Prop(string Key, float X, float Y, float Width);
    private sealed record NpcSpec(string Id, string Name, string Sprite, string Kind, string QuestId,
        int VillageNpcIndex, string Anchor, float OffsetX, float OffsetY);
    private sealed record Room(int Width, int Height, int Cols, int Rows, int Entry, int Focus, int Exit,
        bool[] Open, string Description, string Background, string? Theme, string? AmbientLight,
        bool WaterAnim, NpcSpec[]? Npcs, int[] Ground, int[] Border, int[] Detail, Prop[] Props,
        int? Trail, int? Flower);

    public sealed record StoryNpc(string Id, string Name, string Kind, string QuestId, int VillageNpcIndex, Vector2 Position);

    public Rect2 Bounds { get; private set; }
    public Vector2 Start { get; private set; }
    public Vector2 Npc { get; private set; }
    public IReadOnlyList<StoryNpc> Npcs => _npcs;
    public Vector2 Entrance { get; private set; }
    public Sprite2D? Sword { get; private set; }
    public AnimatedSprite2D Gate { get; private set; } = null!;
    public Sprite2D Marker { get; private set; } = null!;
    public Vector2 Exit { get; private set; }
    public Vector2 Focus { get; private set; }
    public Vector2? SaveStarPos { get; private set; }
    public Vector2? MemoryFlowerPos { get; private set; }
    public Vector2? TrackedLandmark { get; set; }
    private Label? _flowerLabel, _starLabel;

    public bool OverlapsCaption(Vector2 hero)
    {
        // The interaction button names the object when its label would be on the player.
        bool overlaps = false;
        if (SaveStarPos is Vector2 star && _starLabel != null)
        {
            _starLabel.Visible = star.DistanceSquaredTo(hero) > 70 * 70;
            overlaps |= star.DistanceSquaredTo(hero) < 138 * 138;
        }
        if (MemoryFlowerPos is Vector2 flower && _flowerLabel != null)
        {
            _flowerLabel.Visible = flower.DistanceSquaredTo(hero) > 70 * 70;
            overlaps |= flower.DistanceSquaredTo(hero) < 138 * 138;
        }
        foreach (var npc in _npcs)
            if (npc.Position.DistanceSquaredTo(hero) < 130 * 130) return true;
        return overlaps || Entrance.DistanceSquaredTo(hero) < 148 * 148 || (Gate.Visible && Exit.DistanceSquaredTo(hero) < 148 * 148);
    }

    public void MarkFlowerHeard()
    {
        if (_flowerLabel == null) return;
        _flowerLabel.Text = "메아리 꽃 · 들음";
        _flowerLabel.AddThemeColorOverride("font_color", new Color("b2cfeb"));
    }
    public string Description { get; private set; } = "";
    public int GridCols { get; private set; }
    public int GridRows { get; private set; }
    public bool[] OpenMask { get; private set; } = [];

    private readonly List<Rect2> _walls = [];
    private readonly List<Rect2> _floor = [];
    private readonly List<StoryNpc> _npcs = [];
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
        GridCols = data.Cols;
        GridRows = data.Rows;
        OpenMask = data.Open;
        _cell = Bounds.Size / new Vector2(data.Cols, data.Rows);
        _npcs.Clear();

        var light = new Color(string.IsNullOrEmpty(data.AmbientLight) ? "fff9ee" : data.AmbientLight);
        var stone = data.Trail.HasValue || string.Equals(data.Theme, "stone", StringComparison.OrdinalIgnoreCase);
        if (data.Trail.HasValue) light = Colors.White;
        var meadow = Art + "may/" + id + ".png";
        bool painted = !stone && ResourceLoader.Exists(meadow);
        RenderingServer.SetDefaultClearColor(stone ? new Color("100f1b") : new Color(data.Background).Darkened(.75f));
        if (painted)
        {
            var texture = GD.Load<Texture2D>(meadow);
            AddChild(new Sprite2D { Name = "Meadow", Texture = texture, ZIndex = -9, Centered = false,
                Scale = Bounds.Size / texture.GetSize(), SelfModulate = light.Lerp(Colors.White, .45f) });
        }
        // The coast still needs the animated sea and the cliff face above the grass.
        if (!painted || data.WaterAnim) DrawTiles(data, stone, light, painted);

        var solids = new StaticBody2D { Name = "Walls", CollisionLayer = 1, CollisionMask = 0 };
        AddChild(solids);
        BuildPaths(data, solids);
        PlaceScenery(id, data, light);
        Vector2 Center(int cell) => new Vector2(cell % data.Cols + .5f, cell / data.Cols + .5f) * _cell;
        Entrance = Center(data.Entry);
        Start = SafePoint(Entrance + Vector2.Right * 115);
        Exit = Center(data.Exit);
        Focus = Center(data.Focus);
        Npc = Focus;
        Gate = Portal(Exit, next);
        if (previous.Length > 0) Portal(Entrance, previous);

        PlaceActors(id, data, data.Flower is int cell ? Center(cell) : null);
    }

    private void DrawTiles(Room data, bool stone, Color light, bool painted)
    {
        // Android GLES can lose all three lit receivers together. Keep the atlas and tint,
        // but let native canvas tiles draw independently of the light buffers on mobile.
        bool plainTiles = VirtualTouchControls.MobileRendering;
        var grade = stone || plainTiles ? null : new ShaderMaterial { Shader = GD.Load<Shader>(Art + "Meadow.gdshader") };

        var atlas = new TileSetAtlasSource
        {
            Texture = GD.Load<Texture2D>(Art + (data.Trail.HasValue ? "Trailwork.png" : "Overworld.png")), TextureRegionSize = new(16, 16)
        };
        int columns = atlas.Texture.GetWidth() / 16;
        var tiles = new TileSet { TileSize = new(16, 16) };
        tiles.AddSource(atlas, 0);
        if (data.WaterAnim)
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
            var layer = plainTiles ? new TileMapLayer() : LitLightingHelper.CreateTileMapLayer();
            layer.Name = name;
            layer.TileSet = tiles;
            if (layer.Material is null && grade is not null) layer.Material = grade;
            layer.SelfModulate = name == "Border" && !data.WaterAnim ? light.Darkened(stone ? .29f : .14f) : light;
            if (!stone) layer.SelfModulate *= new Color(1f, .88f, .98f);
            layer.Scale = _cell / (4 * 16);
            layer.ZIndex = depth;
            layer.TextureFilter = TextureFilterEnum.Nearest;
            AddChild(layer);
            int stride = data.Cols * 4;
            for (int i = 0; i < cells.Length; i++)
            {
                int tileId = cells[i];
                if (tileId < 0) continue;
                // Overworld atlas. Keep the coast, cliff lips, path edges and collision mask intact.
                // Use the solid grass swatch between tufts instead of tiling the same speckles.
                if (!stone)
                {
                    int x = i % stride, y = i / stride;
                    uint hash = unchecked((uint)(x * 73856093 ^ y * 19349663));
                    if (name == "Detail" && tileId is 320 or 321 && hash % 3 != 0) continue;
                    if (tileId is 0 or 365 or 405 && hash % 5 != 0) tileId = 1177;
                }
                var uv = new Vector2I(tileId % columns, tileId / columns);
                if (!atlas.HasTile(uv)) atlas.CreateTile(uv);
                layer.SetCell(new(i % stride, i / stride), 0, uv);
            }
            if (name == "Border" && data.WaterAnim)
            {
                // Extend water beyond the camera bounds during interpolation at the cliff.
                var sea = new Vector2I(3, 7);
                if (!atlas.HasTile(sea)) atlas.CreateTile(sea);
                int height = data.Rows * 4;
                for (int y = -10; y < height + 10; y++)
                for (int x = -16; x < stride + 16; x++)
                    if (x < 0 || x >= stride || y < 0 || y >= height)
                        layer.SetCell(new(x, y), 0, sea);
            }
        }
        Layer("Border", data.Border, -10);
        if (!painted) Layer("Ground", data.Ground, -9);
        Layer("Detail", data.Detail, -8);
    }

    private void PlaceActors(string id, Room data, Vector2? flower)
    {
        if (data.Npcs is { Length: > 0 })
        {
            foreach (var spec in data.Npcs)
            {
                var anchor = spec.Anchor switch
                {
                    "focus" => Focus,
                    "exit" => Exit,
                    "entrance" => Entrance,
                    _ => Start
                };
                var pos = SafePoint(anchor + new Vector2(spec.OffsetX, spec.OffsetY));
                var actor = new Sprite2D { Position = pos };
                string model = PortraitResolver.ResolvePortraitKey(spec.Name, Path.GetFileNameWithoutExtension(spec.Sprite));
                _ = new CastAnimation(actor, model);
                AddChild(actor);
                AddShadow(actor);
                Caption(actor, spec.Name, -96);
                actor.CreateTween().SetLoops().TweenProperty(actor, "frame", 11, 1.5).From(0);
                _npcs.Add(new StoryNpc(spec.Id, spec.Name, spec.Kind, spec.QuestId, spec.VillageNpcIndex, pos));
            }
            Npc = _npcs[0].Position;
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
            LitLightingHelper.AttachPointLight(Sword, Vector2.Zero, new Color("8eeeff"), 240f, 1.05f, 1.15f, "SwordLight");
            var pulse = gleam.CreateTween().SetLoops().SetTrans(Tween.TransitionType.Sine);
            pulse.TweenProperty(gleam, "scale", Vector2.One * 1.55f, .94);
            pulse.TweenProperty(gleam, "scale", Vector2.One, .94);
        }
        SaveStarPos = null;
        MemoryFlowerPos = null;
        PlaceStoryLandmarks(id, data, flower);

        Marker = Icon("quest_mark", 30);
        Marker.ZIndex = 5;
        Marker.Hide();
    }

    private void PlaceStoryLandmarks(string id, Room data, Vector2? trailFlower)
    {
        bool isSanctuary = id.EndsWith("v", StringComparison.Ordinal) || id == "village"
            || id.EndsWith("x1", StringComparison.Ordinal) || id.EndsWith("x4", StringComparison.Ordinal)
            || id.EndsWith("x5", StringComparison.Ordinal) || string.Equals(data.Theme, "stone", StringComparison.OrdinalIgnoreCase);

        if (isSanctuary)
        {
            var starPos = SafePoint(Start + new Vector2(46, -86));
            if (starPos.DistanceTo(Entrance) > 74 && starPos.DistanceTo(Exit) > 74 && starPos.DistanceTo(Focus) > 72)
            {
                SaveStarPos = starPos;
                _starLabel = SpawnAnimatedLandmark("save_star.png", starPos, new Color("ffd9665c"), 2.2f, "기억의 별", -44);
            }
        }

        var flowerPos = trailFlower ?? FlowerSpot(id);
        bool farFromStar = SaveStarPos is null || flowerPos.DistanceTo(SaveStarPos.Value) > 84;
        if (farFromStar && flowerPos.DistanceTo(Entrance) > 76 && flowerPos.DistanceTo(Exit) > 76 && flowerPos.DistanceTo(Focus) > 68)
        {
            MemoryFlowerPos = flowerPos;
            _flowerLabel = SpawnAnimatedLandmark("memory_flower.png", flowerPos, new Color("84d8ff52"), 1.9f, "메아리 꽃", -44);
        }
    }

    // Leave the shortest walk to the gate free. Prefer reachable side chambers,
    // with no overlap between the flower's interaction radius and a mandatory action.
    private Vector2 FlowerSpot(string id)
    {
        var main = _grid.GetPointPath((Vector2I)(Entrance / _cell), (Vector2I)(Exit / _cell));
        Vector2 best = SafePoint(Focus + new Vector2(-118, 76));
        if (main.Length == 0) return best;
        var preferred = Focus + _cell * new Vector2(id[^1] % 3 - 1, id[^1] % 2 == 0 ? -1 : 1);
        float score = -1;
        foreach (var cell in _floor)
        {
            var p = cell.GetCenter();
            if (p.DistanceTo(Entrance) < 200 || p.DistanceTo(Exit) < 200 || p.DistanceTo(Focus) < 200 ||
                p.DistanceTo(Start) < 200 || (SaveStarPos is Vector2 star && p.DistanceTo(star) < 180) ||
                _npcs.Any(n => n.Position.DistanceTo(p) < 200)) continue;
            float detour = main.Min(p.DistanceTo);
            if (detour < 95 || detour > 450) continue;
            // Prefer a short detour near mid-room to a long walk back from the gate.
            float rank = 400 - Math.Abs(detour - 300) - p.DistanceTo(preferred) * .18f;
            if (rank <= score || _grid.GetPointPath((Vector2I)(Start / _cell), (Vector2I)(p / _cell)).Length == 0) continue;
            score = rank;
            best = p;
        }
        return best;
    }

    private Label? SpawnAnimatedLandmark(string textureFile, Vector2 pos, Color glowColor, float glowScale, string label, int captionY)
    {
        if (!ResourceLoader.Exists(Art + textureFile)) return null;
        var anchor = new Node2D { Position = pos };
        AddChild(anchor);

        var sprite = new Sprite2D
        {
            Texture = GD.Load<Texture2D>(Art + textureFile),
            Hframes = 4,
            Offset = new Vector2(0, -8),
            Scale = Vector2.One * 2.2f,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        anchor.AddChild(sprite);

        var halo = new Sprite2D
        {
            Texture = GD.Load<Texture2D>(Art + "glow.png"),
            Position = new Vector2(0, -14),
            ShowBehindParent = true,
            SelfModulate = glowColor,
            Scale = Vector2.One * glowScale,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
        };
        anchor.AddChild(halo);
        LitLightingHelper.AttachPointLight(anchor, new Vector2(0, -14), new Color(glowColor.R, glowColor.G, glowColor.B, 1f), 210f, 0.9f, 1.2f, "LandmarkLight");
        var caption = Caption(anchor, label, captionY);

        var anim = sprite.CreateTween().SetLoops();
        anim.TweenInterval(0.24);
        anim.TweenCallback(Callable.From(() =>
        {
            sprite.Frame = (sprite.Frame + 1) % 4;
            halo.Scale = Vector2.One * (glowScale * (sprite.Frame % 2 == 0 ? 0.94f : 1.08f));
        }));
        return caption;
    }

    public static void AddShadow(Node2D actor, Vector2? scale = null)
    {
        actor.AddChild(new Sprite2D
        {
            Texture = GD.Load<Texture2D>(Art + "fx_ground_shadow.png"),
            Position = new Vector2(0, 2), ZIndex = -1, Scale = scale ?? new Vector2(.48f, .36f),
            ShowBehindParent = true,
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

    private void PlaceScenery(string id, Room data, Color light)
    {
        // Footprints stay on the blocked banks. Reserve breathing room for the shop fronts.
        Prop[] fronts = id switch
        {
            "village" => [new("red", 202, 212, 166), new("violet", 367, 212, 160),
                new("house", 1204, 212, 260), new("green", 346, 694, 193), new("house", 1160, 720, 246)],
            "lilacworld1x2" => [new("violet", 1010, 554, 197), new("red", 1210, 554, 197)],
            "lilacworld3v" => [new("keep", 1210, 213, 350), new("red", 318, 664, 193)],
            "lilacworld4v" or "lilacworld9v" => [new("keep", 280, 211, 348),
                new("green", 1145, 213, 170), new("violet", 1316, 213, 170), new("house", 1205, 716, 244)],
            "lilacworld1x3" => [new("keep", 2034, 401, 454)],
            _ => []
        };
        foreach (var prop in data.Props)
        {
            if (Array.Exists(fronts, f => Math.Abs(f.X - prop.X) < (f.Width + prop.Width) * .48f &&
                prop.Y > f.Y - f.Width * .55f && prop.Y < f.Y + prop.Width * .82f)) continue;
            Place(prop, light, data.Trail);
        }
        foreach (var front in fronts) Place(front, light, data.Trail);
    }

    private void Place(Prop prop, Color tint, int? trail)
    {
        var point = new Vector2(prop.X, prop.Y);
        if (prop.Key == "torch")
        {
            var torch = new Sprite2D
            {
                Texture = GD.Load<Texture2D>(Art + "cv_torch.png"), Position = point, Offset = new(0, -7),
                Hframes = 4, Scale = Vector2.One * prop.Width / 16,
                TextureFilter = TextureFilterEnum.Nearest,
            };
            AddChild(torch);
            var halo = new Sprite2D
            {
                Texture = GD.Load<Texture2D>(Art + "glow.png"), Position = Vector2.Up * 11,
                SelfModulate = new Color("ff9a414d"), Scale = Vector2.One * 1.4f, ShowBehindParent = true,
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add }
            };
            torch.AddChild(halo);
            LitLightingHelper.AttachPointLight(torch, new Vector2(0, -18), new Color("ffab54"), 230f, 0.95f, 1.3f, "TorchLight");
            var flame = torch.CreateTween().SetLoops();
            flame.TweenInterval(.12);
            flame.TweenCallback(Callable.From(() =>
            {
                torch.Frame = (torch.Frame + 1) % 4;
                halo.Scale = Vector2.One * (torch.Frame % 2 == 0 ? 1.32f : 1.48f);
            }));
            return;
        }
        string? propAsset = ResolveDedicatedPropAsset(prop.Key, point);
        Sprite2D sprite;
        Vector2 texSize;
        if (propAsset is not null && ResourceLoader.Exists(propAsset))
        {
            var tex = GD.Load<Texture2D>(propAsset);
            texSize = tex.GetSize();
            sprite = new Sprite2D
            {
                Texture = tex,
                TextureFilter = TextureFilterEnum.Nearest,
                SelfModulate = tint,
                Offset = Vector2.Up * texSize.Y / 2f,
                Position = point,
                Scale = Vector2.One * (prop.Width / Math.Max(1f, texSize.X)),
            };
        }
        else
        {
            bool beacon = prop.Key == "beacon" && trail.HasValue;
            var region = beacon ? new Rect2(352, trail.GetValueOrDefault() * 160, 32, 48) : Regions[prop.Key];
            texSize = region.Size;
            sprite = new Sprite2D
            {
                Texture = GD.Load<Texture2D>(Art + (beacon ? "Trailwork.png" : prop.Key == "oak" ? "objects.png" : "Overworld.png")),
                TextureFilter = TextureFilterEnum.Nearest,
                RegionEnabled = true, RegionRect = region, SelfModulate = tint,
                Offset = Vector2.Up * region.Size.Y / 2, Position = point, Scale = Vector2.One * prop.Width / region.Size.X
            };
        }
        if (prop.Key is "house" or "tree" or "oak" or "tower" or "red" or "green" or "violet" or "stall" or "keep")
        {
            AddChild(new Sprite2D
            {
                Texture = GD.Load<Texture2D>(Art + "fx_ground_shadow.png"),
                Position = point, ZIndex = -6, SelfModulate = new Color(1,1,1,.42f),
                Scale = new Vector2(prop.Width / 126, prop.Width / 220)
            });
        }
        AddChild(sprite);
        var footprint = new Rect2(point + (sprite.Offset - texSize / 2) * sprite.Scale, texSize * sprite.Scale);
        if (prop.Width >= 85 && _floor.Exists(cell => cell.Grow(Clearance).Intersects(footprint)))
            FadeRoof(sprite, texSize);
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
        LitLightingHelper.AttachPointLight(gate, new Vector2(0, -18), new Color("74d4ff"), 250f, 0.9f, 1.25f, "PortalLight");
        Caption(gate, label, -81);
        return gate;
    }

    private static Label Caption(Node2D parent, string text, int y)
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
        return label;
    }

    // Village roofs extend past the blocked cells and over the northern alley.
    private static string? ResolveDedicatedPropAsset(string key, Vector2 point)
    {
        int hash = Math.Abs((int)MathF.Round(point.X * 13f + point.Y * 7f));
        string[]? pool = key switch
        {
            "house" => [
                "res://Props/Houses/Sprites/house_01.png",
                "res://Props/Houses/Sprites/house_02.png",
                "res://Props/Houses/Sprites/house_09.png",
                "res://Props/Houses/Sprites/house_03.png",
            ],
            "stall" or "red" => [Art + "may/stall0.png"],
            "violet" => [Art + "may/stall1.png"],
            "green" => [Art + "may/stall2.png"],
            "keep" => [Art + "may/keep.png"],
            "tree" or "oak" => [Art + "may/lime0.png", Art + "may/lime1.png", Art + "may/lime2.png", Art + "may/lime3.png"],
            "crate" => [
                "res://assets/phaser_objects/dungeon/obj_dungeon_chest.png",
                "res://Props/Crates/Sprites/crate_01.png",
                "res://Props/Crates/Sprites/crate_02.png",
            ],
            "barrel" => [
                "res://Props/Barrels/Sprites/barrel_02.png",
                "res://assets/phaser_objects/dungeon/obj_dungeon_barrel.png",
                "res://Props/Barrels/Sprites/barrel_01.png",
            ],
            "rocks" => [
                "res://assets/phaser_objects/forest/obj_forest_rock.png",
                "res://assets/phaser_objects/forest/obj_forest_rock_monument.png",
                "res://Props/Rocks/Sprites/rock_01.png",
            ],
            "planter" => [
                Art + "may/bloom.png",
                "res://Props/Potted plants/Sprites/potted_plant_01.png",
            ],
            "produce" => [
                "res://assets/phaser_objects/dungeon/obj_dungeon_jar.png",
                "res://Props/Crates/Sprites/crate_02.png",
                "res://Props/Pots/Sprites/pot_01.png",
            ],
            "statue" => [
                "res://assets/phaser_objects/forest/obj_forest_rock_monument.png",
                "res://assets/phaser_objects/dungeon/obj_dungeon_throne.png",
            ],
            _ => null,
        };
        return pool is null ? null : pool[hash % pool.Length];
    }

    private static void FadeRoof(Sprite2D sprite, Vector2 texSize)
    {
        var roof = new Area2D
        {
            CollisionLayer = 0, CollisionMask = 2 | 4, Monitorable = false, Position = sprite.Offset
        };
        roof.AddChild(new CollisionShape2D { Shape = new RectangleShape2D { Size = texSize } });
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

    private static bool SegmentIntersectsRect(Vector2 a, Vector2 b, Rect2 rect)
    {
        var d = b - a;
        float tMin = 0f, tMax = 1f;
        if (!ClipAxis(a.X, d.X, rect.Position.X, rect.End.X, ref tMin, ref tMax)) return false;
        if (!ClipAxis(a.Y, d.Y, rect.Position.Y, rect.End.Y, ref tMin, ref tMax)) return false;
        return tMin <= tMax;
    }

    private static bool ClipAxis(float origin, float delta, float min, float max, ref float tMin, ref float tMax)
    {
        if (Mathf.Abs(delta) < 1e-5f) return origin >= min && origin <= max;
        float inv = 1f / delta;
        float t1 = (min - origin) * inv;
        float t2 = (max - origin) * inv;
        if (t1 > t2) (t1, t2) = (t2, t1);
        tMin = Mathf.Max(tMin, t1);
        tMax = Mathf.Min(tMax, t2);
        return tMin <= tMax;
    }

    private bool Clear(Vector2 from, Vector2 to)
    {
        foreach (var wall in _walls)
        {
            var expanded = wall.Grow(Clearance);
            if (SegmentIntersectsRect(from, to, expanded)) return false;
        }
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
