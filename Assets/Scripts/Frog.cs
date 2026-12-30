using UnityEngine;

public enum FrogSize
{
    Small,
    Large
}

[ExecuteAlways, DisallowMultipleComponent]
public sealed class Frog : MonoBehaviour
{
    [SerializeField] private FrogData data;
    [SerializeField] private FrogSize size;
    [SerializeField] private SpriteRenderer spriteRenderer;

    private static readonly int Body = Shader.PropertyToID("_GreenReplacement");
    private static readonly int BodyDetail = Shader.PropertyToID("_BlueReplacement");
    private static readonly int Belly = Shader.PropertyToID("_YellowReplacement");
    private static readonly int Eyes = Shader.PropertyToID("_WhiteReplacement");
    private static readonly int Pupils = Shader.PropertyToID("_RedReplacement");
    private static readonly int Outline = Shader.PropertyToID("_BlackReplacement");

    private MaterialPropertyBlock properties;
    private SpriteRenderer paletteRenderer;

    public FrogData Data
    {
        get => data;
        set
        {
            data = value;
            if (isActiveAndEnabled) ApplyPalette();
        }
    }

    public FrogSize Size => size;
    internal SpriteRenderer VisualRenderer => spriteRenderer;

    public int SellValue => SellValueFor(data, size);

    public static int SellValueFor(FrogData variety, FrogSize frogSize)
    {
        int baseValue = variety != null ? Mathf.Max(0, variety.sellValue) : 0;
        return frogSize == FrogSize.Small ? (int)((long)baseValue * 3 / 4) : baseValue;
    }

    private void OnEnable() => ApplyPalette();

    private void OnDisable() => RestorePalette();

#if UNITY_EDITOR
    private bool refreshQueued;

    // OnValidate can run during loading. Apply renderer changes on the next editor update.
    private void OnValidate() => refreshQueued = true;

    private void Update()
    {
        if (!refreshQueued) return;
        refreshQueued = false;
        ApplyPalette();
    }
#endif

    private void ApplyPalette()
    {
        var palette = data != null ? data.palette : null;
        if (palette == null || paletteRenderer != spriteRenderer) RestorePalette();
        if (palette != null && SetPalette(spriteRenderer, palette)) paletteRenderer = spriteRenderer;
    }

    private void RestorePalette()
    {
        SetPalette(paletteRenderer, null);
        paletteRenderer = null;
    }

    private bool SetPalette(SpriteRenderer renderer, FrogPalette palette)
    {
        if (renderer == null) return false;
        var material = renderer.sharedMaterial;
        if (material == null || !material.HasProperty(Body)) return false;

        properties ??= new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties);
        SetReplacement(Body, palette?.body, material);
        SetReplacement(BodyDetail, palette?.bodyDetail, material);
        SetReplacement(Belly, palette?.belly, material);
        SetReplacement(Eyes, palette?.eyes, material);
        SetReplacement(Pupils, palette?.pupils, material);
        SetReplacement(Outline, palette?.outline, material);
        renderer.SetPropertyBlock(properties);
        return true;
    }

    private void SetReplacement(int property, Color32? color, Material material)
    {
        properties.SetColor(property, color.HasValue ? (Color)color.Value : material.GetColor(property));
    }
}
