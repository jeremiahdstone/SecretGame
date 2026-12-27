using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[ExecuteAlways, DisallowMultipleComponent]
[RequireComponent(typeof(Tilemap), typeof(PolygonCollider2D))]
public sealed class BridgeWaterCutout : MonoBehaviour
{
    private readonly List<Vector3Int> paintedCells = new List<Vector3Int>();
    private readonly Vector2[] corners = new Vector2[4];
    private Tilemap bridges;
    private PolygonCollider2D cutout;
    private bool dirty;

    private void OnEnable()
    {
        bridges = GetComponent<Tilemap>();
        cutout = GetComponent<PolygonCollider2D>();
        Tilemap.tilemapTileChanged += OnTilesChanged;
        RebuildCutout();
        cutout.enabled = true;
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= OnTilesChanged;
        if (cutout != null) cutout.enabled = false;
    }

    private void OnTilesChanged(Tilemap tilemap, Tilemap.SyncTile[] changes)
    {
        if (tilemap == bridges) dirty = true;
    }

    private void LateUpdate()
    {
        if (dirty) RebuildCutout();
    }

    internal void RebuildCutout()
    {
        dirty = false;
        paintedCells.Clear();
        foreach (var cell in bridges.cellBounds.allPositionsWithin)
            if (bridges.HasTile(cell))
                paintedCells.Add(cell);

        cutout.pathCount = paintedCells.Count;
        for (int index = 0; index < paintedCells.Count; index++)
        {
            // Cut out the full painted cell. The tilemap's own collider uses the sprite's rail shape.
            var cell = paintedCells[index];
            corners[0] = bridges.CellToLocal(cell);
            corners[1] = bridges.CellToLocal(cell + Vector3Int.right);
            corners[2] = bridges.CellToLocal(cell + Vector3Int.right + Vector3Int.up);
            corners[3] = bridges.CellToLocal(cell + Vector3Int.up);
            cutout.SetPath(index, corners);
        }
    }
}
