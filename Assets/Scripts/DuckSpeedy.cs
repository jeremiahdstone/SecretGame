public sealed class DuckSpeedy : DuckAbility
{
    public override void Apply(RunData run) => run.IgnoreToadCarrySlowdown = true;
}
