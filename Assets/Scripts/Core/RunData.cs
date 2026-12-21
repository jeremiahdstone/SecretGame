using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class RunData
{
    public Material forestMaterial;
    public Material darkForestMaterial;

    public float remainingTime;

    public List<DepositedFrog> depositedFrogs = new();

    public int frogsCaught;
    public int timesCaught;
    public int timePickupsCollected;

    public RunData(float duration, Material forestMaterial, Material darkForestMaterial)
    {
        remainingTime = duration;
        this.forestMaterial = forestMaterial;
        this.darkForestMaterial = darkForestMaterial;
    }

    public void RecordDeposit(Frog frog)
    {
        frogsCaught++;
        if (frog != null && frog.Data != null && !string.IsNullOrEmpty(frog.Data.id))
            depositedFrogs.Add(new DepositedFrog { varietyId = frog.Data.id, size = frog.Size });
    }
}

[Serializable]
public struct DepositedFrog
{
    public string varietyId;
    public FrogSize size;
}
