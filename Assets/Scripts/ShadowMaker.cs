using System.Collections.Generic;
using UnityEngine;

/// <summary>Uses this sprite's visible shape as a dark-palette mask without drawing the sprite itself.</summary>
[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
public class ShadowMaker : MonoBehaviour
{
    [SerializeField] private Material darkPalette;
    [SerializeField, Range(0f, 1f)] private float strength = 1f;
    [SerializeField] private Renderer[] excludedRenderers = new Renderer[0];

    private SpriteRenderer source;
    private bool previousForceRenderingOff;
    private ForestPaletteShadow.MaskStamp previousStamp;
    private bool warnedAboutTexture;
    private FrogWander frog;
    private readonly HashSet<Renderer> appliedExclusions = new HashSet<Renderer>();

    internal Material DarkPalette => darkPalette;
    internal ForestPaletteShadow.MaskStamp Stamp => new ForestPaletteShadow.MaskStamp
    {
        Sprite = source.sprite,
        Matrix = transform.localToWorldMatrix * Matrix4x4.Scale(
            new Vector3(source.flipX ? -1f : 1f, source.flipY ? -1f : 1f, 1f)),
        // IsCarried stays true throughout pickup and drop, until the frog lands.
        Strength = source.enabled && (frog == null || !frog.IsCarried) ? strength * source.color.a : 0f,
        DrawMode = source.drawMode,
        RendererSize = source.size
    };

    private void OnEnable()
    {
        source = GetComponent<SpriteRenderer>();
        frog = GetComponentInParent<FrogWander>();
        previousForceRenderingOff = source.forceRenderingOff;
        source.forceRenderingOff = true;
        AssignDefaultPalette();
        PaletteShadowExclusions.Sync(excludedRenderers, appliedExclusions);
        ForestPaletteShadow.Register(this);
    }

    private void Reset() => AssignDefaultPalette();

    private void OnTransformParentChanged()
    {
        frog = GetComponentInParent<FrogWander>();
        ForestPaletteShadow.MarkDirty();
    }

    private void AssignDefaultPalette()
    {
#if UNITY_EDITOR
        if (darkPalette == null)
            darkPalette = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/DarkGreenForestColors 1.mat");
#endif
    }

    private void OnValidate()
    {
        warnedAboutTexture = false;
        ForestPaletteShadow.MarkDirty();
    }

    internal bool CaptureChanges()
    {
        source.forceRenderingOff = true;
        PaletteShadowExclusions.Sync(excludedRenderers, appliedExclusions);
        var stamp = Stamp;
        if (stamp.Sprite != null && !stamp.Sprite.texture.isReadable && !warnedAboutTexture)
        {
            Debug.LogWarning($"Shadow Maker needs Read/Write enabled on '{stamp.Sprite.texture.name}'.", this);
            warnedAboutTexture = true;
        }
        bool changed = previousStamp.Sprite != stamp.Sprite || previousStamp.Matrix != stamp.Matrix ||
            previousStamp.Strength != stamp.Strength || previousStamp.DrawMode != stamp.DrawMode ||
            previousStamp.RendererSize != stamp.RendererSize;
        previousStamp = stamp;
        return changed;
    }

    [ContextMenu("Rebuild Shadow Mask")]
    public void RebuildShadowMask()
    {
        AssignDefaultPalette();
        ForestPaletteShadow.MarkDirty();
        ForestPaletteShadow.RefreshShadows();
    }

    private void OnDisable()
    {
        if (source != null) source.forceRenderingOff = previousForceRenderingOff;
        PaletteShadowExclusions.Clear(appliedExclusions);
        ForestPaletteShadow.Unregister(this);
    }

    private void OnDrawGizmosSelected()
    {
        var renderer = GetComponent<SpriteRenderer>();
        if (renderer.sprite == null) return;
        Matrix4x4 previous = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix * Matrix4x4.Scale(
            new Vector3(renderer.flipX ? -1f : 1f, renderer.flipY ? -1f : 1f, 1f));
        Gizmos.color = new Color(0.2f, 0.4f, 0.2f, 0.8f);
        Bounds bounds = ForestPaletteShadow.LocalBounds(renderer.sprite, renderer.drawMode, renderer.size);
        Gizmos.DrawWireCube(bounds.center, bounds.size);
        Gizmos.matrix = previous;
    }
}
