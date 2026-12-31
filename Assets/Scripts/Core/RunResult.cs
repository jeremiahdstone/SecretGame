using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class PlayerRunStats
{
    private readonly int[] rarities = new int[4];
    public int PlayerIndex { get; }
    public int Detections { get; private set; }
    public int Tackles { get; private set; }
    public long Seconds { get; private set; }
    public int Toads { get; private set; }
    public long Coins { get; private set; }
    internal int OwnerId { get; private set; }
    internal Sprite Head { get; private set; }
    internal CharacterData Profile { get; private set; }

    internal void Remember(PlayerInput input)
    {
        OwnerId = input.GetInstanceID();
        if (!input.TryGetComponent<PlayerCharacter>(out var character)) return;
        Head = character.MapIcon;
        Profile = character.Data;
    }

    internal PlayerRunStats(int index) => PlayerIndex = index;
    internal void RecordDetection() => Detections++;
    internal void RecordTackle() => Tackles++;
    public int Count(FrogRarity rarity) => rarities[(int)rarity];

    internal void Deposit(FrogRarity rarity, int seconds, int coins)
    {
        rarities[(int)rarity]++;
        Toads++;
        Seconds += seconds;
        Coins += coins;
    }
}

/// <summary>The completed outing, in original player-slot order.</summary>
public sealed class RunResult
{
    public enum Modifier { Quota, Undetected, NoTackles, AllFrogs, Timeout }
    public IReadOnlyDictionary<Modifier, int> Adjustments { get; }
    public const int SuccessBonusPercent = 10;
    public const int FailurePenaltyPercent = 25;

    public int MoneyEarned { get; }
    public int AvailableFrogValue { get; }
    public int QuotaPercent { get; }
    public int Quota { get; }
    public bool HasQuota => Quota > 0;
    public bool QuotaMet => !HasQuota || MoneyEarned >= Quota;
    public bool TimedOut { get; }
    public int QuotaBonusPercent { get; }
    public int QuotaPenaltyPercent { get; }
    public int TimePenaltyPercent { get; }
    public int PayoutPercent { get; }
    public int FinalEarnings { get; }
    public IReadOnlyList<PlayerRunStats> Players { get; }
    public IReadOnlyList<string> NewSpecies { get; }
    public int TotalToads { get; }
    public int SecondsLeft { get; }
    public long BonusSeconds { get; }

    public RunResult(int moneyEarned, int availableFrogValue, int quotaPercent, int quota, bool timedOut,
        IReadOnlyList<PlayerRunStats> players = null, IReadOnlyList<string> newSpecies = null,
        int totalToads = 0, long bonusSeconds = 0, int secondsLeft = 0,
        int availableToads = 0, int tackles = 0)
    {
        MoneyEarned = Math.Max(0, moneyEarned);
        AvailableFrogValue = Math.Max(0, availableFrogValue);
        QuotaPercent = Math.Clamp(quotaPercent, 0, 100);
        Quota = Math.Max(0, quota);
        TimedOut = timedOut;
        Players = players ?? Array.Empty<PlayerRunStats>();
        NewSpecies = newSpecies ?? Array.Empty<string>();
        TotalToads = totalToads;
        SecondsLeft = timedOut ? 0 : Math.Max(0, secondsLeft);
        BonusSeconds = bonusSeconds;
        QuotaBonusPercent = HasQuota && QuotaMet ? SuccessBonusPercent : 0;
        QuotaPenaltyPercent = HasQuota && !QuotaMet ? FailurePenaltyPercent : 0;
        TimePenaltyPercent = TimedOut ? FailurePenaltyPercent : 0;
        bool undetected = Players.Count > 0;
        bool noTackles = Players.Count > 0 && tackles == 0;
        foreach (var player in Players)
        {
            undetected &= player.Detections == 0;
            noTackles &= player.Tackles == 0;
        }

        // Difference successive whole-dollar payouts so displayed rows reconcile exactly.
        var amounts = new Dictionary<Modifier, int>();
        int percent = 100;
        int payout = MoneyEarned;
        void Apply(Modifier modifier, int change)
        {
            if (change == 0) return;
            percent += change;
            int next = (int)Math.Min(int.MaxValue, (long)MoneyEarned * percent / 100);
            amounts.Add(modifier, next - payout);
            payout = next;
        }
        Apply(Modifier.Quota, QuotaBonusPercent - QuotaPenaltyPercent);
        if (undetected) Apply(Modifier.Undetected, 25);
        if (noTackles) Apply(Modifier.NoTackles, 25);
        if (availableToads > 0 && totalToads == availableToads) Apply(Modifier.AllFrogs, 10);
        Apply(Modifier.Timeout, -TimePenaltyPercent);
        Adjustments = amounts;
        PayoutPercent = percent;
        FinalEarnings = payout;
    }

    public static int CalculateQuota(int totalFrogValue, int percent)
    {
        long target = (long)Math.Max(0, totalFrogValue) * Math.Clamp(percent, 0, 100) / 100;
        if (target < 20) return (int)target;

        // $5 for today's small totals, then $10/$50 and larger decimal increments
        // as frog prices grow. The target is always rounded down.
        long scale = 1;
        while (target >= 1000 * scale) scale *= 10;
        long band = target / scale;
        long increment = (band < 100 ? 5 : band < 500 ? 10 : 50) * scale;
        return (int)(target / increment * increment);
    }
}
