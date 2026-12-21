using System;
using TMPro;
using UnityEngine;

/// <summary>Draws a hard outline in the same mesh as point-filtered bitmap TMP text.</summary>
[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(TextMeshProUGUI))]
public sealed class PixelTextOutline : MonoBehaviour
{
    [SerializeField, Min(0)] private int thickness = 5;
    [SerializeField] private Color32 outlineColor = new Color32(5, 4, 3, 255);

    private static readonly Vector2Int[] directions =
    {
        new Vector2Int(-1, -1), new Vector2Int(0, -1), new Vector2Int(1, -1),
        new Vector2Int(-1, 0),                        new Vector2Int(1, 0),
        new Vector2Int(-1, 1),  new Vector2Int(0, 1),  new Vector2Int(1, 1)
    };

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

    private void AddOutline(TMP_TextInfo info)
    {
        for (int i = 0; i < info.materialCount; i++)
            info.meshInfo[i].ClearUnusedVertices();

        if (thickness <= 0 || outlineColor.a == 0 || text.canvas == null ||
            text.geometrySortingOrder != VertexSortingOrder.Normal)
            return;

        var canvas = text.canvas.rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var rect = text.rectTransform;
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, rect.position);
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screen + Vector2.right * thickness, camera, out var right) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screen + Vector2.up * thickness, camera, out var up))
            return;

        for (int i = 0; i < info.materialCount; i++)
        {
            ref var mesh = ref info.meshInfo[i];
            int count = mesh.vertexCount;
            int fillStart = count * directions.Length;
            int quads = (fillStart + count) / 4;
            if (count == 0 || quads > 16383 || mesh.material == null ||
                !mesh.material.shader.name.StartsWith("TextMeshPro/", StringComparison.Ordinal) ||
                mesh.material.shader.name.IndexOf("Bitmap", StringComparison.Ordinal) < 0)
                continue;

            if (mesh.vertices.Length < fillStart + count) mesh.ResizeMeshInfo(quads);

            // TMP draws these quads in order. Put the original lettering after all the outline quads.
            Array.Copy(mesh.vertices, 0, mesh.vertices, fillStart, count);
            Array.Copy(mesh.uvs0, 0, mesh.uvs0, fillStart, count);
            Array.Copy(mesh.uvs2, 0, mesh.uvs2, fillStart, count);
            Array.Copy(mesh.colors32, 0, mesh.colors32, fillStart, count);

            for (int copy = 0; copy < directions.Length; copy++)
            {
                Vector3 offset = right * directions[copy].x + up * directions[copy].y;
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
            }

            mesh.vertexCount = fillStart + count;
            for (int character = 0; character < info.characterCount; character++)
                if (info.characterInfo[character].isVisible && info.characterInfo[character].materialReferenceIndex == i)
                    info.characterInfo[character].vertexIndex += fillStart;
        }
    }
}
