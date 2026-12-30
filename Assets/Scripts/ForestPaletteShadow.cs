using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Profiling;

/// <summary>Stamps sprite alpha into a shared world-space palette shadow mask.</summary>
[ExecuteAlways, DisallowMultipleComponent]
public class ForestPaletteShadow : MonoBehaviour
{
    [SerializeField] private Sprite shadowSprite;
    [SerializeField] private Vector2 localOffset;
    [SerializeField] private Vector2 localScale = Vector2.one;
    [SerializeField, Range(0f, 1f)] private float strength = 1f;
    [Tooltip("These Sprite or Tilemap Renderers ignore forest palette shadows.")]
    [SerializeField] private Renderer[] excludedRenderers = new Renderer[0];

    private const int PixelsPerUnit = 16;
    private const int MaxMaskSize = 2048;
    private static readonly List<ForestPaletteShadow> active = new List<ForestPaletteShadow>();
    private static readonly List<TilemapPaletteShadow> tilemaps = new List<TilemapPaletteShadow>();
    private static readonly List<ShadowMaker> spriteMasks = new List<ShadowMaker>();
    private static readonly List<MaskStamp> stamps = new List<MaskStamp>();
    private static readonly ProfilerMarker rebuildMarker = new ProfilerMarker("Forest Palette Shadow.Rebuild Mask");
    private static readonly Dictionary<Texture2D, Color32[]> sources = new Dictionary<Texture2D, Color32[]>();
    private static byte[] maskPixels;
    private static readonly Dictionary<Component, MaskStamp> scenery = new();
    private static byte[] sceneryPixels;
    private static Bounds sceneryBounds;
    private static int lastRenderFrame = -1;
    private static readonly Dictionary<Texture2D, (uint Version, Color32[] Pixels)> textureReadbacks =
        new Dictionary<Texture2D, (uint, Color32[])>();
    private static readonly List<Texture2D> unusedReadbacks = new List<Texture2D>();

    internal struct MaskStamp
    {
        internal Sprite Sprite;
        internal Matrix4x4 Matrix;
        internal float Strength;
        internal SpriteDrawMode DrawMode;
        internal Vector2 RendererSize;
        internal bool IsUsable => Sprite != null && Strength > 0f &&
            (Sprite.texture.isReadable || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) &&
            (DrawMode != SpriteDrawMode.Sliced || (RendererSize.x > 0f && RendererSize.y > 0f)) &&
            Mathf.Abs(Matrix.determinant) > 0.00001f;
    }
    internal static readonly string[] PaletteNames = { "Red", "Green", "Blue", "Yellow", "White", "Black", "Purple" };
    internal static Material BackdropPalette { get; set; }
    private static Texture2D mask;
    private static Vector4 maskBounds;
    private static bool dirty = true;
    private Matrix4x4 previousMatrix;
    private Sprite previousSprite;
    private float previousStrength;
    private readonly HashSet<Renderer> appliedExclusions = new HashSet<Renderer>();

    private Matrix4x4 MaskMatrix => transform.localToWorldMatrix *
        Matrix4x4.TRS(localOffset, Quaternion.identity, new Vector3(localScale.x, localScale.y, 1f)) *
        Matrix4x4.Translate(shadowSprite != null ? -shadowSprite.bounds.center : Vector3.zero);

    private void OnEnable()
    {
        if (!active.Contains(this)) active.Add(this);
        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        RenderPipelineManager.beginCameraRendering += BeforeCamera;
        PaletteShadowExclusions.Sync(excludedRenderers, appliedExclusions);
        dirty = true;
    }

    private void OnValidate() => dirty = true;

    [ContextMenu("Rebuild Shadow Mask")]
    private void RebuildShadowMask()
    {
        dirty = true;
        RefreshShadows();
    }

    private static void BeforeCamera(ScriptableRenderContext context, Camera camera)
    {
        if (Application.isPlaying && lastRenderFrame == Time.frameCount && !dirty) return;
        lastRenderFrame = Time.frameCount;
        RefreshShadows();
    }

    internal static void Register(TilemapPaletteShadow tilemap)
    {
        if (!tilemaps.Contains(tilemap)) tilemaps.Add(tilemap);
        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        RenderPipelineManager.beginCameraRendering += BeforeCamera;
        MarkDirty();
    }

    internal static void Unregister(TilemapPaletteShadow tilemap)
    {
        tilemaps.Remove(tilemap);
        MarkDirty();
        ReleaseIfUnused();
    }

