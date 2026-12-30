using Godot;

namespace Sertz.Godot.Entities;

/// <summary>
/// 도깨비 원거리 탄막 및 디오 사념 파동 투사체.
/// 플레이어 접촉 시 저스트 회피 판정을 먼저 거쳐 피해를 적용한다.
/// </summary>
public partial class Projectile2D : CharacterBody2D
{
    public int Damage { get; set; } = 16;
    public float LifetimeSeconds { get; set; } = 2.6f;
    public Color CoreColor { get; set; } = new(0.75f, 0.35f, 1.0f);

    public override void _Ready()
    {
        CollisionLayer = 1 << 4; // EnemyHitbox
        CollisionMask = 1 | (1 << 1); // World | Player

        var shape = new CollisionShape2D
        {
            Shape = new CircleShape2D { Radius = 10f },
        };
        AddChild(shape);
    }

    public override void _PhysicsProcess(double delta)
    {
        // Sweep the full projectile shape, stopping at the first wall or actor.
        var impact = MoveAndCollide(Velocity * (float)delta);
        if (impact?.GetCollider() is HaruPlayer2D haru)
            haru.ReceiveThreat(Damage, Velocity.Normalized() * 140f, shape: Core.Ai.TelegraphShape.ProjectileFan);
        LifetimeSeconds -= (float)delta;
        if (impact != null || LifetimeSeconds <= 0f)
        {
            QueueFree();
        }
    }

    public override void _Draw()
    {
        World.PixelDraw.Disc(this, Vector2.Zero, 10f, new Color(CoreColor.R, CoreColor.G, CoreColor.B, 0.35f));
        World.PixelDraw.Disc(this, Vector2.Zero, 5.5f, CoreColor);
    }
}
