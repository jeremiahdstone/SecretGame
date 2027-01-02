using System.Collections.Generic;
using Pathfinding;
using UnityEngine;

/// <summary>Ground placement and reach checks that respect walls while ignoring characters.</summary>
public static class CarryPlacement
{
    internal static Vector3 HopPosition(Vector3 start, Vector3 end, float progress, float height)
    {
        Vector3 position = Vector3.Lerp(start, end, progress);
        float apex = Mathf.Max(start.y, end.y) + height;
        if (progress < 0.5f)
        {
            float ascent = progress * 2f;
            position.y = Mathf.Lerp(start.y, apex, 1f - (1f - ascent) * (1f - ascent));
        }
        else
        {
            float descent = (progress - 0.5f) * 2f;
            position.y = Mathf.Lerp(apex, end.y, descent * descent);
        }
        return position;
    }

    private static readonly List<Collider2D> overlaps = new List<Collider2D>();
    private static readonly List<RaycastHit2D> hits = new List<RaycastHit2D>();
    private const float Padding = 0.03f;

    public static bool CanReach(Vector2 origin, Carryable item) =>
        CanReach(origin, item.GroundPosition, item.BlockingLayers);

    internal static bool CanReach(Vector2 origin, Vector2 target, LayerMask layers, Collider2D targetCollider = null)
    {
        Vector2 delta = target - origin;
        if (delta == Vector2.zero) return true;
        var filter = Filter(layers);
        Physics2D.Raycast(origin, delta.normalized, filter, hits, delta.magnitude);
        foreach (var hit in hits)
            if (hit.collider != targetCollider && !FrogCollisionRules.IsCharacter(hit.collider) &&
                !FrogCollisionRules.IsFrog(hit.collider))
                return false;
        return true;
    }

    public static bool TryFindDropPosition(Carryable item, Vector2 origin, Vector2 facing, float distance, out Vector2 position)
    {
        if (facing == Vector2.zero)
            facing = Vector2.down;
        for (int i = 0; i < 16; i++)
        {
            int step = i % 8;
            float angle = step == 0 ? 0f : ((step + 1) / 2) * 45f * (step % 2 == 0 ? -1f : 1f);
            Vector2 direction = Quaternion.Euler(0f, 0f, angle) * facing;
            Vector2 candidate = origin + direction * (i < 8 ? distance : distance * 0.5f);
            if (!CanPlace(item, candidate) || !ClearDropPath(item, origin, candidate))
                continue;
            position = candidate;
            return true;
        }
        // Characters can stand over frogs, so their feet are a valid last option in tight spaces.
        position = origin;
        return CanPlace(item, origin);
    }

    private static bool ClearDropPath(Carryable item, Vector2 origin, Vector2 destination)
    {
        Vector2 delta = destination - origin;
        Vector2 size = (item.GroundExtents + Vector2.one * Padding) * 2f;
        Physics2D.BoxCast(origin + item.GroundColliderOffset, size, 0f, delta.normalized,
            Filter(item.BlockingLayers), hits, delta.magnitude);
        // The carried frog hops over ground frogs. CanPlace still checks the landing.
        foreach (var hit in hits)
            if (hit.collider.gameObject.scene == item.gameObject.scene &&
                !FrogCollisionRules.IsCharacter(hit.collider) && !FrogCollisionRules.IsFrog(hit.collider))
                return false;
        return true;
    }

    internal static bool TryFindSpawnPosition(Carryable item, FrogWanderArea area, out Vector2 position)
    {
        Vector2 offset = item.GroundColliderOffset;
        Vector2 extents = item.GroundExtents + new Vector2(Mathf.Abs(offset.x), Mathf.Abs(offset.y));
        if (area.TryGetPlacementBounds(extents, Padding, out var bounds))
        {
            for (int i = 0; i < 32; i++)
            {
                Vector2 candidate = new Vector2(Random.Range(bounds.min.x, bounds.max.x),
                    Random.Range(bounds.min.y, bounds.max.y));
                if (!CanPlace(item, candidate, avoidCharacters: true)) continue;
                position = candidate;
                return true;
            }
            // Dense, valuable habitats must not stack frogs at the centre when random attempts miss a gap.
            for (float y = bounds.min.y; y <= bounds.max.y; y += 0.25f)
                for (float x = bounds.min.x; x <= bounds.max.x; x += 0.25f)
                {
                    var candidate = new Vector2(x, y);
                    if (!CanPlace(item, candidate, avoidCharacters: true)) continue;
                    position = candidate;
                    return true;
                }
        }
        position = default;
        return false;
    }

    private static readonly int ThrowObstacles = LayerMask.GetMask("Obstacle", "LowObstacle");
    private static readonly Queue<Vector2Int> accessFrontier = new();
    private static readonly HashSet<Vector2Int> exploredAccess = new();
    private static readonly Vector2Int[] accessDirections =
    {
        Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left
    };

    internal static bool CanLandThrow(Carryable item, Vector2 position) =>
        CanPlace(item, position, extraLayers: ThrowObstacles);