    // Generated props stay fixed for the lifetime of the run. Remove them from
    // the per-frame transform checks and stamp them once alongside the hedges.
    internal static void CacheScenery(Transform root, Bounds bounds)
    {
        foreach (var caster in root.GetComponentsInChildren<ForestPaletteShadow>())
        {
            if (!caster.isActiveAndEnabled || !caster.IsUsable()) continue;
            scenery[caster] = new MaskStamp { Sprite = caster.shadowSprite,
                Matrix = caster.MaskMatrix, Strength = caster.strength };
        }
        foreach (var caster in root.GetComponentsInChildren<ShadowMaker>())
            if (caster.isActiveAndEnabled) scenery[caster] = caster.Stamp;
        active.RemoveAll(s => scenery.ContainsKey(s));
        spriteMasks.RemoveAll(s => scenery.ContainsKey(s));
        sceneryBounds = bounds;
        sceneryBounds.Expand(6f);
        MarkDirty();
    }

    internal static void MarkDirty()
    {
        sceneryPixels = null;
        dirty = true;
    }

    internal static void InvalidateTextureReadback(Texture2D texture)
    {
        if (texture != null) textureReadbacks.Remove(texture);
        MarkDirty();
    }

    internal static void Register(ShadowMaker shadow)
    {
        if (!spriteMasks.Contains(shadow)) spriteMasks.Add(shadow);
        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        RenderPipelineManager.beginCameraRendering += BeforeCamera;
        dirty = true;
    }

    internal static void Unregister(ShadowMaker shadow)
    {
        if (scenery.Remove(shadow)) sceneryPixels = null;
        spriteMasks.Remove(shadow);
        dirty = true;
        ReleaseIfUnused();
    }

