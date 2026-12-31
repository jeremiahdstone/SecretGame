using UnityEngine;

public sealed class DuckToadPayout : DuckAbility
{
    [SerializeField, Min(1)] private int multiplier = 2;

    public override string ExclusiveGroup => "toad-payout";
    public override void Apply(RunData run) => run.ToadPayoutMultiplier = multiplier;
}
