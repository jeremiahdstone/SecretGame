using UnityEngine;

public sealed class DuckSuperspy : DuckAbility
{
    [SerializeField, Min(1f)] private float detectionTimeMultiplier = 1.5f;

    public override void Apply(RunData run) => run.EnemyDetectionTimeMultiplier *= detectionTimeMultiplier;
}
