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

    private TextMeshProUGUI text;
    private bool refreshPending;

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

    internal float VerticalPixelStep()
    {
        var canvas = text != null ? text.canvas : null;
        if (canvas == null) return 1f;
        var root = canvas.rootCanvas;
        var camera = GetCanvasCamera(root);
        return TryGetArtGrid(root, camera, out float step, out _)
            ? text.rectTransform.parent.InverseTransformVector(camera != null
                ? camera.transform.up / worldPixelsPerUnit
                : Vector3.up * step).magnitude
            : 1f;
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
        float glyphScale = 1f;
        float gridSize = 1f;
        float screenThickness = thickness;
        Vector2 gridOrigin = Vector2.zero;
        bool usesArtGrid = false;
        if (text.font != null && text.fontSize > 0f &&
            TryGetArtGrid(canvas, camera, out float step, out gridOrigin))
        {
            usesArtGrid = true;
            float bitmapScale = text.fontSize / text.font.faceInfo.pointSize;
            var worldPixel = camera != null ? camera.transform.right / worldPixelsPerUnit : Vector3.right * step;
            glyphScale = gridRect.InverseTransformVector(worldPixel).magnitude / bitmapScale;
            gridSize = step;
            screenThickness = thickness * gridSize / bitmapScale;
            if (snapToPixelGrid && thickness > 0)
                screenThickness = Mathf.Max(1f, Mathf.Round(thickness / bitmapScale)) * gridSize;
        }

        if (snapToPixelGrid || !Mathf.Approximately(glyphScale, 1f))
            AdjustGlyphPixels(info, gridRect, gridOffset, camera, glyphScale, snapToPixelGrid, gridOrigin, gridSize);

        if (thickness <= 0 || outlineColor.a == 0)
            return;

        // UI outlines share the lettering's local coordinates so squash/stretch moves
        // the border and fill together, even when a value change rebuilds the text mid-tween.
        Vector3 right = Vector3.right * thickness;
        Vector3 up = Vector3.up * thickness;
        if (usesArtGrid)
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
                Vector3 offset = right * ((float)x / steps) + up * ((float)y / steps);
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
        float glyphScale, bool snap, Vector2 gridOrigin, float gridSize)
    {
        if (info.characterCount == 0) return;

        Vector3 offset = Vector3.zero;
        if (snap)
        {
            // Centered text can start on a half pixel even when its RectTransform is aligned.
            var first = info.characterInfo[0];
            var origin = gridOffset + new Vector3(first.origin, first.baseLine, 0f) * glyphScale;
            var cell = (RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(origin)) - gridOrigin) / gridSize;
            var pixel = gridOrigin + new Vector2(Mathf.Round(cell.x), Mathf.Round(cell.y)) * gridSize;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, pixel, camera, out var snapped))
                offset = (Vector3)snapped - origin;
        }

        for (int i = 0; i < info.materialCount; i++)
        {
            ref var mesh = ref info.meshInfo[i];
            for (int vertex = 0; vertex < mesh.vertexCount; vertex++)
                mesh.vertices[vertex] = mesh.vertices[vertex] * glyphScale + offset;
        }
    }
}
