using Godot;

namespace Sertz.Godot.Entities;

// Row order is shared with tools/godot/draw-oath-cast.py. Enemies use 0–6, stationary NPCs only 0.
internal enum CastPose { Idle, Run, Attack, Skill1, Skill2, Hit, Death, SideIdle, SideRun, BackIdle, BackRun, Dash }

/// <summary>Frames follow the combat clock. Never derive damage or movement from animation time.</summary>
internal sealed class CastAnimation
{
    private const int Columns = 12, Impact = 4;
    private readonly Sprite2D _sprite;
    private CastPose _pose;
    private double _frame;

    public CastAnimation(Sprite2D sprite, string id, float scale = 1f)
    {
        _sprite = sprite;
        ChangeSheet(id);
        sprite.Hframes = Columns;
        sprite.Offset = new Vector2(0, 48 - 86);
        sprite.Scale = Vector2.One * scale;
        sprite.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        Draw(CastPose.Idle, 0, false);
    }

    // A wardrobe swap keeps the current attack, facing and frame on the same timeline.
    public void ChangeSheet(string id)
    {
        _sprite.Texture = GD.Load<Texture2D>($"res://assets/cast/{id}.png");
        _sprite.Vframes = _sprite.Texture.GetHeight() / 96;
    }

    public void Move(double dt, Vector2 facing, bool moving)
    {
        bool side = Math.Abs(facing.X) > Math.Abs(facing.Y);
        CastPose pose = side ? (moving ? CastPose.SideRun : CastPose.SideIdle) : facing.Y < 0
            ? (moving ? CastPose.BackRun : CastPose.BackIdle) : moving ? CastPose.Run : CastPose.Idle;
        Loop(pose, dt, moving ? 22 : 8, side && facing.X < 0);
    }

    public void Loop(CastPose pose, double dt, int fps, bool flip)
        => Draw(pose, ((_pose == pose ? _frame : 0) + dt * fps) % Columns, flip);

    public void Charge(CastPose pose, Vector2 aim, double progress)
        => Draw(pose, Math.Clamp(progress * Impact, 0, Impact - 1), aim.X < 0);

    public void Strike(CastPose pose, Vector2 aim) => Draw(pose, Impact, aim.X < 0);

    public bool Recover(double dt)
    {
        if (_pose is not (CastPose.Attack or CastPose.Skill1 or CastPose.Skill2) || _frame < Impact) return false;
        double next = _frame + dt * 24;
        if (next >= Columns) return false;
        Draw(_pose, next, _sprite.FlipH);
        return true;
    }

    public void TickEnemy(double dt, Vector2 facing, bool moving, CastPose attack, Vector2 aim,
        bool charging, double progress, bool strike, bool hurt)
    {
        if (strike) Strike(attack, aim);
        else if (charging) Charge(attack, aim, progress);
        else if (hurt) Loop(CastPose.Hit, dt, 32, facing.X < 0);
        else if (!Recover(dt)) Loop(moving ? CastPose.Run : CastPose.Idle, dt, moving ? 18 : 8, facing.X < 0);
    }

    public void Fall(Tween tween, float duration)
    {
        _sprite.Modulate = Colors.White;
        int start = (int)CastPose.Death * Columns;
        _sprite.Frame = start;
        tween.TweenProperty(_sprite, "frame", start + Columns - 1, duration);
    }

    private void Draw(CastPose pose, double frame, bool flip)
    {
        _pose = pose;
        _frame = frame;
        _sprite.FlipH = flip;
        _sprite.Frame = (int)pose * Columns + (int)frame;
    }
}