    internal static bool TryFindThrowLanding(Carryable item, Carryable thrower, Vector2 origin,
        Vector2 direction, float maxDistance, out Vector2 landing)
    {
        // Valid positions can alternate with obstacles along the ray. Search from
        // the outside in so a throw can still clear an obstacle closer to the player.
        const float landingStep = 1f / 16f;
        int steps = Mathf.CeilToInt(maxDistance / landingStep);
        for (int step = steps; step > 0; step--)
        {
            Vector2 candidate = origin + direction * (maxDistance * step / steps);
            if (!CanLandThrow(item, candidate) || !IsAccessibleLanding(thrower, origin, candidate))
                continue;
            landing = candidate;
            return true;
        }

        landing = default;
        return false;
    }

    private static bool IsAccessibleLanding(Carryable thrower, Vector2 origin, Vector2 landing)
    {
        if (thrower == null || ClearWalkingSegment(thrower, origin, landing))
            return true;

        var navigation = AstarPath.active;
        if (navigation != null && navigation.gameObject.scene == thrower.gameObject.scene && navigation.graphs != null)
        {
            foreach (var graph in navigation.graphs)
            {
                if (!(graph is GridGraph grid) || grid.name != StealthNavigationClearance.GraphName || grid.nodes == null)
                    continue;
                var constraint = NNConstraint.Default;
                constraint.graphMask = GraphMask.FromGraph(grid);
                var start = navigation.GetNearest(origin, constraint);
                var end = navigation.GetNearest(landing, constraint);
                const float accessRadius = 0.65f;
                return start.node != null && end.node != null &&
                    Vector2.Distance(start.position, origin) <= accessRadius &&
                    Vector2.Distance(end.position, landing) <= accessRadius &&
                    CanReach(origin, start.position, ThrowObstacles) && CanReach(end.position, landing, ThrowObstacles) &&
                    PathUtilities.IsPathPossible(start.node, end.node);
            }
        }

        // The hub and test scenes may not have a navigation grid. Search for a
        // local walking route around the obstacle using the player's footprint.
        const float step = 0.4f;
        float radius = Vector2.Distance(origin, landing) + 3f;
        accessFrontier.Clear();
        exploredAccess.Clear();
        accessFrontier.Enqueue(Vector2Int.zero);
        exploredAccess.Add(Vector2Int.zero);
        while (accessFrontier.Count > 0)
        {
            var cell = accessFrontier.Dequeue();
            Vector2 from = origin + (Vector2)cell * step;
            if (ClearWalkingSegment(thrower, from, landing))
                return true;
            foreach (var direction in accessDirections)
            {
                var next = cell + direction;
                if (next.sqrMagnitude * step * step > radius * radius || exploredAccess.Contains(next))
                    continue;
                if (!ClearWalkingSegment(thrower, from, origin + (Vector2)next * step))
                    continue;
                exploredAccess.Add(next);
                accessFrontier.Enqueue(next);
            }
        }
        return false;
    }

    private static bool ClearWalkingSegment(Carryable thrower, Vector2 start, Vector2 end)
    {
        Vector2 delta = end - start;
        if (delta.sqrMagnitude < 0.000001f)
            return true;
        Physics2D.BoxCast(start + thrower.GroundColliderOffset, thrower.GroundExtents * 2f, 0f,
            delta.normalized, Filter(ThrowObstacles), hits, delta.magnitude);
        foreach (var hit in hits)
            if (hit.collider.gameObject.scene == thrower.gameObject.scene && Vector2.Dot(hit.normal, delta) < 0f)
                return false;
        return true;
    }

    private static bool CanPlace(Carryable item, Vector2 position, bool avoidCharacters = false, int extraLayers = 0)
    {
        var scene = item.gameObject.scene;
        Vector2 center = position + item.GroundColliderOffset;
        Vector2 extents = item.GroundExtents + Vector2.one * Padding;
        if (LandingIsReserved(item, center, extents))
            return false;
        Physics2D.OverlapBox(center, extents * 2f, 0f, Filter(item.BlockingLayers.value | extraLayers), overlaps);
        foreach (var collider in overlaps)
        {
            if (collider.gameObject.scene != scene || collider.GetComponentInParent<Carryable>() == item)
                continue;
            if ((extraLayers & (1 << collider.gameObject.layer)) != 0)
                return false;
            if (!avoidCharacters && !item.AvoidCharactersOnLanding && FrogCollisionRules.IsCharacter(collider))
                continue;
            if (item.AvoidCharactersOnLanding && FrogCollisionRules.IsFrog(collider))
                continue;
            return false;
        }
        return true;
    }

    internal static bool LandingIsReserved(Carryable item, Vector2 center, Vector2 extents)
    {
        // Unsimulated objects do not appear in physics queries while they travel.
        foreach (var other in Carryable.Active)
        {
            if (other == null || other == item || !other.ReservesLanding || other.gameObject.scene != item.gameObject.scene)
                continue;
            Vector2 separation = center - other.LandingPosition - other.GroundColliderOffset;
            Vector2 combined = extents + other.GroundExtents;
            if (Mathf.Abs(separation.x) < combined.x && Mathf.Abs(separation.y) < combined.y)
                return true;
        }
        return false;
    }

    private static ContactFilter2D Filter(LayerMask layers)
    {
        var filter = new ContactFilter2D();
        filter.SetLayerMask(layers);
        filter.useTriggers = false;
        return filter;
    }
}
