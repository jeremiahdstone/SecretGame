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
    public long DepositTimeEarned { get; private set; }
    public long TackleTimeLost { get; private set; }

    public RunData(float duration, Material forestMaterial, Material darkForestMaterial, int secondsPerFrog = 5)
    {
        remainingTime = duration;
        this.forestMaterial = forestMaterial;
        this.darkForestMaterial = darkForestMaterial;
        this.secondsPerFrog = Mathf.Max(0, secondsPerFrog);
    }

    public void RecordDeposit(Frog frog)
    {
        if (banked) return;
        frogsCaught++;
        if (frog == null) return;

        remainingTime += secondsPerFrog;
        DepositTimeEarned += secondsPerFrog;
        MoneyEarned += frog.SellValue;
        if (frog.Data != null && !string.IsNullOrEmpty(frog.Data.id))
            depositedFrogs.Add(new DepositedFrog { varietyId = frog.Data.id, size = frog.Size });
    }

    public void RecordTackle(int penaltySeconds)
    {
        if (banked) return;
        timesCaught++;
        int penalty = Mathf.Max(0, penaltySeconds);
        remainingTime = Mathf.Max(0f, remainingTime - penalty);
        TackleTimeLost += penalty;
    }

    internal bool TryBank()
    {
        if (banked) return false;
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
