using UnityEngine;

public sealed class DuckEvil : DuckAbility
{
    [SerializeField, Min(1f)] private float speedMultiplier = 1.25f;
    [SerializeField, Range(0.05f, 1f)] private float detectionTimeMultiplier = 0.75f;

    public override void Apply(RunData run)
    {
        run.EnemySpeedMultiplier *= speedMultiplier;
        run.EnemyDetectionTimeMultiplier *= detectionTimeMultiplier;
    }
}
