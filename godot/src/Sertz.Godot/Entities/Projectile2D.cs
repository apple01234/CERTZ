using Godot;

namespace Sertz.Godot.Entities;

/// <summary>
/// 도깨비 원거리 탄막 및 디오 사념 파동 투사체.
/// 플레이어 접촉 시 저스트 회피 판정을 먼저 거쳐 피해를 적용한다.
/// </summary>
public partial class Projectile2D : Area2D
{
    public Vector2 Velocity { get; set; } = Vector2.Right * 280f;
    public int Damage { get; set; } = 16;
    public float LifetimeSeconds { get; set; } = 2.6f;
    public Color CoreColor { get; set; } = new(0.75f, 0.35f, 1.0f);

    public override void _Ready()
    {
        CollisionLayer = 1 << 4; // EnemyHitbox
        CollisionMask = 1 << 1;  // Player

        var shape = new CollisionShape2D
        {
            Shape = new CircleShape2D { Radius = 10f },
        };
        AddChild(shape);

        BodyEntered += OnBodyEntered;
    }

    public override void _PhysicsProcess(double delta)
    {
        GlobalPosition += Velocity * (float)delta;
        LifetimeSeconds -= (float)delta;
        if (LifetimeSeconds <= 0f)
        {
            QueueFree();
        }
    }

    public override void _Draw()
    {
        DrawCircle(Vector2.Zero, 10f, new Color(CoreColor.R, CoreColor.G, CoreColor.B, 0.35f));
        DrawCircle(Vector2.Zero, 5.5f, CoreColor);
    }

    private void OnBodyEntered(Node2D body)
    {
        if (body is HaruPlayer2D haru)
        {
            haru.ReceiveThreat(Damage, Velocity.Normalized() * 140f);
            QueueFree();
        }
    }
}
