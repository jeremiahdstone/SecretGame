using System;
using UnityEngine;
using UnityEngine.Serialization;

public class GameSession : MonoBehaviour
{
    [Header("Forest Materials")]
    [FormerlySerializedAs("LightForestMaterial")]
    [SerializeField] private Material forestMaterial;
    [FormerlySerializedAs("DarkForestMaterial")]
    [SerializeField] private Material darkForestMaterial;

    public static GameSession instance { get; private set; }
    public static event Action ForestMaterialsChanged;
    public RunData CurrentRun { get; private set; }
    public Material ForestMaterial => CurrentRun == null ? forestMaterial : CurrentRun.forestMaterial;
    public Material DarkForestMaterial => CurrentRun == null ? darkForestMaterial : CurrentRun.darkForestMaterial;

#if UNITY_EDITOR
    private static Material editorDarkForestMaterial;
#endif

    internal static Material ShadowMaterial
    {
        get
        {
            if (instance != null) return instance.DarkForestMaterial;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                if (editorDarkForestMaterial == null)
                    editorDarkForestMaterial =
                        UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/DarkGreenForestColors 1.mat");
                return editorDarkForestMaterial;
            }
#endif
            return null;
        }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        BeginRun(0f);
    }

    public void BeginRun(float duration)
    {
        CurrentRun = new RunData(duration, ForestMaterial, DarkForestMaterial);
        ForestMaterialsChanged?.Invoke();
    }

    public void SetForestMaterials(Material forest, Material darkForest)
    {
        CurrentRun.forestMaterial = forest != null ? forest : forestMaterial;
        CurrentRun.darkForestMaterial = darkForest != null ? darkForest : darkForestMaterial;
        ForestMaterialsChanged?.Invoke();
    }

    private void OnDestroy()
    {
        if (instance != this) return;
        instance = null;
        ForestMaterialsChanged?.Invoke();
    }
}
