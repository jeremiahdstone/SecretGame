using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[Serializable]
public class RunData
{
    private readonly int secondsPerFrog;
    private bool banked;
    private int availableToads;
    private readonly SortedDictionary<int, PlayerRunStats> participants = new();
    private readonly List<PlayerRunStats> departed = new();
    private readonly List<string> newSpecies = new();

    internal void RegisterPlayer(int index)
    {
        if (Result == null && index >= 0 && !participants.ContainsKey(index))
            participants.Add(index, new PlayerRunStats(index));
    }

    internal void RegisterPlayer(PlayerInput input)
    {
        if (Result != null) return;
        int index = input.playerIndex;
        if (participants.TryGetValue(index, out var previous) && previous.OwnerId != 0 &&
            previous.OwnerId != input.GetInstanceID())
        {
            // A late join can reuse the slot of someone who dropped out.
            departed.Add(previous);
            participants.Remove(index);
        }
        RegisterPlayer(index);
        participants[index].Remember(input);
    }

    internal void DiscoverSpecies(FrogData data)
    {
        if (Result == null)
            newSpecies.Add(data.ToadName);
    }

    public Material forestMaterial;
    public Material darkForestMaterial;
    private Material baseForestMaterial;
    private Material baseDarkForestMaterial;

    public float remainingTime;

    public List<DepositedFrog> depositedFrogs = new();

    public int frogsCaught;
    public int timesCaught;
    public int timePickupsCollected;
    public int MoneyEarned { get; private set; }
    public int QuotaPercent { get; }
    public int AvailableFrogValue { get; private set; }
    public int Quota { get; private set; }
    public bool QuotaInitialized { get; private set; }
    public bool HasQuota => QuotaInitialized && Quota > 0;
    public bool QuotaMet => !HasQuota || MoneyEarned >= Quota;
    public RunResult Result { get; private set; }
    public long DepositTimeEarned { get; private set; }
    public long TackleTimeLost { get; private set; }
    public int ToadPayoutMultiplier { get; set; } = 1;
    public bool IgnoreToadCarrySlowdown { get; set; }
    public float EnemySpeedMultiplier { get; set; } = 1f;
    public float EnemyDetectionTimeMultiplier { get; set; } = 1f;

    public RunData(float duration, Material forestMaterial, Material darkForestMaterial, int secondsPerFrog = 5,
        int quotaPercent = 75)
    {
        remainingTime = duration;
        SetBaseForestMaterials(forestMaterial, darkForestMaterial);
        this.secondsPerFrog = Mathf.Max(0, secondsPerFrog);
        QuotaPercent = Mathf.Clamp(quotaPercent, 0, 100);
    }

    internal void SetBaseForestMaterials(Material forest, Material darkForest)
    {
        baseForestMaterial = forestMaterial = forest;
        baseDarkForestMaterial = darkForestMaterial = darkForest;
    }

    internal void ResetDuckModifiers()
    {
        forestMaterial = baseForestMaterial;
        darkForestMaterial = baseDarkForestMaterial;
        ToadPayoutMultiplier = 1;
        IgnoreToadCarrySlowdown = false;
        EnemySpeedMultiplier = 1f;
        EnemyDetectionTimeMultiplier = 1f;
    }

    /// <summary>Called once after the level's habitats have assigned their frog species.</summary>
    public void InitializeQuota(int totalFrogValue, int frogCount = 0)
    {
        if (QuotaInitialized || Result != null) return;
        AvailableFrogValue = Mathf.Max(0, totalFrogValue);
        availableToads = frogCount;
        Quota = RunResult.CalculateQuota(AvailableFrogValue, QuotaPercent);
        QuotaInitialized = true;
    }

    public void RecordDeposit(Frog frog, int playerIndex = -1)
    {
        if (Result != null || frog == null) return;
        frogsCaught++;
        int payout = (int)Math.Min(int.MaxValue, (long)frog.SellValue * ToadPayoutMultiplier);

        RegisterPlayer(playerIndex);
        if (participants.TryGetValue(playerIndex, out var player))
            player.Deposit(frog.Data != null ? frog.Data.rarity : FrogRarity.Common, secondsPerFrog, payout);

        remainingTime += secondsPerFrog;
        DepositTimeEarned += secondsPerFrog;
        MoneyEarned = (int)Math.Min(int.MaxValue, (long)MoneyEarned + payout);
        if (frog.Data != null && !string.IsNullOrEmpty(frog.Data.id))
            depositedFrogs.Add(new DepositedFrog { varietyId = frog.Data.id, size = frog.Size });
    }

    public void RecordDetection(int playerIndex)
    {
        if (Result != null || playerIndex < 0) return;
        RegisterPlayer(playerIndex);
        participants[playerIndex].RecordDetection();
    }

    public void RecordTackle(int penaltySeconds, int playerIndex = -1)
    {
        if (Result != null) return;
        timesCaught++;
        RegisterPlayer(playerIndex);
        if (participants.TryGetValue(playerIndex, out var player)) player.RecordTackle();
        int penalty = Mathf.Max(0, penaltySeconds);
        remainingTime = Mathf.Max(0f, remainingTime - penalty);
        TackleTimeLost += penalty;
    }

    public RunResult Complete(bool timedOut)
    {
        if (Result != null) return Result;
        var players = new List<PlayerRunStats>(departed);
        players.AddRange(participants.Values);
        players.Sort((a, b) => a.PlayerIndex.CompareTo(b.PlayerIndex));
        Result = new RunResult(MoneyEarned, AvailableFrogValue, QuotaPercent, Quota, timedOut,
            players.AsReadOnly(), newSpecies.AsReadOnly(), frogsCaught, DepositTimeEarned,
            Mathf.CeilToInt(remainingTime), availableToads, timesCaught);
        return Result;
    }

    internal bool TryBank(bool timedOut)
    {
        if (banked) return false;
        Complete(timedOut);
        banked = true;
        return true;
    }
}

[Serializable]
public struct DepositedFrog
{
    public string varietyId;
    public FrogSize size;
    public bool hubArrivalPending;
}
