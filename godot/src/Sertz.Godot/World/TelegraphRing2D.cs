using Godot;
using Sertz.Core.Ai;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.World;

/// <summary>
/// 적/보스 공격 전조(Telegraph) 시각화 노드.
/// 공격 실행 전에 직선(돌진)·부채꼴(탄막)·원형(영역 장악) 경고를 명확히 그려
/// 플레이어가 저스트 회피와 반격 타이밍을 학습할 수 있게 한다.
/// </summary>
public partial class TelegraphRing2D : Node2D
{
    private TelegraphShape _shape = TelegraphShape.None;
    private float _progress;
    private float _radius = 90f;
    private Vector2 _direction = Vector2.Right;
    private bool _isCounterWindow;

    public void UpdateTelegraph(TelegraphShape shape, double progress01, float radiusPx, Vector2 direction, bool isCounterWindow = false)
    {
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
        float alphaBase = Mathf.Lerp(0.28f, 0.72f, flashScale);

        if (_isCounterWindow)
        {
            var gold = new Color(1.0f, 0.84f, 0.25f, alphaBase);
            DrawArc(Vector2.Zero, 46f, 0f, Mathf.Tau, 32, gold, 3.5f);
            return;
        }

        if (_shape == TelegraphShape.None) return;

        var dangerFill = new Color(0.95f, 0.24f, 0.28f, alphaBase * (0.22f + 0.45f * _progress));
        var dangerEdge = new Color(1.0f, 0.55f, 0.35f, alphaBase);

        switch (_shape)
        {
            case TelegraphShape.AreaRing:
                DrawCircle(Vector2.Zero, _radius * _progress, dangerFill);
                DrawArc(Vector2.Zero, _radius, 0f, Mathf.Tau, 40, dangerEdge, 2.5f);
                break;

            case TelegraphShape.DashLine:
                Vector2 end = _direction * (_radius * 3.8f);
                Vector2 perp = new(-_direction.Y, _direction.X);
                float halfW = _radius * 0.5f;
                Vector2[] poly =
                [
                    perp * halfW,
                    end + perp * halfW,
                    end - perp * halfW,
                    -perp * halfW,
                ];
                DrawColoredPolygon(poly, dangerFill);
                DrawLine(Vector2.Zero, end * _progress, dangerEdge, 4f);
                break;

            case TelegraphShape.ProjectileFan:
                for (int i = -1; i <= 1; i++)
                {
                    Vector2 ray = _direction.Rotated(i * 0.28f) * 260f;
                    DrawLine(Vector2.Zero, ray * _progress, dangerEdge, 3f);
                }
                break;
        }
    }
}
