using Godot;
using Sertz.Core.Ai;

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

    // One wind-up, one threat. A wall only blocks the ray that struck it. Distinct
    // casts (including simultaneous shots from two enemies) never share this latch.
    internal sealed class Volley(Node2D source, int rays)
    {
        public Node2D Source { get; } = source;
        public bool Resolved { get; set; }

        // A miss is final only once the last independent lane hits cover or runs out of range.
        public void RetireRay()
        {
            if (--rays == 0) Resolved = true;
        }
    }

    private Volley? _volley;
    private float _remainingRange = float.PositiveInfinity;

    internal static Volley FireFan(Node2D source, Vector2 direction, int half, float speed, int damage, Color color, float range)
    {
        var volley = new Volley(source, half * 2 + 1);
        for (int i = -half; i <= half; i++)
        {
            source.GetParent().AddChild(new Projectile2D
            {
                Position = source.Position,
                Velocity = direction.Rotated(i * AttackZone.ProjectileSpacing) * speed,
                Damage = damage,
                CoreColor = color,
                _volley = volley,
                _remainingRange = range,
            });
        }
        return volley;
    }

    public override void _ExitTree() => _volley?.RetireRay();

    public override void _Ready()
    {
        CollisionLayer = 1 << 4; // EnemyHitbox
        CollisionMask = 1 | (1 << 1); // World | Player

        var shape = new CollisionShape2D
        {
            Shape = new CircleShape2D { Radius = AttackZone.ProjectileRadius },
        };
        AddChild(shape);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_volley is { Resolved: true })
        {
            QueueFree();
            return;
        }

        // Sweep the full projectile shape, stopping at the first wall or actor.
        var motion = Velocity * (float)delta;
        float distance = motion.Length();
        if (distance > _remainingRange) motion = motion.LimitLength(_remainingRange);
        var impact = MoveAndCollide(motion);
        _remainingRange -= distance;
        if (impact?.GetCollider() is HaruPlayer2D haru)
        {
            if (_volley != null) _volley.Resolved = true;
            var source = _volley?.Source;
            var attacker = IsInstanceValid(source) && !source!.IsQueuedForDeletion() ? source as IDamageableActor : null;
            haru.ReceiveThreat(Damage, Velocity.Normalized() * 140f,
                attacker is { IsAlive: true } ? attacker : null, TelegraphShape.ProjectileFan);
        }
        LifetimeSeconds -= (float)delta;
        if (impact != null || _remainingRange <= 0 || LifetimeSeconds <= 0f)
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
