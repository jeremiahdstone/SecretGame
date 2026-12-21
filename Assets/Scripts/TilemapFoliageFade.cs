using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;

/// <summary>Fades only painted tiles whose visible pixels cover a character behind them.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
public class TilemapFoliageFade : MonoBehaviour
{
    [SerializeField] private bool checkEnemies;
    [SerializeField, Range(0f, 1f)] private float fadedOpacity = 0.7f;
    [SerializeField, Min(0f)] private float fadeDuration = 0.5f;
    [Tooltip("Adjust the Y position considered the base of each painted tile, in world units.")]
    [SerializeField] private float behindYOffset;

    private sealed class TileState
    {
        internal Sprite Sprite;
        internal Matrix4x4 Matrix;
        internal Bounds Bounds;
        internal Color Original;
        internal Color Applied;
        internal float Fade;
    }

    private Tilemap tilemap;
    private TilemapRenderer tileRenderer;
    private Dictionary<Vector3Int, TileState> tiles = new Dictionary<Vector3Int, TileState>();
    private readonly List<Bounds> characters = new List<Bounds>();
    private readonly List<float> characterY = new List<float>();
    private bool dirty = true;
    private Matrix4x4 previousGeometry;
    private Vector3 previousAnchor;
    private Vector3 previousCellSize;
    private Vector3 previousCellGap;
    private bool warnedAboutUnreadableTexture;
    internal bool IsApplyingColors { get; private set; }

    private void OnEnable()
    {
        tilemap = GetComponent<Tilemap>();
        tileRenderer = GetComponent<TilemapRenderer>();
        Tilemap.tilemapTileChanged += OnTilesChanged;
        dirty = true;
    }

    private void OnTilesChanged(Tilemap changed, Tilemap.SyncTile[] changes)
    {
        if (changed == tilemap && !IsApplyingColors) dirty = true;
    }

    private void LateUpdate()
    {
        var grid = tilemap.layoutGrid;
        Matrix4x4 geometry = transform.localToWorldMatrix * tilemap.orientationMatrix;
        Vector3 cellSize = grid != null ? grid.cellSize : Vector3.one;
        Vector3 cellGap = grid != null ? grid.cellGap : Vector3.zero;
        if (geometry != previousGeometry || previousAnchor != tilemap.tileAnchor ||
            cellSize != previousCellSize || cellGap != previousCellGap) dirty = true;
        previousGeometry = geometry;
        previousAnchor = tilemap.tileAnchor;
        previousCellSize = cellSize;
        previousCellGap = cellGap;
        if (dirty) RebuildTiles();

        characters.Clear();
        characterY.Clear();
        if (tileRenderer.enabled)
        {
            foreach (var player in PlayerInput.all) AddCharacter(player);
            if (checkEnemies)
                foreach (var enemy in StealthEnemyAI.ActiveEnemies) AddCharacter(enemy);
        }
        foreach (var pair in tiles)
        {
            TileState tile = pair.Value;
            bool covered = IsCovered(tile);
            tile.Fade = fadeDuration > 0f
                ? Mathf.MoveTowards(tile.Fade, covered ? 1f : 0f, Time.deltaTime / fadeDuration)
                : covered ? 1f : 0f;
            Color color = tile.Original;
            color.a *= Mathf.Lerp(1f, fadedOpacity, tile.Fade);
            if (color == tile.Applied) continue;
            ApplyColor(pair.Key, color);
            tile.Applied = color;
        }
    }

    private void AddCharacter(Behaviour character)
    {
        if (character == null || !character.isActiveAndEnabled) return;
        var sprite = character.GetComponent<SpriteRenderer>();
        if (sprite == null || sprite.sprite == null) return;
        characters.Add(sprite.bounds);
        characterY.Add(character.transform.position.y);
    }

    private bool IsCovered(TileState tile)
    {
        float baseY = tile.Matrix.MultiplyPoint3x4(Vector3.zero).y + behindYOffset;
        for (int i = 0; i < characters.Count; i++)
        {
            Bounds character = characters[i];
            if (characterY[i] <= baseY || character.max.x < tile.Bounds.min.x ||
                character.min.x > tile.Bounds.max.x || character.max.y < tile.Bounds.min.y ||
                character.min.y > tile.Bounds.max.y) continue;
            if (TreeFoliageFade.VisibleSpriteOverlaps(tile.Sprite, tile.Matrix, character)) return true;
        }
        return false;
    }

    private void RebuildTiles()
    {
        dirty = false;
        var updated = new Dictionary<Vector3Int, TileState>();
        foreach (var cell in tilemap.cellBounds.allPositionsWithin)
        {
            Sprite sprite = tilemap.GetSprite(cell);
            if (sprite == null) continue;
            if (!sprite.texture.isReadable)
            {
                if (!warnedAboutUnreadableTexture)
                {
                    Debug.LogWarning($"Tilemap foliage fading needs Read/Write enabled on '{sprite.texture.name}'.", this);
                    warnedAboutUnreadableTexture = true;
                }
                continue;
            }
            Color color = tilemap.GetColor(cell);
            if (!tiles.TryGetValue(cell, out var tile) || tile.Sprite != sprite || tile.Applied != color)
                tile = new TileState { Sprite = sprite, Original = color, Applied = color };
            tile.Matrix = transform.localToWorldMatrix * Matrix4x4.Translate(tilemap.GetCellCenterLocal(cell)) *
                tilemap.orientationMatrix * tilemap.GetTransformMatrix(cell);
            Bounds bounds = sprite.bounds;
            tile.Bounds = new Bounds(tile.Matrix.MultiplyPoint3x4(bounds.min), Vector3.zero);
            tile.Bounds.Encapsulate(tile.Matrix.MultiplyPoint3x4(bounds.max));
            tile.Bounds.Encapsulate(tile.Matrix.MultiplyPoint3x4(new Vector3(bounds.min.x, bounds.max.y)));
            tile.Bounds.Encapsulate(tile.Matrix.MultiplyPoint3x4(new Vector3(bounds.max.x, bounds.min.y)));
            updated.Add(cell, tile);
        }
        tiles = updated;
    }

    internal Color UnfadedColor(Vector3Int cell)
    {
        return tiles.TryGetValue(cell, out var tile) && tile.Sprite == tilemap.GetSprite(cell) &&
            tile.Applied == tilemap.GetColor(cell) ? tile.Original : tilemap.GetColor(cell);
    }

    private void ApplyColor(Vector3Int cell, Color color)
    {
        IsApplyingColors = true;
        TileFlags flags = tilemap.GetTileFlags(cell);
        try
        {
            tilemap.SetTileFlags(cell, flags & ~TileFlags.LockColor);
            tilemap.SetColor(cell, color);
        }
        finally
        {
            tilemap.SetTileFlags(cell, flags);
            IsApplyingColors = false;
        }
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= OnTilesChanged;
        foreach (var pair in tiles)
            if (tilemap.GetSprite(pair.Key) == pair.Value.Sprite && tilemap.GetColor(pair.Key) == pair.Value.Applied)
                ApplyColor(pair.Key, pair.Value.Original);
        tiles.Clear();
    }
}
