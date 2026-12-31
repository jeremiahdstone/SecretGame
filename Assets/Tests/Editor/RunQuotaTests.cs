using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class RunQuotaTests
{
    [TestCase(0, 75, 0)]
    [TestCase(1, 75, 0)]
    [TestCase(20, 75, 15)]
    [TestCase(35, 75, 25)]
    [TestCase(40, 75, 30)]
    [TestCase(45, 75, 30)]
    [TestCase(1370, 75, 1000)]
    [TestCase(10000, 75, 7500)]
    [TestCase(10000, 0, 0)]
    public void QuotaRoundsDownSensiblyForSmallAndFuturePrices(int value, int percent, int expected) =>
        Assert.That(RunResult.CalculateQuota(value, percent), Is.EqualTo(expected));

    [TestCase(100, false, 10, 0, 0, 110)]
    [TestCase(100, true, 10, 0, 25, 85)]
    [TestCase(50, false, 0, 25, 0, 37)]
    [TestCase(50, true, 0, 25, 25, 25)]
    [TestCase(75, false, 10, 0, 0, 82)]
    [TestCase(0, true, 0, 25, 25, 0)]
    public void ModifiersUseOriginalEarningsAndRoundOnlyTheFinalPayout(int earned, bool timedOut,
        int bonus, int quotaPenalty, int timePenalty, int payout)
    {
        var result = new RunResult(earned, 100, 75, 75, timedOut);
        Assert.That(result.MoneyEarned, Is.EqualTo(earned));
        Assert.That(result.QuotaBonusPercent, Is.EqualTo(bonus));
        Assert.That(result.QuotaPenaltyPercent, Is.EqualTo(quotaPenalty));
        Assert.That(result.TimePenaltyPercent, Is.EqualTo(timePenalty));
        Assert.That(result.FinalEarnings, Is.EqualTo(payout));
    }

    [TestCase(false, false, 170)]
    [TestCase(true, false, 145)]
    [TestCase(false, true, 145)]
    [TestCase(true, true, 120)]
    public void RescueBonusesStackIndependentlyAndAmountsReconcile(bool detected, bool tackled, int percent)
    {
        var run = new RunData(60, null, null);
        var frog = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab").GetComponent<Frog>();
        run.InitializeQuota(frog.SellValue, 1);
        run.RecordDeposit(frog, 0);
        if (detected) run.RecordDetection(0);
        if (tackled) run.RecordTackle(0, 0);
        var result = run.Complete(false);
        Assert.That(result.PayoutPercent, Is.EqualTo(percent));
        Assert.That(result.Adjustments.ContainsKey(RunResult.Modifier.Undetected), Is.EqualTo(!detected));
        Assert.That(result.Adjustments.ContainsKey(RunResult.Modifier.NoTackles), Is.EqualTo(!tackled));
        Assert.That(result.Adjustments.ContainsKey(RunResult.Modifier.Timeout), Is.False);
        int total = result.MoneyEarned;
        foreach (int delta in result.Adjustments.Values) total += delta;
        Assert.That(total, Is.EqualTo(result.FinalEarnings));
    }

    [TestCase(false, 100)]
    [TestCase(true, 75)]
    public void DisabledOrEmptyQuotaHasNoQuotaBonusOrPenalty(bool timedOut, int payout)
    {
        var result = new RunResult(100, 0, 0, 0, timedOut);
        Assert.That(result.HasQuota, Is.False);
        Assert.That(result.QuotaBonusPercent, Is.Zero);
        Assert.That(result.QuotaPenaltyPercent, Is.Zero);
        Assert.That(result.FinalEarnings, Is.EqualTo(payout));
    }

    [Test]
    public void FinalPayoutAndQuotaCannotOverflowOrBecomeNegative()
    {
        var result = new RunResult(int.MaxValue, int.MaxValue, 75, 100, false);
        Assert.That(result.FinalEarnings, Is.EqualTo(int.MaxValue));
        Assert.That(RunResult.CalculateQuota(int.MaxValue, 100), Is.InRange(1, int.MaxValue));
        Assert.That(RunResult.CalculateQuota(-100, 75), Is.Zero);
        Assert.That(new RunResult(-100, 0, 0, 0, true).FinalEarnings, Is.Zero);
    }

    [Test]
    public void QuotaAndResultsStayFrozenAndCompletedRunsRejectFurtherDeposits()
    {
        var data = ScriptableObject.CreateInstance<FrogData>();
        var instance = new GameObject("Quota Test Frog", typeof(Frog));
        try
        {
            data.sellValue = 100;
            var frog = instance.GetComponent<Frog>();
            frog.Data = data;
            var frogSettings = new SerializedObject(frog);
            frogSettings.FindProperty("size").enumValueIndex = (int)FrogSize.Large;
            frogSettings.ApplyModifiedPropertiesWithoutUndo();
            var run = new RunData(300f, null, null);
            run.InitializeQuota(200);
            run.InitializeQuota(1000);
            Assert.That(run.AvailableFrogValue, Is.EqualTo(200));
            Assert.That(run.Quota, Is.EqualTo(150));
            run.RecordDeposit(frog);
            var result = run.Complete(true);
            data.sellValue = 1000;
            run.RecordDeposit(frog);
            run.RecordTackle(10);
            Assert.That(run.Complete(false), Is.SameAs(result));
            Assert.That(run.MoneyEarned, Is.EqualTo(100));
            Assert.That(run.frogsCaught, Is.EqualTo(1));
            Assert.That(run.timesCaught, Is.Zero);
            Assert.That(result.TimedOut, Is.True);
            Assert.That(result.FinalEarnings, Is.EqualTo(50));
        }
        finally
        {
            Object.DestroyImmediate(instance);
            Object.DestroyImmediate(data);
        }
    }
}
