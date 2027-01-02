using System;
using TMPro;
using UnityEngine;

/// <summary>Draws a hard outline in the same mesh as point-filtered bitmap TMP text.</summary>
[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(TextMeshProUGUI))]
public sealed class PixelTextOutline : MonoBehaviour
{
    [SerializeField, Min(0)] private int thickness = 5;
    [SerializeField] private Color32 outlineColor = new Color32(5, 4, 3, 255);
    [SerializeField] private bool snapToPixelGrid;
    [SerializeField, Min(0), Tooltip("Match the bitmap pixel size to this world PPU. Zero keeps the Canvas size.")]
    private int worldPixelsPerUnit;
    [SerializeField, Min(0f), Tooltip("Orthographic size to match on a shared screen-space overlay. Zero uses Canvas pixels.")]
    private float overlayReferenceOrthographicSize;
    [SerializeField, Tooltip("Size glyphs against the parent grid so local squash/stretch affects the lettering and outline together.")]
    private bool preserveTransformScale;
    [SerializeField, Tooltip("Keep TextMeshPro's fitted glyph sizes and only snap their placement.")]
    private bool respectTextLayout;

    private TextMeshProUGUI text;
    private bool refreshPending;
    [SerializeField] private bool useScreenPixelGrid;
    [SerializeField, Tooltip("Measure thickness in bitmap texels when using the screen pixel grid.")]
    private bool outlineInGlyphPixels;
    private Matrix4x4 lastTextTransform;
    private Vector2 glyphStretch = Vector2.one;

    internal void UseScreenPixelGrid(PixelTextOutline reference = null)
    {
        if (reference != null)
        {
            thickness = reference.thickness;
            outlineColor = reference.outlineColor;
            worldPixelsPerUnit = reference.worldPixelsPerUnit;
            overlayReferenceOrthographicSize = reference.overlayReferenceOrthographicSize;
        }
        useScreenPixelGrid = true;
        snapToPixelGrid = true;
        preserveTransformScale = false;
        RefreshText();
    }

    internal void UseLocalPixelGrid()
    {
        thickness = 0;
        worldPixelsPerUnit = 0;
        UseScreenPixelGrid();
    }

    internal void SetGlyphStretch(Vector2 stretch)
    {
        if (glyphStretch == stretch) return;
        glyphStretch = stretch;
        RefreshText();
    }

    private void OnEnable()
    {
        text = GetComponent<TextMeshProUGUI>();
        text.OnPreRenderText += AddOutline;
        RefreshText();
    }

    private void OnDisable()
    {
        if (text == null) return;
        text.OnPreRenderText -= AddOutline;
        text.textInfo?.ClearMeshInfo(false);
        RefreshText();
    }

    private void OnValidate() => refreshPending = true;

    private void Update()
    {
        if (!refreshPending) return;
        refreshPending = false;
        RefreshText();
    }

    private void RefreshText()
    {
        if (text == null) return;
        text.havePropertiesChanged = true;
        text.SetVerticesDirty();
    }

    private void LateUpdate()
    {
        if (!outlineInGlyphPixels || !useScreenPixelGrid || text == null) return;
        Matrix4x4 current = text.rectTransform.localToWorldMatrix;
        if (current == lastTextTransform) return;
        lastTextTransform = current;
        RefreshText();
    }

    internal float VerticalPixelStep()
    {
        var canvas = text != null ? text.canvas : null;
        if (canvas == null) return 1f;
        var root = canvas.rootCanvas;
        var camera = GetCanvasCamera(root);
        if (!TryGetArtGrid(root, camera, out float step, out _)) return 1f;
        if (useScreenPixelGrid && root.renderMode == RenderMode.ScreenSpaceOverlay)
            step = Mathf.Max(1f, Mathf.Round(step));
        return text.rectTransform.parent.InverseTransformVector(camera != null
            ? camera.transform.up / worldPixelsPerUnit
            : Vector3.up * step).magnitude;
    }

    private static Camera GetCanvasCamera(Canvas canvas)
    {
        return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
    }

