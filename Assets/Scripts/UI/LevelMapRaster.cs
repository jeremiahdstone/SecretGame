using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Draws painted terrain and static scenery on the ground tile grid.</summary>
internal static class LevelMapRaster
{
    private const int PixelsPerCell = 4;
    private static readonly Color32 OutlineColor = new Color32(14, 7, 27, 255);

    // At a shared edge, only the feature drawn on top gets a stroke.
    private enum Feature : byte { Empty, Ground, Path, Water, Bridge, Obstacle, Fence }

    internal static Texture2D Build(Tilemap ground, Tilemap water, Tilemap bridges, TileBase[] pathTiles,
        Color landColor, Color waterColor, Color pathColor,
        Tilemap fences, Tilemap tallObstacles, Color fenceColor, Color obstacleColor, out Bounds worldBounds)
    {
        BoundsInt cells = ground.cellBounds;
        Vector3 min = ground.CellToWorld(cells.min);
        Vector3 max = ground.CellToWorld(new Vector3Int(cells.xMax, cells.yMax, cells.zMin));
        worldBounds = new Bounds((min + max) * 0.5f, new Vector3(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y), 1f));
        if (cells.size.x <= 0 || cells.size.y <= 0 || worldBounds.size.x <= 0f || worldBounds.size.y <= 0f)
            return null;

        int width = Mathf.Min(1024, cells.size.x);
        int height = Mathf.Min(1024, cells.size.y);
        var features = new Feature[width * height];
        var props = CollectPropCells(ground, cells);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var cell = new Vector3Int(cells.xMin + x * cells.size.x / width,
                    cells.yMin + y * cells.size.y / height, cells.zMin);
                Vector3 world = ground.GetCellCenterWorld(cell);
                TileBase tile = ground.GetTile(cell);
                Feature feature = tile != null ? Feature.Ground : Feature.Empty;
                if (tile != null && pathTiles != null && System.Array.IndexOf(pathTiles, tile) >= 0) feature = Feature.Path;
                if (HasTileAt(water, world)) feature = Feature.Water;
                if (HasTileAt(bridges, world)) feature = Feature.Bridge;
                if (HasTileAt(tallObstacles, world) || (tile != null && props.Contains(cell)))
                    feature = Feature.Obstacle;
                if (HasTileAt(fences, world)) feature = Feature.Fence;
                features[y * width + x] = feature;
            }
        var colors = new Color32[] { Color.clear, landColor, pathColor, waterColor, fenceColor, obstacleColor, fenceColor };
        var texture = new Texture2D(width * PixelsPerCell, height * PixelsPerCell, TextureFormat.RGBA32, false)
        {
            name = "Level Map Terrain", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(DrawFeatures(features, colors, width, height));
        texture.Apply(false, false);
        return texture;
    }

    private static Color32[] DrawFeatures(Feature[] features, Color32[] colors, int width, int height)
    {
        int stride = width * PixelsPerCell;
        var pixels = new Color32[stride * height * PixelsPerCell];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                var feature = features[index];
                if (feature == Feature.Empty) continue;

                bool left = x == 0 || features[index - 1] < feature;
                bool right = x == width - 1 || features[index + 1] < feature;
                bool bottom = y == 0 || features[index - width] < feature;
                bool top = y == height - 1 || features[index + width] < feature;
                Color32 fill = colors[(int)feature];
                int start = y * PixelsPerCell * stride + x * PixelsPerCell;
                for (int row = 0; row < PixelsPerCell; row++)
                    for (int column = 0; column < PixelsPerCell; column++)
                    {
                        bool edge = (left && column == 0) || (right && column == PixelsPerCell - 1) ||
                            (bottom && row == 0) || (top && row == PixelsPerCell - 1);
                        pixels[start + row * stride + column] = edge ? OutlineColor : fill;
                    }
            }
        return pixels;
    }

    private static HashSet<Vector3Int> CollectPropCells(Tilemap ground, BoundsInt cells)
    {
        var occupied = new HashSet<Vector3Int>();
        int obstacleLayers = LayerMask.GetMask("Obstacle", "LowObstacle");
        foreach (var root in ground.gameObject.scene.GetRootGameObjects())
        {
            foreach (var collider in root.GetComponentsInChildren<Collider2D>())
            {
                // Scenery has an obstacle layer and a visible sprite. This skips the
                // invisible boundary and tilemap colliders, which have their own coverage.
                if (!collider.enabled || (obstacleLayers & (1 << collider.gameObject.layer)) == 0 ||
                    (collider.isTrigger && !collider.TryGetComponent<BushHideout>(out _)) ||
                    collider.GetComponentInChildren<SpriteRenderer>() == null)
                    continue;

                Bounds footprint = collider.bounds;
                var first = GroundCell(ground, footprint.min, cells.zMin);
                var last = GroundCell(ground, footprint.max - new Vector3(0.0001f, 0.0001f), cells.zMin);
                for (int y = Mathf.Max(first.y, cells.yMin); y <= Mathf.Min(last.y, cells.yMax - 1); y++)
                    for (int x = Mathf.Max(first.x, cells.xMin); x <= Mathf.Min(last.x, cells.xMax - 1); x++)
                        occupied.Add(new Vector3Int(x, y, cells.zMin));
            }

            foreach (var sprite in root.GetComponentsInChildren<SpriteRenderer>())
                if (sprite.enabled && sprite.sortingLayerName == "Foliage" &&
                    sprite.GetComponentInParent<Collider2D>() == null)
                    occupied.Add(GroundCell(ground, sprite.transform.position, cells.zMin));
        }
        return occupied;
    }

    private static Vector3Int GroundCell(Tilemap ground, Vector3 world, int depth)
    {
        world.z = ground.transform.position.z;
        var cell = ground.WorldToCell(world);
        cell.z = depth;
        return cell;
    }

    private static bool HasTileAt(Tilemap tilemap, Vector3 world)
    {
        if (tilemap == null) return false;
        world.z = tilemap.transform.position.z;
        return tilemap.HasTile(tilemap.WorldToCell(world));
    }
}
