using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;

public class GameSession : MonoBehaviour
{
    private const string BankedMoneyKey = "BankedMoney";
    private const string CollectedFrogKeyPrefix = "CollectedFrog.";
    private const string DefaultHubScene = "Assets/Scenes/Hub.unity";
    [SerializeField, Tooltip("Leave the run inactive on the hub; the play sign starts it before players enter a level.")]
    private bool hubMode;
    [SerializeField, Min(0f), Tooltip("Starting run duration in seconds.")]
    private float initialRunDuration;
    [SerializeField, Min(0), Tooltip("Seconds added when a frog lands in the mailbox.")]
    private int secondsPerFrog = 5;
    [SerializeField, Min(0), Tooltip("Seconds removed on each enemy tackle. Set to zero to disable the time penalty.")]
    private int tackleTimePenalty = 5;

    [Header("Forest Materials")]
    [FormerlySerializedAs("LightForestMaterial")]
    [SerializeField] private Material forestMaterial;
    [FormerlySerializedAs("DarkForestMaterial")]
    [SerializeField] private Material darkForestMaterial;

    public static GameSession instance { get; private set; }
    public static event Action ForestMaterialsChanged;
    public RunData CurrentRun { get; private set; }
    public static int BankedMoney => PlayerPrefs.GetInt(BankedMoneyKey);

    internal static bool TryGetCollectedFrogSize(FrogData data, out FrogSize size)
    {
        size = FrogSize.Small;
        if (data == null || string.IsNullOrEmpty(data.id)) return false;

        int saved = PlayerPrefs.GetInt(CollectedFrogKeyPrefix + data.id);
        if (saved == 2) size = FrogSize.Large;
        return saved > 0;
    }

    internal static void RecordFrogCapture(Frog frog)
    {
        var data = frog.Data;
        if (instance?.CurrentRun == null || data == null || string.IsNullOrEmpty(data.id))
            return;

        string key = CollectedFrogKeyPrefix + data.id;
        // Existing collection entries used 1 before sizes were saved.
        int capturedSize = frog.Size == FrogSize.Large ? 2 : 1;
        if (PlayerPrefs.GetInt(key) >= capturedSize) return;

        PlayerPrefs.SetInt(key, capturedSize);
        PlayerPrefs.Save();
    }
    private bool timeoutRequested;
    private bool timedRun;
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
                        UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/DarkSpring.mat");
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
            if (hubMode)
                instance.SetForestMaterials(forestMaterial, darkForestMaterial);
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        if (hubMode) ForestMaterialsChanged?.Invoke();
        else BeginRun(initialRunDuration);
    }

    private void Update()
    {
        if (CurrentRun == null || FadeHandler.IsTransitioning || timeoutRequested)
            return;

        CurrentRun.remainingTime = Mathf.Max(0f, CurrentRun.remainingTime - Time.deltaTime);
        if (CurrentRun.remainingTime == 0f && timedRun)
        {
            timeoutRequested = true;
            TryReturnToHub(DefaultHubScene);
        }
    }

    internal bool TryReturnToHub(string hubScene)
    {
        var run = CurrentRun;
        if (run == null) return false;
        if (!LocalMultiplayer.TryLoadWithPlayers(hubScene, SceneManager.GetActiveScene(), () => CompleteRun(run)))
            return false;

        // A frog already thrown before the exit or timeout still counts, even if its
        // landing tween hadn't finished. Copy the list because completion removes frogs.
        foreach (var frog in new List<FrogWander>(FrogWander.ActiveFrogs))
            if (frog != null) frog.CompletePendingDeposit(run);
        return true;
    }

    private static void BankRun(RunData run)
    {
        if (!run.TryBank()) return;
        int balance = (int)Math.Min(int.MaxValue, (long)BankedMoney + run.MoneyEarned);
        PlayerPrefs.SetInt(BankedMoneyKey, balance);
        PlayerPrefs.Save();
    }

    private void CompleteRun(RunData run)
    {
        BankRun(run);
        if (CurrentRun != run) return;
        CurrentRun = null;
        timeoutRequested = false;
        timedRun = false;
        ForestMaterialsChanged?.Invoke();
    }

    internal void BeginLevelRun()
    {
        if (CurrentRun == null)
            BeginRun(initialRunDuration);
    }

    public void BeginRun(float duration)
    {
        timeoutRequested = false;
        timedRun = duration > 0f;
        CurrentRun = new RunData(Mathf.Max(0f, duration), ForestMaterial, DarkForestMaterial, secondsPerFrog);
        ForestMaterialsChanged?.Invoke();
    }

    internal void RecordTackle()
    {
        if (CurrentRun == null || FadeHandler.IsTransitioning || timeoutRequested) return;
        CurrentRun.RecordTackle(timedRun ? tackleTimePenalty : 0);
    }

    public void SetForestMaterials(Material forest, Material darkForest)
    {
        if (CurrentRun == null)
        {
            if (forest != null) forestMaterial = forest;
            if (darkForest != null) darkForestMaterial = darkForest;
        }
        else
        {
            CurrentRun.forestMaterial = forest != null ? forest : forestMaterial;
            CurrentRun.darkForestMaterial = darkForest != null ? darkForest : darkForestMaterial;
        }
        ForestMaterialsChanged?.Invoke();
    }

    private void OnDestroy()
    {
        if (instance != this) return;
        instance = null;
        ForestMaterialsChanged?.Invoke();
    }
}
