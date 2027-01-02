using UnityEngine;

internal sealed class ProgressCatalog : ScriptableObject
{
    [SerializeField] private FrogData[] frogs;
    [SerializeField] private PlayerCharacter playerTemplate;

    internal FrogData[] Frogs => frogs;
    internal PlayerCharacter PlayerTemplate => playerTemplate;
    internal static ProgressCatalog Load() => Resources.Load<ProgressCatalog>("ProgressCatalog");
}
