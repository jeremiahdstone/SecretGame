using UnityEngine;

/// <summary>Uses the session's forest material on the assigned scenery renderers.</summary>
[DisallowMultipleComponent]
public sealed class ForestMaterialBinding : MonoBehaviour
{
    [SerializeField] private Renderer[] renderers = new Renderer[0];

    private Material[] originalMaterials;

    private void Reset()
    {
        var renderer = GetComponent<Renderer>();
        if (renderer != null) renderers = new[] { renderer };
    }

    private void OnEnable()
    {
        originalMaterials = new Material[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i] != null) originalMaterials[i] = renderers[i].sharedMaterial;

        GameSession.ForestMaterialsChanged += ApplyMaterial;
        ApplyMaterial();
    }

    private void OnDisable()
    {
        GameSession.ForestMaterialsChanged -= ApplyMaterial;
        SetMaterial(null);
    }

    private void ApplyMaterial()
    {
        var session = GameSession.instance;
        SetMaterial(session != null ? session.ForestMaterial : null);
    }

    private void SetMaterial(Material material)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            var renderer = renderers[i];
            if (renderer != null) renderer.sharedMaterial = material != null ? material : originalMaterials[i];
        }
    }
}
