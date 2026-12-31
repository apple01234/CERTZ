using Godot;
using Sertz.Godot.Entities;
using Sertz.Godot.World;

namespace Sertz.Godot.Ui;

/// <summary>
/// 우측 상단 판타지 RPG 미니맵 오버레이 ([Tab] 토글).
/// 현재 StoryWorld의 통로, 플레이어, 출구/입구 포털, NPC, 기억의 별, 메아리 꽃, 적 위치를 실시간 표시한다.
/// </summary>
public partial class RoomMinimap : Control
{
    private StoryWorld? _room;
    private Node2D? _player;
    private string _roomTitle = "";
    private float _redrawAccum;

    public bool Minimized { get; private set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.TopRight);
        var inset = OathUi.Inset(this);
        OffsetRight = (OathUi.Touch ? -152 : -16) - inset.X;
        OffsetLeft = OffsetRight - (OathUi.Touch ? 194 : 276);
        OffsetTop = 16 + inset.Y;
        OffsetBottom = OffsetTop + (OathUi.Touch ? 136 : 164);
    }

    public void Bind(StoryWorld? room, Node2D? player, string title)
    {
        _room = room;
        _player = player;
        _roomTitle = title;
        Visible = !Minimized && room is not null;
        QueueRedraw();
    }

    public void ToggleVisibility()
    {
        Minimized = !Minimized;
        Visible = !Minimized && _room is not null;
        if (Visible) QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!Visible || _room is null) return;
        _redrawAccum += (float)delta;
        if (_redrawAccum >= 0.08f)
        {
            _redrawAccum = 0f;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_room is null || _room.GridCols <= 0 || _room.GridRows <= 0) return;

        var box = new Rect2(Vector2.Zero, Size);
        DrawStyleBox(_frame, box);
        DrawRect(new Rect2(2f, 2f, Size.X - 4f, 22f), new Color(0.09f, 0.11f, 0.21f, 0.92f), true);

        float padX = 12f;
        float padTop = 24f;
        float padBottom = 10f;
        float mapW = Size.X - padX * 2f;
        float mapH = Size.Y - padTop - padBottom;

        float cellSize = Mathf.Min(mapW / _room.GridCols, mapH / _room.GridRows);
        float drawW = cellSize * _room.GridCols;
        float drawH = cellSize * _room.GridRows;
        var origin = new Vector2((Size.X - drawW) * 0.5f, padTop + (mapH - drawH) * 0.5f);

        var open = _room.OpenMask;
        for (int y = 0; y < _room.GridRows; y++)
        {
            for (int x = 0; x < _room.GridCols; x++)
            {
                bool walkable = open[y * _room.GridCols + x];
                var cellRect = new Rect2(origin + new Vector2(x * cellSize, y * cellSize), new Vector2(cellSize - 0.5f, cellSize - 0.5f));
                DrawRect(cellRect, walkable ? new Color("353252") : new Color("12101e"), true);
            }
        }

        Vector2 ToMap(Vector2 worldPos)
        {
            float nx = _room.Bounds.Size.X > 1f ? Mathf.Clamp(worldPos.X / _room.Bounds.Size.X, 0f, 1f) : 0.5f;
            float ny = _room.Bounds.Size.Y > 1f ? Mathf.Clamp(worldPos.Y / _room.Bounds.Size.Y, 0f, 1f) : 0.5f;
            return origin + new Vector2(nx * drawW, ny * drawH);
        }

        // Entrance & Exit
        World.PixelDraw.Disc(this, ToMap(_room.Entrance).Round(), 3.2f, new Color("7496d8"), 2);
        if (_room.Gate.Visible)
        {
            World.PixelDraw.Disc(this, ToMap(_room.Exit).Round(), 4.2f, new Color("66f0ff"), 2);
        }

        // Save Star & Memory Flower
        if (_room.SaveStarPos is Vector2 star)
        {
            World.PixelDraw.Disc(this, ToMap(star).Round(), 3.6f, new Color("ffe168"), 2);
        }
        if (_room.MemoryFlowerPos is Vector2 flower)
        {
            World.PixelDraw.Disc(this, ToMap(flower).Round(), 3.0f, new Color("8ce0ff"), 2);
        }
        if (_room.TrackedLandmark is Vector2 tracked)
            PixelDraw.Ring(this, ToMap(tracked).Round(), 8, 2, tracked == _room.MemoryFlowerPos ? new Color("8ceaff") : new Color("ffe177"), 2);

        // NPCs
        foreach (var npc in _room.Npcs)
        {
            World.PixelDraw.Disc(this, ToMap(npc.Position).Round(), 3.2f, new Color("ffb964"), 2);
        }

        // Active enemies
        foreach (var node in GetTree().GetNodesInGroup("enemies"))
        {
            if (node is IDamageableActor { IsAlive: true } actor)
            {
                World.PixelDraw.Disc(this, ToMap(actor.ActorPosition).Round(), 3.2f, new Color("ff5874"), 2);
            }
        }

        // Player
        if (_player is not null && IsInstanceValid(_player))
        {
            var pp = ToMap(_player.Position);
            World.PixelDraw.Disc(this, pp.Round(), 4.6f, new Color("ffffff"), 2);
            World.PixelDraw.Disc(this, pp.Round(), 2.5f, new Color("ffe478"), 2);
        }

        var font = GetThemeDefaultFont();
        if (font is not null)
        {
            string title = string.IsNullOrEmpty(_roomTitle) ? "미니맵" : _roomTitle;
            if (_room.TrackedLandmark.HasValue)
                title = _room.TrackedLandmark == _room.MemoryFlowerPos ? "메아리 꽃 안내 중" : "기억의 별 안내 중";
            if (!VirtualTouchControls.Enabled && title.Length < 13) title += "  [Tab]";
            DrawString(font, new Vector2(10, 19), title, HorizontalAlignment.Left, Size.X - 20, 16, new Color("fff1c2"));
        }
    }
    private readonly PixelBox _frame = OathUi.Frame();
}
