using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class RunData
{
    private readonly int secondsPerFrog;
    private bool banked;

    public Material forestMaterial;
    public Material darkForestMaterial;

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

    public RunData(float duration, Material forestMaterial, Material darkForestMaterial, int secondsPerFrog = 5,
        int quotaPercent = 75)
    {
        remainingTime = duration;
        this.forestMaterial = forestMaterial;
        this.darkForestMaterial = darkForestMaterial;
        this.secondsPerFrog = Mathf.Max(0, secondsPerFrog);
        QuotaPercent = Mathf.Clamp(quotaPercent, 0, 100);
    }

    /// <summary>Called once after the level's habitats have assigned their frog species.</summary>
    public void InitializeQuota(int totalFrogValue)
    {
        if (QuotaInitialized || Result != null) return;
        AvailableFrogValue = Mathf.Max(0, totalFrogValue);
        Quota = RunResult.CalculateQuota(AvailableFrogValue, QuotaPercent);
        QuotaInitialized = true;
    }

    public void RecordDeposit(Frog frog)
    {
        if (Result != null) return;
        frogsCaught++;
        if (frog == null) return;

        remainingTime += secondsPerFrog;
        DepositTimeEarned += secondsPerFrog;
        MoneyEarned = (int)Math.Min(int.MaxValue, (long)MoneyEarned + frog.SellValue);
        if (frog.Data != null && !string.IsNullOrEmpty(frog.Data.id))
            depositedFrogs.Add(new DepositedFrog { varietyId = frog.Data.id, size = frog.Size });
    }

    public void RecordTackle(int penaltySeconds)
    {
        if (Result != null) return;
        timesCaught++;
        int penalty = Mathf.Max(0, penaltySeconds);
        remainingTime = Mathf.Max(0f, remainingTime - penalty);
        TackleTimeLost += penalty;
    }

    public RunResult Complete(bool timedOut)
    {
        Result ??= new RunResult(MoneyEarned, AvailableFrogValue, QuotaPercent, Quota, timedOut);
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
}
