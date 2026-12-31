using UnityEngine;

public abstract class DuckAbility : MonoBehaviour
{
    public virtual string ExclusiveGroup => null;
    public abstract void Apply(RunData run);
}
