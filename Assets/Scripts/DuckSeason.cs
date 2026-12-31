using UnityEngine;

public sealed class DuckSeason : DuckAbility
{
    [SerializeField] private Material forest;
    [SerializeField] private Material darkForest;

    public override string ExclusiveGroup => "season";

    public override void Apply(RunData run)
    {
        if (forest != null) run.forestMaterial = forest;
        if (darkForest != null) run.darkForestMaterial = darkForest;
    }
}
