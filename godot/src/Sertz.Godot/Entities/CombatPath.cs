using Godot;
using Sertz.Godot.World;

namespace Sertz.Godot.Entities;

internal static class CombatPath
{
    public static bool Clear(Node2D actor, Vector2 target) =>
        actor.GetWorld2D().DirectSpaceState.IntersectRay(
            PhysicsRayQueryParameters2D.Create(actor.GlobalPosition, target, 1)).Count == 0;

    public static Vector2 Pursuit(Node2D actor, Vector2 target)
    {
        Vector2 waypoint = StoryWorld.Waypoint(actor, target);
        Vector2 direct = target - actor.GlobalPosition;
        if (waypoint.IsEqualApprox(target) || (direct.LengthSquared() < 100 * 100 && Clear(actor, target)))
            return direct;

        // The AI uses both distance and direction. Keep intermediate corners outside
        // its attack/retreat range so it never locks a telegraph on a path node.
        return actor.GlobalPosition.DirectionTo(waypoint) * Math.Max(512f, direct.Length());
    }
}
