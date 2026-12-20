using Godot;
using Sertz.Core.Ai;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.World;

/// <summary>
/// 적/보스 공격 전조(Telegraph) 시각화 노드.
/// 공격 실행 전에 직선(돌진)·부채꼴(탄막)·원형(영역 장악) 경고를 안티앨리어싱 라인으로 선명하게 그려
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
            DrawArc(Vector2.Zero, 48, 0, Mathf.Tau, 48, new Color("281b35", alphaBase), 7, true);
            DrawArc(Vector2.Zero, 48, Mathf.Pi / 2, end, 48, gold, 4, true);
            DrawColoredPolygon([tip + Vector2.Up * 6, tip + Vector2.Right * 5,
                tip + Vector2.Down * 6, tip + Vector2.Left * 5], new Color("fff4ce", alphaBase));
            return;
        }

        if (_shape == TelegraphShape.None) return;

        var dangerFill = new Color(0.95f, 0.24f, 0.28f, alphaBase * (0.20f + 0.44f * _progress));
        var dangerEdge = new Color(1.0f, 0.58f, 0.36f, alphaBase);
        var dangerCore = new Color(1.0f, 0.85f, 0.62f, alphaBase * 0.85f);

        switch (_shape)
        {
            case TelegraphShape.AreaRing:
                DrawCircle(Vector2.Zero, _radius, new Color(dangerFill, alphaBase * 0.13f));
                DrawCircle(Vector2.Zero, _radius * _progress, dangerFill);
                DrawArc(Vector2.Zero, _radius, 0f, Mathf.Tau, 56, dangerEdge, 2.8f, antialiased: true);
                DrawArc(Vector2.Zero, _radius * _progress, 0f, Mathf.Tau, 48, dangerCore, 1.8f, antialiased: true);
                break;

            case TelegraphShape.Annulus:
                float inner = AttackZone.RingSafeRadius;
                DrawArc(Vector2.Zero, (_radius + inner) / 2, 0, Mathf.Tau, 64, dangerFill, _radius - inner, true);
                DrawArc(Vector2.Zero, inner, 0, Mathf.Tau, 48, dangerEdge, 3, true);
                DrawArc(Vector2.Zero, _radius, 0, Mathf.Tau, 64, dangerEdge, 3, true);
                DrawArc(Vector2.Zero, Mathf.Lerp(_radius, inner, _progress), 0, Mathf.Tau, 64, dangerCore, 2, true);
                break;

            case TelegraphShape.DashLine:
                Vector2 end = _direction * _length;
                Vector2 perp = new(-_direction.Y, _direction.X);
                float halfW = _radius;
                Vector2[] poly =
                [
                    perp * halfW,
                    end + perp * halfW,
                    end - perp * halfW,
                    -perp * halfW,
                ];
                DrawColoredPolygon(poly, dangerFill);
                DrawPolyline([poly[0], poly[1], poly[2], poly[3], poly[0]], dangerEdge, 2.2f, antialiased: true);
                DrawLine(Vector2.Zero, end * _progress, dangerCore, 4.0f, antialiased: true);
                break;

            case TelegraphShape.ProjectileFan:
                float fanLength = Math.Max(260f, _length);
                float spread = AttackZone.ProjectileSpacing * _fanHalf;
                Vector2 leftEdge = _direction.Rotated(-spread) * fanLength;
                Vector2 rightEdge = _direction.Rotated(spread) * fanLength;
                DrawColoredPolygon([Vector2.Zero, leftEdge, _direction * fanLength, rightEdge], dangerFill);
                for (int i = -_fanHalf; i <= _fanHalf; i++)
                {
                    Vector2 ray = _direction.Rotated(i * AttackZone.ProjectileSpacing) * fanLength;
                    DrawLine(Vector2.Zero, ray, dangerCore, 1.3f, antialiased: true);
                    DrawLine(Vector2.Zero, ray * _progress, dangerEdge, 3.0f, antialiased: true);
                }
                break;
        }
    }
}
