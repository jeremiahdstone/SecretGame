using System.Collections.Generic;
using UnityEngine;

/// <summary>Ground placement and reach checks that respect walls while ignoring characters.</summary>
public static class FrogPlacement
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

    public static bool CanReach(Vector2 origin, FrogWander frog) =>
        CanReach(origin, frog.transform.position, frog.BlockingLayers);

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

    public static bool TryFindDropPosition(FrogWander frog, Vector2 origin, Vector2 facing, float distance, out Vector2 position)
    {
        if (facing == Vector2.zero)
            facing = Vector2.down;
        for (int i = 0; i < 16; i++)
        {
            int step = i % 8;
            float angle = step == 0 ? 0f : ((step + 1) / 2) * 45f * (step % 2 == 0 ? -1f : 1f);
            Vector2 direction = Quaternion.Euler(0f, 0f, angle) * facing;
            Vector2 candidate = origin + direction * (i < 8 ? distance : distance * 0.5f);
            if (!CanPlace(frog, candidate) || !ClearDropPath(frog, origin, candidate))
                continue;
            position = candidate;
            return true;
        }
        // Characters can stand over frogs, so their feet are a valid last option in tight spaces.
        position = origin;
        return CanPlace(frog, origin);
    }

    private static bool ClearDropPath(FrogWander frog, Vector2 origin, Vector2 destination)
    {
        Vector2 delta = destination - origin;
        Vector2 size = (frog.GroundExtents + Vector2.one * Padding) * 2f;
        Physics2D.BoxCast(origin + frog.GroundColliderOffset, size, 0f, delta.normalized,
            Filter(frog.BlockingLayers), hits, delta.magnitude);
        // The carried frog hops over ground frogs. CanPlace still checks the landing.
        foreach (var hit in hits)
            if (!FrogCollisionRules.IsCharacter(hit.collider) && !FrogCollisionRules.IsFrog(hit.collider))
                return false;
        return true;
    }

    internal static bool TryFindSpawnPosition(FrogWander frog, FrogWanderArea area, out Vector2 position)
    {
        Vector2 offset = frog.GroundColliderOffset;
        Vector2 extents = frog.GroundExtents + new Vector2(Mathf.Abs(offset.x), Mathf.Abs(offset.y));
        if (area.TryGetPlacementBounds(extents, Padding, out var bounds))
        {
            for (int i = 0; i < 32; i++)
            {
                Vector2 candidate = new Vector2(Random.Range(bounds.min.x, bounds.max.x),
                    Random.Range(bounds.min.y, bounds.max.y));
                if (!CanPlace(frog, candidate, avoidCharacters: true)) continue;
                position = candidate;
                return true;
            }
            // Dense, valuable habitats must not stack frogs at the centre when random attempts miss a gap.
            for (float y = bounds.min.y; y <= bounds.max.y; y += 0.25f)
                for (float x = bounds.min.x; x <= bounds.max.x; x += 0.25f)
                {
                    var candidate = new Vector2(x, y);
                    if (!CanPlace(frog, candidate, avoidCharacters: true)) continue;
                    position = candidate;
                    return true;
                }
        }
        position = default;
        return false;
    }

    private static bool CanPlace(FrogWander frog, Vector2 position, bool avoidCharacters = false)
    {
        // Reserve in-flight landings too; unsimulated frogs do not appear in physics queries yet.
        foreach (var other in FrogWander.ActiveCollectibles)
        {
            if (other == null || other == frog || !other.IsDropping)
                continue;
            Vector2 separation = position + frog.GroundColliderOffset - other.DropPosition - other.GroundColliderOffset;
            Vector2 extents = frog.GroundExtents + other.GroundExtents + Vector2.one * Padding;
            if (Mathf.Abs(separation.x) < extents.x && Mathf.Abs(separation.y) < extents.y)
                return false;
        }
        Physics2D.OverlapBox(position + frog.GroundColliderOffset,
            (frog.GroundExtents + Vector2.one * Padding) * 2f, 0f, Filter(frog.BlockingLayers), overlaps);
        foreach (var collider in overlaps)
            if ((avoidCharacters || !FrogCollisionRules.IsCharacter(collider)) &&
                collider.GetComponentInParent<FrogWander>() != frog)
                return false;
        return true;
    }

    private static ContactFilter2D Filter(LayerMask layers)
    {
        var filter = new ContactFilter2D();
        filter.SetLayerMask(layers);
        filter.useTriggers = false;
        return filter;
    }
}
