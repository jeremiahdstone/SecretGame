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
    private int tackleTimePenalty = 10;

    [Header("Forest Materials")]
    [FormerlySerializedAs("LightForestMaterial")]
    [SerializeField] private Material forestMaterial;
    [FormerlySerializedAs("DarkForestMaterial")]
    [SerializeField] private Material darkForestMaterial;

    public static GameSession instance { get; private set; }
    public static event Action ForestMaterialsChanged;
    public RunData CurrentRun { get; private set; }
    public GameSettings MenuSettings { get; private set; }
    public RunResult LastRunResult { get; private set; }
    public static int BankedMoney => PlayerPrefs.GetInt(BankedMoneyKey);

    internal static bool HasCollectedFrog(FrogData data, FrogSize size)
    {
        if (data == null || string.IsNullOrEmpty(data.id)) return false;
        int saved = PlayerPrefs.GetInt(CollectedFrogKeyPrefix + data.id);
        int sizeFlag = size == FrogSize.Large ? 2 : 1;
        return (saved & sizeFlag) != 0;
    }

    internal static void RecordFrogCapture(Frog frog)
    {
        var data = frog.Data;
        if (instance?.CurrentRun == null || data == null || string.IsNullOrEmpty(data.id))
            return;

        string key = CollectedFrogKeyPrefix + data.id;
        // The existing values (1 = small, 2 = large) are also independent size flags.
        // Keep both discoveries instead of replacing the small frog with the large one.
        int saved = PlayerPrefs.GetInt(key);
        int sizeFlag = frog.Size == FrogSize.Large ? 2 : 1;
        int collected = saved | sizeFlag;
        if (saved == collected) return;

        PlayerPrefs.SetInt(key, collected);
        PlayerPrefs.Save();
    }
    private bool timeoutRequested;
    private bool timedRun;
    private int activeTackleTimePenalty;
    private Scene runScene;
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
        var startingScene = gameObject.scene;
        DontDestroyOnLoad(gameObject);
        if (hubMode) ForestMaterialsChanged?.Invoke();
        else BeginRun(initialRunDuration, secondsPerFrog, tackleTimePenalty, 75, startingScene);
    }

    private void Update()
    {
        // All habitat Start methods run before Update, so species and sell values
        // are final here. Freeze the total before players can deposit any frogs.
        InitializeRunQuota();
        if (CurrentRun == null || FadeHandler.IsTransitioning || timeoutRequested)
            return;

        CurrentRun.remainingTime = Mathf.Max(0f, CurrentRun.remainingTime - Time.deltaTime);
        if (CurrentRun.remainingTime == 0f && timedRun)
        {
            timeoutRequested = true;
            if (!TryReturnToHub(DefaultHubScene)) timeoutRequested = false;
        }
    }

    internal bool TryReturnToHub(string hubScene)
    {
        var run = CurrentRun;
        if (run == null) return false;
        InitializeRunQuota();
        // Pending mailbox throws still earn money, but their time bonus cannot undo
        // a deadline that already triggered the return to the hub.
        bool timedOut = timeoutRequested || (timedRun && run.remainingTime <= 0f);
        if (!LocalMultiplayer.TryLoadWithPlayers(hubScene, SceneManager.GetActiveScene(), () => CompleteRun(run, timedOut)))
            return false;

        // A frog already thrown before the exit or timeout still counts, even if its
        // landing tween hadn't finished. Copy the list because completion removes frogs.
        foreach (var frog in new List<FrogWander>(FrogWander.ActiveFrogs))
            if (frog != null) frog.CompletePendingDeposit(run);
        return true;
    }

    internal bool TryAbandonRun()
    {
        var run = CurrentRun;
        if (run == null) return false;
        return LocalMultiplayer.TryLoadWithPlayers(DefaultHubScene, SceneManager.GetActiveScene(), () =>
        {
            if (CurrentRun != run) return;
            CurrentRun = null;
            LastRunResult = null;
            timeoutRequested = false;
            timedRun = false;
            ForestMaterialsChanged?.Invoke();
        });
    }

    private void BankRun(RunData run, bool timedOut)
    {
        if (!run.TryBank(timedOut)) return;
        LastRunResult = run.Result;
        int balance = (int)Math.Min(int.MaxValue, (long)BankedMoney + run.Result.FinalEarnings);
        PlayerPrefs.SetInt(BankedMoneyKey, balance);
        PlayerPrefs.Save();
    }

    private void CompleteRun(RunData run, bool timedOut)
    {
        BankRun(run, timedOut);
        if (CurrentRun != run) return;
        CurrentRun = null;
        timeoutRequested = false;
        timedRun = false;
        ForestMaterialsChanged?.Invoke();
    }

    internal void RememberMenuSettings(GameSettings settings) => MenuSettings = settings.Copy();

    internal void BeginLevelRun(GameSettings settings)
    {
        if (CurrentRun == null)
            BeginRun(settings.durationSeconds, settings.secondsPerFrog, settings.tackleTimePenalty,
                settings.quotaPercent, SceneManager.GetActiveScene());
    }

    public void BeginRun(float duration) =>
        BeginRun(duration, secondsPerFrog, tackleTimePenalty, 75, SceneManager.GetActiveScene());

    private void BeginRun(float duration, int frogBonus, int tacklePenalty, int quotaPercent, Scene scene)
    {
        timeoutRequested = false;
        timedRun = duration > 0f;
        activeTackleTimePenalty = Mathf.Max(0, tacklePenalty);
        runScene = scene;
        CurrentRun = new RunData(Mathf.Max(0f, duration), ForestMaterial, DarkForestMaterial, frogBonus, quotaPercent);
        ForestMaterialsChanged?.Invoke();
    }

    private void InitializeRunQuota()
    {
        if (CurrentRun == null || CurrentRun.QuotaInitialized || !runScene.IsValid() || !runScene.isLoaded) return;
        long total = 0;
        foreach (var wanderer in FrogWander.ActiveFrogs)
            if (wanderer != null && wanderer.gameObject.scene == runScene && wanderer.TryGetComponent<Frog>(out var frog))
                total = Math.Min(int.MaxValue, total + frog.SellValue);
        CurrentRun.InitializeQuota((int)total);
    }

    internal void RecordTackle()
    {
        if (CurrentRun == null || FadeHandler.IsTransitioning || timeoutRequested) return;
        CurrentRun.RecordTackle(timedRun ? activeTackleTimePenalty : 0);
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
