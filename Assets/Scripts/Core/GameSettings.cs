using System;
using UnityEngine;

/// <summary>Options for the next run. Defaults live on the hub's GameMenu component.</summary>
[Serializable]
public sealed class GameSettings
{
    public const int TimerStep = 30;
    public const int MaximumDuration = 3600;
    public const int MaximumTimeModifier = 60;
    public const int QuotaPercentStep = 5;

    [Range(TimerStep, MaximumDuration)] public int durationSeconds = 300;
    public LevelSize mapSize = LevelSize.Medium;
    public LevelPreset preset = LevelPreset.Riverbend;
    [Range(0, MaximumTimeModifier)] public int secondsPerFrog = 5;
    [Range(0, MaximumTimeModifier)] public int tackleTimePenalty = 5;
    [Range(0, 100), Tooltip("Share of the level's frog value required. Zero disables the quota and its bonus/penalty.")]
    public int quotaPercent = 75;
    public bool waypointsEnabled = true;

    public GameSettings Copy()
    {
        var copy = (GameSettings)MemberwiseClone();
        copy.Validate();
        return copy;
    }

    public void Validate()
    {
        durationSeconds = Mathf.Clamp(Mathf.RoundToInt((float)durationSeconds / TimerStep) * TimerStep,
            TimerStep, MaximumDuration);
        mapSize = (LevelSize)Mathf.Clamp((int)mapSize, 0, Enum.GetValues(typeof(LevelSize)).Length - 1);
        preset = (LevelPreset)Mathf.Clamp((int)preset, 0, Enum.GetValues(typeof(LevelPreset)).Length - 1);
        secondsPerFrog = Mathf.Clamp(secondsPerFrog, 0, MaximumTimeModifier);
        tackleTimePenalty = Mathf.Clamp(tackleTimePenalty, 0, MaximumTimeModifier);
        quotaPercent = Mathf.Clamp(quotaPercent, 0, 100);
    }
}
