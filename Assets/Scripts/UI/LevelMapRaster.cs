using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Draws terrain categories from painted tiles, including generated river layouts.</summary>
internal static class LevelMapRaster
{
    internal static Texture2D Build(Tilemap ground, Tilemap water, Tilemap bridges, TileBase[] pathTiles,
        Color landColor, Color waterColor, Color pathColor, Color bridgeColor, out Bounds worldBounds)
    {
        BoundsInt cells = ground.cellBounds;
        Vector3 min = ground.CellToWorld(cells.min);
        Vector3 max = ground.CellToWorld(new Vector3Int(cells.xMax, cells.yMax, cells.zMin));
        worldBounds = new Bounds((min + max) * 0.5f, new Vector3(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y), 1f));
        if (cells.size.x <= 0 || cells.size.y <= 0 || worldBounds.size.x <= 0f || worldBounds.size.y <= 0f)
            return null;

        int width = Mathf.Min(1024, cells.size.x);
        int height = Mathf.Min(1024, cells.size.y);
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var cell = new Vector3Int(cells.xMin + x * cells.size.x / width,
                    cells.yMin + y * cells.size.y / height, cells.zMin);
                Vector3 world = ground.GetCellCenterWorld(cell);
                TileBase tile = ground.GetTile(cell);
                Color color = tile != null ? landColor : Color.clear;
                if (tile != null && pathTiles != null && System.Array.IndexOf(pathTiles, tile) >= 0) color = pathColor;
                if (HasTileAt(water, world)) color = waterColor;
                if (HasTileAt(bridges, world)) color = bridgeColor;
                pixels[y * width + x] = color;
            }
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Level Map Terrain", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        return texture;
    }

    private static bool HasTileAt(Tilemap tilemap, Vector3 world)
    {
        if (tilemap == null) return false;
        world.z = tilemap.transform.position.z;
        return tilemap.HasTile(tilemap.WorldToCell(world));
    }
}
