using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;

public class GameSession : MonoBehaviour
{
    internal const string BankedMoneyKey = "BankedMoney";
    private const string CollectedFrogKeyPrefix = "CollectedFrog.";
    internal const string DefaultHubScene = "Assets/Scenes/Hub.unity";
    internal const string MainMenuScene = "Assets/Scenes/MainMenu.unity";
    private const int RoundCountdownBeats = 3;
    private const float GoDisplayDuration = 0.55f;
    private const float TimeoutDisplayDuration = 1f;
    [SerializeField, Tooltip("Leave the run inactive on the hub; the play sign starts it before players enter a level.")]
    private bool hubMode;
    [SerializeField, Min(0f), Tooltip("Starting run duration in seconds.")]
    private float initialRunDuration;
    [SerializeField, Min(0), Tooltip("Seconds added when a frog lands in the mailbox.")]
    private int secondsPerFrog = 5;
    [SerializeField, Min(0), Tooltip("Seconds removed on each enemy tackle. Set to zero to disable the time penalty.")]
    private int tackleTimePenalty = 10;

    [Header("Music")]
    [SerializeField] private MusicSettings musicSettings;
    private RunMusic music;
    private int? levelMusicTrack;
    private bool roundStarting;
    private double nextCountdownChange;
    internal int? RoundStartBeat { get; private set; }
    internal bool HasTimedOut => timeoutRequested;
    internal static bool RoundIsEnding => instance != null &&
        (instance.HasTimedOut || instance.CurrentRun?.Result != null);
    internal static bool BlocksRoundGameplay => instance != null &&
        (instance.roundStarting || RoundIsEnding);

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
    public static int BankedMoney => SaveSlots.Progress?.money ?? PlayerPrefs.GetInt(BankedMoneyKey);

    internal static bool HasCollectedFrog(FrogData data, FrogSize size)
    {
        if (data == null || string.IsNullOrEmpty(data.id)) return false;
        if (SaveSlots.Progress is GameData progress)
            return progress.discoveredFrogs.Exists(frog => frog.varietyId == data.id && frog.size == size);
        int saved = PlayerPrefs.GetInt(CollectedFrogKeyPrefix + data.id);
        int sizeFlag = size == FrogSize.Large ? 2 : 1;
        return (saved & sizeFlag) != 0;
    }

