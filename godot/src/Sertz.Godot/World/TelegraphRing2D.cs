using Godot;
using Sertz.Core.Ai;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.World;

/// <summary>
/// 적/보스 공격 전조(Telegraph) 시각화 노드.
/// 공격 실행 전에 직선(돌진)·부채꼴(탄막)·원형(영역 장악) 경고를 도트로 또렷하게 그려
/// 플레이어가 저스트 회피와 반격 타이밍을 명확히 파악할 수 있게 한다.
/// </summary>
public partial class TelegraphRing2D : Node2D
{
    private TelegraphShape _shape = TelegraphShape.None;
    private float _progress;
    private float _radius = 90f;
    private Vector2 _direction = Vector2.Right;
    private bool _isCounterWindow;
    private float _length;
    private int _fanHalf;

    public void UpdateTelegraph(TelegraphShape shape, double progress01, float radiusPx, Vector2 direction, bool isCounterWindow = false, float length = 0, int fanHalf = 1)
    {
        if (!Visible && shape == TelegraphShape.None && !isCounterWindow) return;
        _length = length;
        _fanHalf = fanHalf;
        _shape = shape;
        _progress = (float)Math.Clamp(progress01, 0.0, 1.0);
        _radius = Math.Max(20f, radiusPx);
        _direction = direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector2.Right;
        _isCounterWindow = isCounterWindow;
        Visible = _shape != TelegraphShape.None || _isCounterWindow;
        QueueRedraw();
    }

    // Geometric footprint in warning-local coordinates. Walls still intercept hits.
    internal bool Covers(Vector2 offset)
    {
        if (_shape != TelegraphShape.ProjectileFan)
            return AttackZone.Contains(_shape, _direction.Dot(offset), _direction.Cross(offset), _radius, _length);
        for (int i = -_fanHalf; i <= _fanHalf; i++)
        {
            var axis = _direction.Rotated(i * AttackZone.ProjectileSpacing);
            var nearest = axis * Mathf.Clamp(axis.Dot(offset), 0, _length);
            if (nearest.DistanceTo(offset) <= AttackZone.ProjectileRadius) return true;
        }
        return false;
    }

    public void Clear()
    {
        _shape = TelegraphShape.None;
        _isCounterWindow = false;
        Visible = false;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float flashScale = (float)(AccessibilitySettings.Instance?.Current.ClampedFlash ?? 1.0);
        float alphaBase = Mathf.Lerp(0.28f, 0.78f, flashScale);

        if (_isCounterWindow)
        {
            // The tip ends at the feet, where the sprite cannot hide the last moment to strike.
            float end = Mathf.Pi / 2 + Mathf.Tau * _progress;
            var tip = Vector2.FromAngle(end) * 48f;
            var gold = new Color("ffda75", alphaBase);
            PixelDraw.Ring(this, Vector2.Zero, 48, 9, new Color("281b35", alphaBase));
            PixelDraw.Arc(this, Vector2.Zero, 48, Mathf.Pi / 2, Mathf.Tau * _progress, _ => 4, _ => gold, 4);
            PixelDraw.Disc(this, (tip / PixelDraw.Dot).Round() * PixelDraw.Dot, 6, new Color("fff4ce", alphaBase));
            return;
        }

        if (_shape == TelegraphShape.None) return;

        var dangerFill = new Color(0.95f, 0.24f, 0.28f, alphaBase * (0.20f + 0.44f * _progress));
        var dangerEdge = new Color(1.0f, 0.58f, 0.36f, alphaBase);
        var dangerCore = new Color(1.0f, 0.85f, 0.62f, alphaBase * 0.85f);
        // Keep the fixed damage boundary legible on bright snow and sand as well as dark stone.
        var ink = new Color("39192f", alphaBase);
        void OutlineRing(float radius)
        {
            PixelDraw.Ring(this, Vector2.Zero, radius, 8, ink);
            PixelDraw.Ring(this, Vector2.Zero, radius, 3, dangerEdge);
        }

        switch (_shape)
        {
            case TelegraphShape.AreaRing:
            case TelegraphShape.GroundSeal:
                PixelDraw.Disc(this, Vector2.Zero, _radius, new Color(dangerFill, alphaBase * 0.13f));
                PixelDraw.Disc(this, Vector2.Zero, _radius * _progress, dangerFill);
                OutlineRing(_radius);
                PixelDraw.Ring(this, Vector2.Zero, _radius * _progress, 3, dangerCore);
                if (_shape == TelegraphShape.GroundSeal)
                    for (int i = 0; i < 4; i++)
                    {
                        var axis = Vector2.Right.Rotated(i * Mathf.Pi / 2);
                        PixelDraw.Line(this, axis * (_radius + 12), axis * (_radius - 15), 6, dangerEdge);
                    }
                break;

            case TelegraphShape.Annulus:
                float inner = AttackZone.RingSafeRadius;
                PixelDraw.Ring(this, Vector2.Zero, (_radius + inner) / 2, _radius - inner, dangerFill);
                OutlineRing(inner);
                OutlineRing(_radius);
                PixelDraw.Ring(this, Vector2.Zero, Mathf.Lerp(_radius, inner, _progress), 3, dangerCore);
                break;

            case TelegraphShape.DashLine:
                DrawLane(_direction);
                break;

            case TelegraphShape.CrossBeam:
                DrawLane(_direction);
                DrawLane(-_direction);
                DrawLane(_direction.Orthogonal());
                DrawLane(-_direction.Orthogonal());
                break;

            case TelegraphShape.ProjectileFan:
                // Show individual lanes. The spaces between projectiles are dodge routes.
                for (int i = -_fanHalf; i <= _fanHalf; i++)
                {
                    Vector2 axis = _direction.Rotated(i * AttackZone.ProjectileSpacing);
                    Vector2 ray = axis * _length;
                    Vector2 edge = axis.Orthogonal() * AttackZone.ProjectileRadius;
                    PixelDraw.Fill(this, [edge, ray + edge, ray - edge, -edge], dangerFill);
                    PixelDraw.Disc(this, ray, AttackZone.ProjectileRadius, dangerEdge);
                    PixelDraw.Line(this, Vector2.Zero, ray, 7, ink);
                    PixelDraw.Line(this, Vector2.Zero, ray, 3, dangerCore);
                    PixelDraw.Line(this, Vector2.Zero, ray * _progress, 3, dangerEdge);
                }
                break;
        }

        void DrawLane(Vector2 axis)
        {
            Vector2 end = axis * _length;
            Vector2 side = axis.Orthogonal() * _radius;
            Vector2[] poly = [side, end + side, end - side, -side];
            PixelDraw.Fill(this, poly, dangerFill);
            for (int i = 0; i < 4; i++) PixelDraw.Line(this, poly[i], poly[(i + 1) % 4], 7, ink);
            for (int i = 0; i < 4; i++) PixelDraw.Line(this, poly[i], poly[(i + 1) % 4], 3, dangerEdge);
            PixelDraw.Line(this, Vector2.Zero, end * _progress, 3, dangerCore);
        }
    }
}
