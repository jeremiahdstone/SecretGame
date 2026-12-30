using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

[DisallowMultipleComponent, RequireComponent(typeof(Tilemap))]
public sealed class FootstepSurfaceMap : MonoBehaviour
{
    private static readonly Dictionary<Scene, FootstepSurfaceMap> maps = new();

    [SerializeField] private Tilemap bridges;
    [SerializeField] private TileBase path;

    private Tilemap ground;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetMaps() => maps.Clear();

    private void OnEnable()
    {
        ground = GetComponent<Tilemap>();
        maps[gameObject.scene] = this;
    }

    private void OnDisable()
    {
        if (maps.TryGetValue(gameObject.scene, out var map) && map == this)
            maps.Remove(gameObject.scene);
    }

    internal static FootstepSurface At(Scene scene, Vector2 position)
    {
        if (FootstepSurfaceArea.TryGetSurface(scene, position, out var surface))
            return surface;
        return maps.TryGetValue(scene, out var map) ? map.At(position) : FootstepSurface.Grass;
    }

    private FootstepSurface At(Vector2 position)
    {
        // The deck sits over both land and water.
        if (bridges != null && bridges.HasTile(bridges.WorldToCell(new Vector3(position.x, position.y, bridges.transform.position.z))))
            return FootstepSurface.Wood;
        var cell = ground.WorldToCell(new Vector3(position.x, position.y, ground.transform.position.z));
        return path != null && ground.GetTile(cell) == path ? FootstepSurface.Path : FootstepSurface.Grass;
    }
}

internal enum FootstepSurface { Grass, Path, Wood }
