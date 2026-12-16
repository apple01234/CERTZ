using Godot;

namespace Sertz.Godot.Entities;

internal enum CastPose { Idle, Run, Attack, Skill1, Skill2, Hit }

/// <summary>12 FPS 전용 시트. 전투 판정은 게임 쪽에서 결정하고 시트는 그 결과만 따라간다.</summary>
internal sealed class CastAnimation
{
    private const int Fps = 12, Columns = 12, Cell = 128;
    private readonly Sprite2D _sprite;
    private readonly Texture2D?[] _sheets;
    private readonly bool _side;
    private readonly bool[] _nextExtra = new bool[6];
    private CastPose _pose;
    private Vector2 _facing = Vector2.Down;
    private bool _extra, _charging;
    private double _frame;
    private int _lastSheet = -1, _lastFrame = -1;
    private bool _lastFlip;

    private CastAnimation(Sprite2D sprite, Texture2D?[] sheets, bool side, float scale)
    {
        _sprite = sprite;
        _sheets = sheets;
        _side = side;
        sprite.Hframes = Columns;
        sprite.Vframes = side ? 4 : 5;
        sprite.Offset = new Vector2(0, Cell / 2 - 116);
        sprite.Scale = Vector2.One * scale;
        sprite.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        sprite.FlipH = false;
        Draw();
    }

    // 한 방향이라도 기본 시트가 없으면 기존 스프라이트가 그대로 동작한다.
    // 텍스처 공유는 Godot의 리소스 캐시에 맡겨 장면을 떠나면 해제할 수 있게 한다.
    public static CastAnimation? Attach(Sprite2D sprite, string id, bool side = false, float scale = 1f)
    {
        string[] names = side ? ["side"] : ["front", "back", "left"];
        var sheets = new Texture2D?[names.Length * 2];
        for (int i = 0; i < names.Length; i++)
        {
            string stem = $"res://assets/cast/{id}/{names[i]}";
            sheets[i * 2] = Load(stem + ".png");
            if (sheets[i * 2] is null) return null;
            sheets[i * 2 + 1] = Load(stem + "_extra.png");
        }
        return new CastAnimation(sprite, sheets, side, scale);

        Texture2D? Load(string path)
        {
            if (!ResourceLoader.Exists(path)) return null;
            var tex = GD.Load<Texture2D>(path);
            return tex is not null && tex.GetWidth() == Cell * Columns && tex.GetHeight() == Cell * (side ? 4 : 5)
                ? tex : null;
        }
    }

    private int ImpactFrame => _side || _pose == CastPose.Skill2 ? 4 : 3;

    public void Play(CastPose pose, Vector2 facing, bool charge = false)
    {
        _pose = pose;
        _facing = facing;
        _charging = charge;
        _extra = _nextExtra[(int)pose];
        _nextExtra[(int)pose] = !_extra;
        _frame = charge || pose == CastPose.Hit ? 0 : ImpactFrame;
        Draw();
    }

    // 긴 예고는 준비 마지막 컷을 유지하고 빠른 연격은 실제 판정 틱에 바로 타격 컷으로 진입.
    public void Strike(CastPose pose, Vector2 facing)
    {
        if (!_charging || _pose != pose)
        {
            Play(pose, facing);
            return;
        }
        _charging = false;
        _frame = ImpactFrame;
        Draw();
    }

    public void TickEnemy(double delta, Vector2 facing, bool moving, CastPose attack,
        Vector2 aim, bool charging, bool strike, bool stunned = false)
    {
        if (strike) Strike(attack, aim);
        else if (charging && !_charging && _pose != CastPose.Hit) Play(attack, aim, charge: true);
        Advance(delta, facing, moving, cancel: stunned && _pose != CastPose.Hit);
    }

    public void Advance(double delta, Vector2 facing, bool moving, bool cancel = false)
    {
        _frame += delta * Fps;
        if (_charging && !cancel)
        {
            _frame = Math.Min(_frame, ImpactFrame - 1);
            Draw();
            return;
        }
        bool looping = _pose is CastPose.Idle or CastPose.Run;
        int end = _pose == CastPose.Hit ? 3 : Columns;
        if (!looping && !cancel && _frame < end && !(moving && _frame >= 8))
        {
            Draw();
            return;
        }

        _facing = facing;
        CastPose next = moving ? CastPose.Run : CastPose.Idle;
        if (_pose != next)
        {
            _charging = false;
            _pose = next;
            _frame = 0;
            _extra = false;
        }
        else if (_frame >= Columns)
        {
            if ((int)(_frame / Columns) % 2 != 0) _extra = !_extra;
            _frame %= Columns;
        }
        Draw();
    }

    public void PlayHit() => Play(CastPose.Hit, _facing);

    public void BeginDeath()
    {
        _pose = CastPose.Hit;
        _frame = 3;
        _sprite.Modulate = Colors.White;
        Draw();
    }

    public bool AdvanceDeath(double delta)
    {
        _frame += delta * Fps;
        if (_frame >= Columns) return true;
        Draw();
        return false;
    }

    private void Draw()
    {
        bool horizontal = _side || Math.Abs(_facing.X) > Math.Abs(_facing.Y);
        int sheet = _side ? 0 : horizontal ? 4 : _facing.Y < 0 ? 2 : 0;
        if (_extra && _sheets[sheet + 1] is not null) sheet++;
        bool flip = horizontal && _facing.X > 0;
        int row = _pose == CastPose.Hit ? 3 : (int)_pose;
        int frame = row * Columns + (int)_frame;
        if (_lastSheet != sheet)
        {
            _sprite.Texture = _sheets[sheet];
            _lastSheet = sheet;
            _lastFrame = -1;
        }
        if (_lastFlip != flip) _sprite.FlipH = _lastFlip = flip;
        if (_lastFrame != frame) _sprite.Frame = _lastFrame = frame;
    }
}
