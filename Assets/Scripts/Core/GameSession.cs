using System;
using UnityEngine;
using UnityEngine.Serialization;

public class GameSession : MonoBehaviour
{
    [SerializeField, Min(0f), Tooltip("Starting run duration in seconds.")]
    private float initialRunDuration;
    [SerializeField, Min(0), Tooltip("Seconds added when a frog lands in the mailbox.")]
    private int secondsPerFrog = 5;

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
        BeginRun(initialRunDuration);
    }

    private void Update()
    {
        if (CurrentRun != null && CurrentRun.remainingTime > 0f)
            CurrentRun.remainingTime = Mathf.Max(0f, CurrentRun.remainingTime - Time.deltaTime);
    }

    public void BeginRun(float duration)
    {
        CurrentRun = new RunData(Mathf.Max(0f, duration), ForestMaterial, DarkForestMaterial, secondsPerFrog);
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