    /// <summary>Records a successful mailbox deposit, returning true for a newly discovered species/size.</summary>
    internal static bool RecordFrogCapture(Frog frog)
    {
        var data = frog != null ? frog.Data : null;
        if (instance?.CurrentRun == null || instance.CurrentRun.Result != null || data == null || string.IsNullOrEmpty(data.id))
            return false;

        if (SaveSlots.Progress is GameData progress)
        {
            if (HasCollectedFrog(data, frog.Size)) return false;
            if (!progress.discoveredFrogs.Exists(entry => entry.varietyId == data.id))
                instance.CurrentRun.DiscoverSpecies(data);
            progress.discoveredFrogs.Add(new DepositedFrog { varietyId = data.id, size = frog.Size });
            return true;
        }

        string key = CollectedFrogKeyPrefix + data.id;
        // The existing values (1 = small, 2 = large) are also independent size flags.
        // Keep both discoveries instead of replacing the small frog with the large one.
        int saved = PlayerPrefs.GetInt(key);
        int sizeFlag = frog.Size == FrogSize.Large ? 2 : 1;
        int collected = saved | sizeFlag;
        if (saved == collected) return false;
        if (saved == 0) instance.CurrentRun.DiscoverSpecies(data);

        PlayerPrefs.SetInt(key, collected);
        PlayerPrefs.Save();
        return true;
    }
    private bool timeoutRequested;
    private double returnToHubAt;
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
        if (musicSettings != null)
            music = new RunMusic(gameObject, musicSettings);
        if (hubMode)
        {
            music?.EnterHub();
            ForestMaterialsChanged?.Invoke();
        }
        else BeginRun(initialRunDuration, secondsPerFrog, tackleTimePenalty, 75, startingScene, countdown: true);
    }

    private void Update()
    {
        // All habitat Start methods run before Update, so species and sell values
        // are final here. Freeze the total before players can deposit any frogs.
        InitializeRunQuota();
        if (CurrentRun == null || CurrentRun.Result != null || FadeHandler.IsTransitioning)
            return;
        if (timeoutRequested)
        {
            if (Time.unscaledTimeAsDouble >= returnToHubAt) TryReturnToHub(DefaultHubScene);
            return;
        }
        if (UpdateRoundCountdown() || ManholeExit.IsExtracting)
            return;

        CurrentRun.remainingTime = Mathf.Max(0f, CurrentRun.remainingTime - Time.deltaTime);
        if (music?.HasLevelMusic == true)
        {
            bool pursuing = false;
            foreach (var enemy in StealthEnemyAI.ActiveEnemies)
                if (enemy != null && enemy.gameObject.scene == runScene && enemy.IsPursuing)
                {
                    pursuing = true;
                    break;
                }
            music.UpdateLevelSpeed(CurrentRun.remainingTime, pursuing);
        }

        if (CurrentRun.remainingTime == 0f && timedRun)
        {
            timeoutRequested = true;
            returnToHubAt = Time.unscaledTimeAsDouble + TimeoutDisplayDuration;
            PlayRoundEnding(timedOut: true, quotaMet: CurrentRun.QuotaMet);
        }
    }

    private void LateUpdate() => music?.UpdatePause(PauseMenu.IsPauseMenuOpen);

    private bool UpdateRoundCountdown()
    {
        double now = Time.unscaledTimeAsDouble;
        if (!roundStarting)
        {
            if (RoundStartBeat == 0 && now >= nextCountdownChange)
                ClearRoundCountdown();
            return false;
        }

        if (now < nextCountdownChange) return true;
        int beat = RoundStartBeat.HasValue ? RoundStartBeat.Value - 1 : RoundCountdownBeats;
        RoundStartBeat = beat;
        nextCountdownChange = now + (beat > 0 ? 1f : GoDisplayDuration);
        if (beat > 0)
            UIAudio.PlayClockTick();
        else
        {
            roundStarting = false;
            UIAudio.PlayRoundWhistle(1f);
            music?.BeginLevel(CurrentRun.remainingTime, levelMusicTrack);
        }
        return true;
    }

    private void ClearRoundCountdown()
    {
        roundStarting = false;
        nextCountdownChange = 0d;
        RoundStartBeat = null;
    }

    internal bool TryReturnToHub(string hubScene)
    {
        var run = CurrentRun;
        if (run == null || run.Result != null || FadeHandler.IsTransitioning) return false;
        InitializeRunQuota();
        // Pending mailbox throws still earn money, but their time bonus cannot undo
        // a deadline that already triggered the return to the hub.
        bool timedOut = timeoutRequested || (timedRun && run.remainingTime <= 0f);
        // A frog already thrown before the exit or timeout still counts, even if its
        // landing tween hadn't finished. Copy the list because completion removes frogs.
        MailboxDeposit.CompletePending(run);
        if (!timeoutRequested) PlayRoundEnding(timedOut, run.QuotaMet);
        var scene = SceneManager.GetActiveScene();
        bool ReturnToHub() => LocalMultiplayer.TryLoadWithPlayers(hubScene, scene, () => CompleteRun(run, timedOut));
        foreach (var panel in FindObjectsByType<RunResultsPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (panel.gameObject.scene != scene) continue;
            foreach (var player in PlayerInput.all)
                if (player.gameObject.scene == scene) run.RegisterPlayer(player);
            panel.Show(run.Complete(timedOut), ReturnToHub);
            return true;
        }
        return ReturnToHub();
    }

    internal bool TryAbandonRun()
    {
        var run = CurrentRun;
        if (run == null || timeoutRequested) return false;
        bool leaving = LocalMultiplayer.TryLoadWithPlayers(DefaultHubScene, SceneManager.GetActiveScene(), () =>
        {
            if (CurrentRun != run) return;
            if (SaveSlots.Progress != null) SaveSlots.Checkpoint();
            CurrentRun = null;
            ClearRoundCountdown();
            LastRunResult = null;
            timeoutRequested = false;
            timedRun = false;
            music?.EnterHub();
            ForestMaterialsChanged?.Invoke();
        });
        if (leaving) PlayRoundEnding(timedOut: false, quotaMet: false);
        return leaving;
    }

    private void PlayRoundEnding(bool timedOut, bool quotaMet)
    {
        foreach (var player in PlayerInput.all)
            if (player.gameObject.scene == runScene && player.TryGetComponent<PlayerCarry>(out var carry))
                carry.EndTransport();
        UIAudio.PlayRoundWhistle(0.9f);
        music?.EndLevel(timedOut, quotaMet);
    }

    private void BankRun(RunData run, bool timedOut)
    {
        if (!run.TryBank(timedOut)) return;
        LastRunResult = run.Result;
        int balance = (int)Math.Min(int.MaxValue, (long)BankedMoney + run.Result.FinalEarnings);
        if (SaveSlots.Progress is GameData progress)
        {
            progress.money = balance;
            SaveSlots.Checkpoint();
        }
        else
        {
            PlayerPrefs.SetInt(BankedMoneyKey, balance);
            PlayerPrefs.Save();
        }
    }

    internal bool TryGoToMainMenu()
    {
        if (CurrentRun != null || SceneManager.GetActiveScene().path != DefaultHubScene) return false;
        if (!FadeHandler.Instance.TryLoadScene(MainMenuScene, _ =>
            {
                SaveSlots.Close();
                Destroy(gameObject);
            })) return false;
        SaveSlots.Checkpoint();
        return true;
    }

    private void CompleteRun(RunData run, bool timedOut)
    {
        BankRun(run, timedOut);
        if (CurrentRun != run) return;
        CurrentRun = null;
        ClearRoundCountdown();
        timeoutRequested = false;
        timedRun = false;
        music?.EnterHub();
        ForestMaterialsChanged?.Invoke();
    }

    internal void RememberMenuSettings(GameSettings settings) => MenuSettings = settings.Copy();

    internal void FadeHubMusicForRoundStart() => music?.FadeHubForRoundStart();
    internal void SetHubMusicArea(HubMusicArea area) => music?.SetHubArea(area);
    internal void EnterDuckShopMusic() => music?.EnterShop();
    internal void ExitDuckShopMusic() => music?.ExitShop();

    internal void BeginLevelRun(GameSettings settings)
    {
        if (CurrentRun == null)
            BeginRun(settings.durationSeconds, settings.secondsPerFrog, settings.tackleTimePenalty,
                settings.quotaPercent, SceneManager.GetActiveScene(), countdown: true, musicTrack: settings.musicTrack);
    }

    public void BeginRun(float duration) =>
        BeginRun(duration, secondsPerFrog, tackleTimePenalty, 75, SceneManager.GetActiveScene());

    private void BeginRun(float duration, int frogBonus, int tacklePenalty, int quotaPercent, Scene scene,
        bool countdown = false, int? musicTrack = null)
    {
        timeoutRequested = false;
        timedRun = duration > 0f;
        activeTackleTimePenalty = Mathf.Max(0, tacklePenalty);
        runScene = scene;
        levelMusicTrack = musicTrack;
        CurrentRun = new RunData(Mathf.Max(0f, duration), forestMaterial, darkForestMaterial, frogBonus, quotaPercent);
        DuckCatalog.Load()?.ApplyEnabledAbilities(CurrentRun);
        ClearRoundCountdown();
        roundStarting = countdown;
        if (!countdown) music?.BeginLevel(CurrentRun.remainingTime, levelMusicTrack);
        ForestMaterialsChanged?.Invoke();
    }

    private void InitializeRunQuota()
    {
        if (CurrentRun == null || CurrentRun.QuotaInitialized || !runScene.IsValid() || !runScene.isLoaded) return;
        long total = 0;
        int frogCount = 0;
        foreach (var wanderer in FrogWander.ActiveFrogs)
            if (wanderer != null && wanderer.gameObject.scene == runScene && wanderer.TryGetComponent<Frog>(out var frog))
            {
                frogCount++;
                total = Math.Min(int.MaxValue, total + frog.SellValue);
            }
        CurrentRun.InitializeQuota((int)total, frogCount);
    }

    internal void RecordTackle() => RecordPlayerTackle(-1);

    internal void RecordPlayerTackle(int playerIndex)
    {
        if (CurrentRun == null || FadeHandler.IsTransitioning || timeoutRequested) return;
        CurrentRun.RecordTackle(timedRun ? activeTackleTimePenalty : 0, playerIndex);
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
        music?.Dispose();
        if (instance != this) return;
        instance = null;
        ForestMaterialsChanged?.Invoke();
    }
}
