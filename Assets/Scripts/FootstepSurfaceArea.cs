using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class FootstepSurfaceArea : MonoBehaviour
{
    private static readonly List<FootstepSurfaceArea> activeAreas = new();

    [SerializeField] private FootstepSurface surface = FootstepSurface.Wood;
    [Tooltip("Walkable rectangles in this object's local coordinates. X and Y are the lower-left corner.")]
    [SerializeField] private Rect[] areas = { new Rect(-0.5f, -0.5f, 1f, 1f) };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetAreas() => activeAreas.Clear();

    private void OnEnable() => activeAreas.Add(this);
    private void OnDisable() => activeAreas.Remove(this);

    internal static bool TryGetSurface(Scene scene, Vector2 position, out FootstepSurface surface)
    {
        for (int i = activeAreas.Count - 1; i >= 0; i--)
        {
            var area = activeAreas[i];
            if (area.gameObject.scene != scene)
                continue;

            var origin = area.transform.position;
            Vector2 local = area.transform.InverseTransformPoint(new Vector3(position.x, position.y, origin.z));
            foreach (var bounds in area.areas)
            {
                if (!bounds.Contains(local))
                    continue;
                surface = area.surface;
                return true;
            }
        }
        surface = default;
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        var previousMatrix = Gizmos.matrix;
        var previousColor = Gizmos.color;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = Color.yellow;
        foreach (var bounds in areas)
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }
}