    /// <summary>Also available to procedural level builders after changing shadow objects.</summary>
    public static void RefreshShadows()
    {
        foreach (var shadow in active)
        {
            if (shadow == null) continue;
            PaletteShadowExclusions.Sync(shadow.excludedRenderers, shadow.appliedExclusions);
            if (shadow.previousMatrix != shadow.MaskMatrix || shadow.previousSprite != shadow.shadowSprite ||
                shadow.previousStrength != shadow.strength)
                dirty = true;
        }
        foreach (var tilemap in tilemaps)
        {
            if (tilemap == null) continue;
            if (tilemap.CaptureChanges()) MarkDirty();
        }
        foreach (var shadow in spriteMasks)
        {
            if (shadow == null) continue;
            if (shadow.CaptureChanges()) dirty = true;
        }
        if (dirty) RebuildMask();
        Material palette = GameSession.ShadowMaterial ?? BackdropPalette;
        bool enabled = mask != null && palette != null;
        Shader.SetGlobalFloat("_ForestShadowEnabled", enabled ? 1f : 0f);
        if (!enabled) return;
        Shader.SetGlobalTexture("_ForestShadowMask", mask);
        Shader.SetGlobalVector("_ForestShadowBounds", maskBounds);
        foreach (string name in PaletteNames)
        {
            Color color = palette.GetColor("_" + name + "Replacement");
            // Match ShaderLab Color properties in the project's current color space.
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) color = color.linear;
            Shader.SetGlobalVector("_ForestShadow" + name, (Vector4)color);
        }
    }

    private static void RebuildMask()
    {
        using var marker = rebuildMarker.Auto();
        dirty = false;
        bool cache = scenery.Count != 0;
        Bounds bounds = cache ? sceneryBounds : default;
        bool hasBounds = cache;
        stamps.Clear();
        foreach (var shadow in active)
        {
            if (shadow == null) continue;
            shadow.previousMatrix = shadow.MaskMatrix;
            shadow.previousSprite = shadow.shadowSprite;
            shadow.previousStrength = shadow.strength;
            if (!shadow.IsUsable()) continue;
            stamps.Add(new MaskStamp { Sprite = shadow.shadowSprite, Matrix = shadow.MaskMatrix, Strength = shadow.strength });
        }
        if (!cache) CollectTilemaps(stamps);
        foreach (var shadow in spriteMasks)
            if (shadow != null) stamps.Add(shadow.Stamp);
        foreach (var stamp in stamps)
        {
            if (cache) break; // The generated bounds already cover the entire playable area.
            if (!stamp.IsUsable) continue;
            Bounds footprint = WorldBounds(stamp.Sprite, stamp.Matrix, stamp.DrawMode, stamp.RendererSize);
            if (hasBounds) bounds.Encapsulate(footprint);
            else { bounds = footprint; hasBounds = true; }
        }
        if (!hasBounds)
        {
            textureReadbacks.Clear();
            ReleaseMask();
            return;
        }

        // Snap to the art's pixel grid. Large levels reduce mask resolution rather than allocating unbounded textures.
        Vector2 min = new Vector2(Mathf.Floor(bounds.min.x * PixelsPerUnit),
            Mathf.Floor(bounds.min.y * PixelsPerUnit)) / PixelsPerUnit;
        Vector2 max = new Vector2(Mathf.Ceil(bounds.max.x * PixelsPerUnit),
            Mathf.Ceil(bounds.max.y * PixelsPerUnit)) / PixelsPerUnit;
        Vector2 size = Vector2.Max(max - min, Vector2.one / PixelsPerUnit);
        float density = Mathf.Min(PixelsPerUnit, MaxMaskSize / Mathf.Max(size.x, size.y));
        int width = Mathf.Clamp(Mathf.CeilToInt(size.x * density), 1, MaxMaskSize);
        int height = Mathf.Clamp(Mathf.CeilToInt(size.y * density), 1, MaxMaskSize);
        if (maskPixels == null || maskPixels.Length != width * height)
            maskPixels = new byte[width * height];
        else if (!cache)
            System.Array.Clear(maskPixels, 0, maskPixels.Length);
        if (cache)
        {
            // A moving actor only needs a copy of the baked mask and its own stamp.
            if (sceneryPixels == null || sceneryPixels.Length != maskPixels.Length)
            {
                sceneryPixels = new byte[maskPixels.Length];
                var fixedStamps = new List<MaskStamp>(scenery.Values);
                CollectTilemaps(fixedStamps);
                foreach (var stamp in fixedStamps)
                    if (stamp.IsUsable) StampSprite(stamp.Sprite, stamp.Matrix, stamp.Strength,
                        sceneryPixels, width, height, min, size, sources, stamp.DrawMode, stamp.RendererSize);
            }
            System.Buffer.BlockCopy(sceneryPixels, 0, maskPixels, 0, maskPixels.Length);
        }
        foreach (var stamp in stamps)
            if (stamp.IsUsable) StampSprite(stamp.Sprite, stamp.Matrix, stamp.Strength,
                maskPixels, width, height, min, size, sources, stamp.DrawMode, stamp.RendererSize);
        foreach (var texture in textureReadbacks.Keys)
            if (!sources.ContainsKey(texture)) unusedReadbacks.Add(texture);
        foreach (var texture in unusedReadbacks)
            textureReadbacks.Remove(texture);
        unusedReadbacks.Clear();
        sources.Clear();
        if (mask == null || mask.width != width || mask.height != height)
        {
            ReleaseMask();
            mask = new Texture2D(width, height, TextureFormat.R8, false, true)
            { name = "Forest Palette Shadow Mask", filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        }
        mask.SetPixelData(maskPixels, 0);
        mask.Apply(false, false);
        maskBounds = new Vector4(min.x, min.y, 1f / size.x, 1f / size.y);
    }

    private static void CollectTilemaps(List<MaskStamp> destination)
    {
        foreach (var tilemap in tilemaps)
            if (tilemap != null) tilemap.CollectStamps(destination);
    }

    private bool IsUsable() => shadowSprite != null && shadowSprite.texture.isReadable && strength > 0f &&
        Mathf.Abs(localScale.x * localScale.y * transform.lossyScale.x * transform.lossyScale.y) > 0.00001f;

    internal static Bounds LocalBounds(Sprite sprite, SpriteDrawMode drawMode, Vector2 rendererSize)
    {
        if (drawMode != SpriteDrawMode.Sliced) return sprite.bounds;
        Vector2 pivot = new Vector2(sprite.pivot.x / sprite.rect.width, sprite.pivot.y / sprite.rect.height);
        Vector2 min = -Vector2.Scale(pivot, rendererSize);
        return new Bounds((Vector3)(min + rendererSize * 0.5f), (Vector3)rendererSize);
    }

    private static Bounds WorldBounds(Sprite sprite, Matrix4x4 matrix,
        SpriteDrawMode drawMode = SpriteDrawMode.Simple, Vector2 rendererSize = default)
    {
        Bounds spriteBounds = LocalBounds(sprite, drawMode, rendererSize);
        var result = new Bounds(matrix.MultiplyPoint3x4(spriteBounds.min), Vector3.zero);
        result.Encapsulate(matrix.MultiplyPoint3x4(spriteBounds.max));
        result.Encapsulate(matrix.MultiplyPoint3x4(new Vector3(spriteBounds.min.x, spriteBounds.max.y)));
        result.Encapsulate(matrix.MultiplyPoint3x4(new Vector3(spriteBounds.max.x, spriteBounds.min.y)));
        return result;
    }

    private void Stamp(byte[] destination, int width, int height, Vector2 min, Vector2 size,
        Dictionary<Texture2D, Color32[]> sources)
        => StampSprite(shadowSprite, MaskMatrix, strength, destination, width, height, min, size, sources);

    private static void StampSprite(Sprite sprite, Matrix4x4 matrix, float opacity,
        byte[] destination, int width, int height, Vector2 min, Vector2 size,
        Dictionary<Texture2D, Color32[]> sources,
        SpriteDrawMode drawMode = SpriteDrawMode.Simple, Vector2 rendererSize = default)
    {
        Texture2D texture = sprite.texture;
        if (!sources.TryGetValue(texture, out var source))
        {
            source = ReadbackPixels(texture);
            sources.Add(texture, source);
        }
        Bounds footprint = WorldBounds(sprite, matrix, drawMode, rendererSize);
        int startX = Mathf.Max(0, Mathf.FloorToInt((footprint.min.x - min.x) / size.x * width));
        int endX = Mathf.Min(width - 1, Mathf.CeilToInt((footprint.max.x - min.x) / size.x * width));
        int startY = Mathf.Max(0, Mathf.FloorToInt((footprint.min.y - min.y) / size.y * height));
        int endY = Mathf.Min(height - 1, Mathf.CeilToInt((footprint.max.y - min.y) / size.y * height));
        Matrix4x4 inverse = matrix.inverse;
        Rect rect = sprite.rect;
        Bounds localBounds = LocalBounds(sprite, drawMode, rendererSize);
        for (int y = startY; y <= endY; y++)
            for (int x = startX; x <= endX; x++)
            {
                Vector3 world = new Vector3(min.x + (x + 0.5f) / width * size.x,
                    min.y + (y + 0.5f) / height * size.y, matrix.m23);
                Vector3 local = inverse.MultiplyPoint3x4(world);
                int px = Mathf.FloorToInt(local.x * sprite.pixelsPerUnit + sprite.pivot.x);
                int py = Mathf.FloorToInt(local.y * sprite.pixelsPerUnit + sprite.pivot.y);
                if (drawMode == SpriteDrawMode.Sliced)
                {
                    float xPosition = local.x - localBounds.min.x;
                    float yPosition = local.y - localBounds.min.y;
                    if (xPosition < 0f || yPosition < 0f || xPosition >= rendererSize.x || yPosition >= rendererSize.y)
                        continue;
                    Vector4 border = sprite.border;
                    px = Mathf.Min((int)rect.width - 1, Mathf.FloorToInt(MapSlicedAxis(
                        xPosition * sprite.pixelsPerUnit, rendererSize.x * sprite.pixelsPerUnit, rect.width, border.x, border.z)));
                    py = Mathf.Min((int)rect.height - 1, Mathf.FloorToInt(MapSlicedAxis(
                        yPosition * sprite.pixelsPerUnit, rendererSize.y * sprite.pixelsPerUnit, rect.height, border.y, border.w)));
                }
                if (px < 0 || py < 0 || px >= rect.width || py >= rect.height) continue;
                byte alpha = (byte)Mathf.RoundToInt(source[((int)rect.y + py) * texture.width + (int)rect.x + px].a * opacity);
                int index = y * width + x;
                // Union the masks: intersecting tree shadows do not repeatedly darken colors.
                if (alpha > destination[index]) destination[index] = alpha;
            }
    }

    private static Color32[] ReadbackPixels(Texture2D texture)
    {
        uint version = texture.updateCount;
        if (textureReadbacks.TryGetValue(texture, out var cached) && cached.Version == version)
            return cached.Pixels;

        if (texture.isReadable)
        {
            var pixels = texture.GetPixels32();
            textureReadbacks[texture] = (version, pixels);
            return pixels;
        }

        int width = texture.width;
        int height = texture.height;
        var previousTarget = RenderTexture.active;
        bool previousSrgbWrite = GL.sRGBWrite;
        var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var copy = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
        try
        {
            GL.sRGBWrite = false;
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            copy.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            var pixels = copy.GetPixels32();
            textureReadbacks[texture] = (version, pixels);
            return pixels;
        }
        finally
        {
            RenderTexture.active = previousTarget;
            GL.sRGBWrite = previousSrgbWrite;
            RenderTexture.ReleaseTemporary(target);
            if (Application.isPlaying) Destroy(copy); else DestroyImmediate(copy);
        }
    }

    private static float MapSlicedAxis(float position, float targetSize, float sourceSize, float nearBorder, float farBorder)
    {
        // Keep borders at their authored width, shrinking both proportionally only when necessary.
        float fit = Mathf.Min(1f, targetSize / Mathf.Max(0.00001f, nearBorder + farBorder));
        float nearSize = nearBorder * fit;
        float farSize = farBorder * fit;
        if (nearSize > 0f && position < nearSize) return position / nearSize * nearBorder;
        if (farSize > 0f && position >= targetSize - farSize)
            return sourceSize - farBorder + (position - targetSize + farSize) / farSize * farBorder;
        float t = Mathf.InverseLerp(nearSize, targetSize - farSize, position);
        return Mathf.Lerp(nearBorder, sourceSize - farBorder, t);
    }

    private static void ReleaseMask()
    {
        if (mask == null) return;
        if (Application.isPlaying) Destroy(mask); else DestroyImmediate(mask);
        mask = null;
    }

    private void OnDisable()
    {
        if (scenery.Remove(this)) sceneryPixels = null;
        PaletteShadowExclusions.Clear(appliedExclusions);
        active.Remove(this);
        dirty = true;
        ReleaseIfUnused();
    }

    private static void ReleaseIfUnused()
    {
        if (active.Count != 0 || tilemaps.Count != 0 || spriteMasks.Count != 0 || scenery.Count != 0) return;
        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        Shader.SetGlobalFloat("_ForestShadowEnabled", 0f);
        ReleaseMask();
        textureReadbacks.Clear();
        stamps.Clear();
        maskPixels = null;
        lastRenderFrame = -1;
    }

    private void OnDrawGizmosSelected()
    {
        if (shadowSprite == null) return;
        Matrix4x4 previous = Gizmos.matrix;
        Gizmos.matrix = MaskMatrix;
        Gizmos.color = new Color(0.2f, 0.4f, 0.2f, 0.8f);
        Gizmos.DrawWireCube(shadowSprite.bounds.center, shadowSprite.bounds.size);
        Gizmos.matrix = previous;
    }
}

