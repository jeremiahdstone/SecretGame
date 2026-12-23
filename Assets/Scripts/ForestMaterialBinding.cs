using UnityEngine;

/// <summary>Uses the session's forest material on the assigned scenery renderers.</summary>
[DisallowMultipleComponent]
public sealed class ForestMaterialBinding : MonoBehaviour
{
    [Tooltip("Use GameSession's dark forest material for these renderers.")]
    [SerializeField] private bool useDarkMaterial;
    [SerializeField] private Renderer[] renderers = new Renderer[0];
    [Tooltip("Keep these renderers' shaders and settings, and copy the session's replacement colors.")]
    [SerializeField] private Renderer[] paletteOnlyRenderers = new Renderer[0];

    private Material[] originalMaterials;
    private Material[] paletteSources;
    private Material[] paletteInstances;

    private void Reset()
    {
        var renderer = GetComponent<Renderer>();
        if (renderer != null) renderers = new[] { renderer };
    }

    private void OnEnable()
    {
        originalMaterials = System.Array.ConvertAll(renderers, r => r != null ? r.sharedMaterial : null);
        paletteSources = System.Array.ConvertAll(paletteOnlyRenderers, r => r != null ? r.sharedMaterial : null);
        paletteInstances = new Material[paletteSources.Length];

        GameSession.ForestMaterialsChanged += ApplyMaterial;
        ApplyMaterial();
    }

    private void OnDisable()
    {
        GameSession.ForestMaterialsChanged -= ApplyMaterial;
        SetMaterial(null);
        foreach (var instance in paletteInstances)
        {
            if (instance == null) continue;
            if (Application.isPlaying) Destroy(instance); else DestroyImmediate(instance);
        }
    }

    private void ApplyMaterial()
    {
        var session = GameSession.instance;
        Material material = null;
        if (session != null)
            material = useDarkMaterial ? session.DarkForestMaterial : session.ForestMaterial;
        SetMaterial(material);
    }

    private void SetMaterial(Material material)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            var renderer = renderers[i];
            if (renderer != null) renderer.sharedMaterial = material != null ? material : originalMaterials[i];
        }

        for (int i = 0; i < paletteOnlyRenderers.Length; i++)
        {
            var renderer = paletteOnlyRenderers[i];
            var source = paletteSources[i];
            if (renderer == null || source == null) continue;
            if (material == null)
            {
                renderer.sharedMaterial = source;
                continue;
            }

            if (paletteInstances[i] == null)
                paletteInstances[i] = new Material(source) { hideFlags = HideFlags.DontSave };
            var instance = paletteInstances[i];
            foreach (string name in ForestPaletteShadow.PaletteNames)
            {
                string property = "_" + name + "Replacement";
                if (source.HasProperty(property))
                    instance.SetColor(property, material.HasProperty(property) ? material.GetColor(property) : source.GetColor(property));
            }
            renderer.sharedMaterial = instance;
        }
    }
}
