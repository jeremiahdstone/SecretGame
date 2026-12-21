using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Casts offset palette shadows from the existing sprites painted on a Tilemap.</summary>
[ExecuteAlways, DisallowMultipleComponent]
[RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
public class TilemapPaletteShadow : MonoBehaviour
{
    [SerializeField] private Material darkPalette;
    [Tooltip("Shadow displacement in this Tilemap's local units. Uses the painted tiles' own sprites.")]
    [SerializeField] private Vector2 localOffset = new Vector2(0f, -0.5f);
    [SerializeField, Range(0f, 1f)] private float strength = 1f;
    [Tooltip("These Sprite or Tilemap Renderers ignore forest palette shadows.")]
    [SerializeField] private Renderer[] excludedRenderers = new Renderer[0];

    private Tilemap tilemap;
    private TilemapRenderer tileRenderer;
    private Matrix4x4 previousMatrix;
    private Matrix4x4 previousOrientation;
    private Vector3 previousAnchor;
    private Vector3 previousCellSize;
    private Vector3 previousCellGap;
    private Color previousColor;
    private bool previousRendererEnabled;
    private Vector2 previousOffset;
    private float previousStrength;
    private readonly HashSet<Renderer> appliedExclusions = new HashSet<Renderer>();
    private bool warnedAboutUnreadableTexture;
    private TilemapFoliageFade foliageFade;

    internal Material DarkPalette => darkPalette;

    private void OnEnable()
    {
        AssignDefaultPalette();
        tilemap = GetComponent<Tilemap>();
        tileRenderer = GetComponent<TilemapRenderer>();
        foliageFade = GetComponent<TilemapFoliageFade>();
        Tilemap.tilemapTileChanged += OnTilesChanged;
        PaletteShadowExclusions.Sync(excludedRenderers, appliedExclusions);
        ForestPaletteShadow.Register(this);
    }

    private void OnTilesChanged(Tilemap changed, Tilemap.SyncTile[] changes)
    {
        if (changed != tilemap) return;
        if (foliageFade == null) foliageFade = GetComponent<TilemapFoliageFade>();
        if (foliageFade == null || !foliageFade.IsApplyingColors) ForestPaletteShadow.MarkDirty();
    }

    private void OnValidate()
    {
        warnedAboutUnreadableTexture = false;
        ForestPaletteShadow.MarkDirty();
    }

    private void AssignDefaultPalette()
    {
#if UNITY_EDITOR
        if (darkPalette == null)
            darkPalette = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/DarkGreenForestColors 1.mat");
#endif
    }

    internal bool CaptureChanges()
    {
        PaletteShadowExclusions.Sync(excludedRenderers, appliedExclusions);
        var grid = tilemap.layoutGrid;
        Vector3 cellSize = grid != null ? grid.cellSize : Vector3.one;
        Vector3 cellGap = grid != null ? grid.cellGap : Vector3.zero;
        bool changed = previousMatrix != transform.localToWorldMatrix || previousOrientation != tilemap.orientationMatrix ||
            previousAnchor != tilemap.tileAnchor || previousCellSize != cellSize || previousCellGap != cellGap ||
            previousColor != tilemap.color || previousRendererEnabled != tileRenderer.enabled ||
            previousOffset != localOffset || previousStrength != strength;
        previousMatrix = transform.localToWorldMatrix;
        previousOrientation = tilemap.orientationMatrix;
        previousAnchor = tilemap.tileAnchor;
        previousCellSize = cellSize;
        previousCellGap = cellGap;
        previousColor = tilemap.color;
        previousRendererEnabled = tileRenderer.enabled;
        previousOffset = localOffset;
        previousStrength = strength;
        return changed;
    }

    internal void CollectStamps(List<ForestPaletteShadow.MaskStamp> stamps)
    {
        if (!tileRenderer.enabled || strength <= 0f) return;
        Matrix4x4 offset = transform.localToWorldMatrix * Matrix4x4.Translate(localOffset);
        foreach (var cell in tilemap.cellBounds.allPositionsWithin)
        {
            Sprite sprite = tilemap.GetSprite(cell);
            if (sprite == null) continue;
            if (!sprite.texture.isReadable)
            {
                if (!warnedAboutUnreadableTexture)
                {
                    Debug.LogWarning($"Tilemap shadows cannot read '{sprite.texture.name}'. Enable Read/Write on that tileset texture.", this);
                    warnedAboutUnreadableTexture = true;
                }
                continue;
            }
            Color color = tilemap.GetColor(cell);
            if (foliageFade != null)
                color = foliageFade.UnfadedColor(cell, sprite, color);
            stamps.Add(new ForestPaletteShadow.MaskStamp
            {
                Sprite = sprite,
                Matrix = offset * Matrix4x4.Translate(tilemap.GetCellCenterLocal(cell)) *
                    tilemap.orientationMatrix * tilemap.GetTransformMatrix(cell),
                Strength = strength * tilemap.color.a * color.a
            });
        }
    }

    private void Reset()
    {
        AssignDefaultPalette();
        excludedRenderers = new Renderer[] { GetComponent<TilemapRenderer>() };
    }

    [ContextMenu("Rebuild Shadow Mask")]
    public void RebuildShadowMask()
    {
        AssignDefaultPalette();
        warnedAboutUnreadableTexture = false;
        ForestPaletteShadow.MarkDirty();
        ForestPaletteShadow.RefreshShadows();
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= OnTilesChanged;
        PaletteShadowExclusions.Clear(appliedExclusions);
        ForestPaletteShadow.Unregister(this);
    }
}
