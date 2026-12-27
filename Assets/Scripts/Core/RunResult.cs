using System;

/// <summary>A frozen payout breakdown retained for the future run-results popup.</summary>
public sealed class RunResult
{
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

    public RunResult(int moneyEarned, int availableFrogValue, int quotaPercent, int quota, bool timedOut)
    {
        MoneyEarned = Math.Max(0, moneyEarned);
        AvailableFrogValue = Math.Max(0, availableFrogValue);
        QuotaPercent = Math.Clamp(quotaPercent, 0, 100);
        Quota = Math.Max(0, quota);
        TimedOut = timedOut;
        QuotaBonusPercent = HasQuota && QuotaMet ? SuccessBonusPercent : 0;
        QuotaPenaltyPercent = HasQuota && !QuotaMet ? FailurePenaltyPercent : 0;
        TimePenaltyPercent = TimedOut ? FailurePenaltyPercent : 0;
        // All modifiers use the original deposit earnings. Missing both means -50%.
        // Round down only once, at the final whole-dollar payout.
        PayoutPercent = 100 + QuotaBonusPercent - QuotaPenaltyPercent - TimePenaltyPercent;
        FinalEarnings = (int)Math.Min(int.MaxValue, (long)MoneyEarned * PayoutPercent / 100);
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