    private bool TryGetArtGrid(Canvas canvas, Camera camera, out float step, out Vector2 origin)
    {
        step = 1f;
        origin = Vector2.zero;
        if (worldPixelsPerUnit <= 0) return false;
        if (camera != null && camera.orthographic)
        {
            step = camera.pixelHeight / (2f * camera.orthographicSize * worldPixelsPerUnit);
            origin = camera.WorldToScreenPoint(Vector3.zero);
            return step > 0f;
        }

        if (canvas.renderMode != RenderMode.ScreenSpaceOverlay || overlayReferenceOrthographicSize <= 0f)
            return false;
        step = canvas.pixelRect.height / (2f * overlayReferenceOrthographicSize * worldPixelsPerUnit);
        return step > 0f;
    }

    private void AddOutline(TMP_TextInfo info)
    {
        for (int i = 0; i < info.materialCount; i++)
            info.meshInfo[i].ClearUnusedVertices();

        if (text.canvas == null || text.geometrySortingOrder != VertexSortingOrder.Normal)
            return;

        var canvas = text.canvas.rootCanvas;
        var camera = GetCanvasCamera(canvas);
        var rect = text.rectTransform;
        var gridRect = preserveTransformScale && rect.parent is RectTransform parent ? parent : rect;
        Vector3 gridOffset = gridRect == rect ? Vector3.zero : rect.localPosition;
        Vector3 glyphScale = Vector3.one;
        float gridSize = 1f;
        float screenThickness = thickness;
        Vector2 gridOrigin = Vector2.zero;
        bool usesArtGrid = false;
        float bitmapScale = text.font != null && text.fontSize > 0f ? text.fontSize / text.font.faceInfo.pointSize : 1f;
        if (text.font != null && text.fontSize > 0f && TryGetArtGrid(canvas, camera, out float step, out gridOrigin))
        {
            usesArtGrid = true;
            var worldPixel = camera != null ? camera.transform.right / worldPixelsPerUnit : Vector3.right * step;
            float scale = gridRect.InverseTransformVector(worldPixel).magnitude / bitmapScale;
            glyphScale = new Vector3(scale, scale, 1f);
            gridSize = step;
            screenThickness = thickness * gridSize / bitmapScale;
            if (snapToPixelGrid && thickness > 0)
                screenThickness = Mathf.Max(1f, Mathf.Round(thickness / bitmapScale)) * gridSize;
        }

        bool usesScreenGrid = useScreenPixelGrid && canvas.renderMode == RenderMode.ScreenSpaceOverlay;
        if (usesScreenGrid)
        {
            float pixelsPerUnit = gridRect.TransformVector(Vector3.right).magnitude;
            float baseSize = Mathf.Max(1f, Mathf.Round(usesArtGrid ? gridSize : bitmapScale * pixelsPerUnit));
            // Animate integer texel dimensions while keeping the outline radius fixed.
            float width = Mathf.Max(1f, Mathf.Round(baseSize * glyphStretch.x));
            float height = Mathf.Max(1f, Mathf.Round(baseSize * glyphStretch.y));
            glyphScale = new Vector3(gridRect.InverseTransformVector(Vector3.right * width).magnitude / bitmapScale,
                gridRect.InverseTransformVector(Vector3.up * height).magnitude / bitmapScale, 1f);
            if (outlineInGlyphPixels)
                screenThickness = thickness * baseSize;
            else
                screenThickness = Mathf.Max(1f, Mathf.Round(usesArtGrid ? screenThickness : thickness * pixelsPerUnit));
            gridOrigin = Vector2.zero;
            gridSize = 1f;
        }

        if (respectTextLayout) glyphScale = Vector3.one;
        if (snapToPixelGrid || glyphScale != Vector3.one)
            AdjustGlyphPixels(info, gridRect, gridOffset, camera, glyphScale, snapToPixelGrid, gridOrigin, gridSize,
                usesScreenGrid);

        if (thickness <= 0 || outlineColor.a == 0)
            return;

        // Build the outline in the same local coordinates as the glyphs.
        Vector3 right = Vector3.right * thickness;
        Vector3 up = Vector3.up * thickness;
        if (usesArtGrid || usesScreenGrid)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, gridRect.position);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(gridRect, screen + Vector2.right * screenThickness, camera, out var localRight) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(gridRect, screen + Vector2.up * screenThickness, camera, out var localUp))
                return;
            right = localRight;
            up = localUp;
        }

        for (int i = 0; i < info.materialCount; i++)
        {
            ref var mesh = ref info.meshInfo[i];
            int count = mesh.vertexCount;
            if (count == 0 || mesh.material == null ||
                !mesh.material.shader.name.StartsWith("TextMeshPro/", StringComparison.Ordinal) ||
                mesh.material.shader.name.IndexOf("Bitmap", StringComparison.Ordinal) < 0)
                continue;

            // Sample the entire outline area. Eight copies only sample its corners and
            // edges; on thin glyphs their silhouettes separate into disconnected islands.
            // Bound the kernel to TMP's 16-bit mesh limit for long strings/large outlines.
            int maximumSteps = (Mathf.FloorToInt(Mathf.Sqrt(16383 / (count / 4))) - 1) / 2;
            if (maximumSteps < 1) continue;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Min(screenThickness, maximumSteps)));
            int side = steps * 2 + 1;
            int outlineCopies = side * side - 1;
            int fillStart = count * outlineCopies;
            int quads = (fillStart + count) / 4;
            if (mesh.vertices.Length < fillStart + count) mesh.ResizeMeshInfo(quads);

            // TMP draws these quads in order. Put the original lettering after all the outline quads.
            Array.Copy(mesh.vertices, 0, mesh.vertices, fillStart, count);
            Array.Copy(mesh.uvs0, 0, mesh.uvs0, fillStart, count);
            Array.Copy(mesh.uvs2, 0, mesh.uvs2, fillStart, count);
            Array.Copy(mesh.colors32, 0, mesh.colors32, fillStart, count);

            int copy = 0;
            for (int y = -steps; y <= steps; y++)
            for (int x = -steps; x <= steps; x++)
            {
                if (x == 0 && y == 0) continue;
                float horizontal = (float)x / steps;
                float vertical = (float)y / steps;
                if (usesScreenGrid)
                {
                    horizontal = Mathf.Round(horizontal * screenThickness) / screenThickness;
                    vertical = Mathf.Round(vertical * screenThickness) / screenThickness;
                }
                Vector3 offset = right * horizontal + up * vertical;
                for (int vertex = 0; vertex < count; vertex++)
                {
                    int source = fillStart + vertex;
                    int target = copy * count + vertex;
                    mesh.vertices[target] = mesh.vertices[source] + offset;
                    mesh.uvs0[target] = mesh.uvs0[source];
                    mesh.uvs2[target] = mesh.uvs2[source];
                    var color = outlineColor;
                    color.a = (byte)((color.a * mesh.colors32[source].a + 127) / 255);
                    mesh.colors32[target] = color;
                }
                copy++;
            }

            mesh.vertexCount = fillStart + count;
            for (int character = 0; character < info.characterCount; character++)
                if (info.characterInfo[character].isVisible && info.characterInfo[character].materialReferenceIndex == i)
                    info.characterInfo[character].vertexIndex += fillStart;
        }
    }

    private static void AdjustGlyphPixels(TMP_TextInfo info, RectTransform rect, Vector3 gridOffset, Camera camera,
        Vector3 glyphScale, bool snap, Vector2 gridOrigin, float gridSize, bool snapVertices)
    {
        if (info.characterCount == 0) return;

        Vector3 offset = Vector3.zero;
        if (snap)
        {
            // Centered text can start on a half pixel even when its RectTransform is aligned.
            var first = info.characterInfo[0];
            var origin = gridOffset + new Vector3(first.origin * glyphScale.x, first.baseLine * glyphScale.y, 0f);
            var cell = (RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(origin)) - gridOrigin) / gridSize;
            var pixel = gridOrigin + new Vector2(Mathf.Round(cell.x), Mathf.Round(cell.y)) * gridSize;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, pixel, camera, out var snapped))
                offset = (Vector3)snapped - origin;
        }

        for (int i = 0; i < info.materialCount; i++)
        {
            ref var mesh = ref info.meshInfo[i];
            for (int vertex = 0; vertex < mesh.vertexCount; vertex++)
            {
                Vector3 position = Vector3.Scale(mesh.vertices[vertex], glyphScale) + offset;
                if (snapVertices)
                {
                    Vector3 pixel = rect.TransformPoint(position);
                    pixel.x = Mathf.Round(pixel.x);
                    pixel.y = Mathf.Round(pixel.y);
                    position = rect.InverseTransformPoint(pixel);
                }
                mesh.vertices[vertex] = position;
            }
        }
    }
}
