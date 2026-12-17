using UnityEngine;

/// <summary>An axis-aligned habitat shared by any number of wandering frogs.</summary>
[DisallowMultipleComponent]
public class FrogWanderArea : MonoBehaviour
{
    [SerializeField] private Vector2 size = new Vector2(14f, 8f);

    public Bounds Bounds => new Bounds(transform.position, new Vector3(size.x, size.y, 1f));

    public bool Contains(Vector2 position)
    {
        Bounds bounds = Bounds;
        return bounds.Contains(new Vector3(position.x, position.y, bounds.center.z));
    }

    public bool TryGetPlacementBounds(Vector2 frogExtents, float padding, out Bounds placementBounds)
    {
        Bounds bounds = Bounds;
        Vector2 inset = frogExtents + Vector2.one * padding;
        Vector2 available = (Vector2)bounds.size - inset * 2f;
        placementBounds = new Bounds(bounds.center, new Vector3(Mathf.Max(0f, available.x), Mathf.Max(0f, available.y), 1f));
        return available.x > 0f && available.y > 0f;
    }

    private void OnValidate()
    {
        size = Vector2.Max(size, Vector2.one);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.9f, 0.4f, 0.8f);
        Gizmos.DrawWireCube(Bounds.center, Bounds.size);
    }
}