/// <summary>Shares renderer exclusions so disabling one caster does not undo another's list.</summary>
internal static class PaletteShadowExclusions
{
    private sealed class Exclusion
    {
        internal int Owners;
        internal MaterialPropertyBlock Original;
    }

    private static readonly Dictionary<Renderer, Exclusion> active = new Dictionary<Renderer, Exclusion>();
    private static readonly List<Renderer> removed = new List<Renderer>();

    internal static void Sync(Renderer[] desired, HashSet<Renderer> applied)
    {
        removed.Clear();
        foreach (var renderer in applied)
            if (renderer == null || desired == null || System.Array.IndexOf(desired, renderer) < 0)
                removed.Add(renderer);
        foreach (var renderer in removed)
        {
            Release(renderer);
            applied.Remove(renderer);
        }
        if (desired == null) return;
        foreach (var renderer in desired)
        {
            if (renderer == null || !applied.Add(renderer)) continue;
            if (!active.TryGetValue(renderer, out var exclusion))
            {
                exclusion = new Exclusion { Original = new MaterialPropertyBlock() };
                renderer.GetPropertyBlock(exclusion.Original);
                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                properties.SetFloat("_ReceivePaletteShadows", 0f);
                renderer.SetPropertyBlock(properties);
                active.Add(renderer, exclusion);
            }
            exclusion.Owners++;
        }
    }

    internal static void Clear(HashSet<Renderer> applied)
    {
        foreach (var renderer in applied) Release(renderer);
        applied.Clear();
    }

    private static void Release(Renderer renderer)
    {
        if (!active.TryGetValue(renderer, out var exclusion) || --exclusion.Owners > 0) return;
        if (renderer != null) renderer.SetPropertyBlock(exclusion.Original);
        active.Remove(renderer);
    }
}
