using UnityEngine;

public sealed class DuckToadPayout : DuckAbility
{
    [SerializeField, Min(1)] private int multiplier = 2;

    public override void Apply(RunData run) =>
        run.ToadPayoutMultiplier = (int)System.Math.Min(int.MaxValue, (long)run.ToadPayoutMultiplier * multiplier);
}
