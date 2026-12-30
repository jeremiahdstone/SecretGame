using UnityEngine;

[CreateAssetMenu(menuName = "Secret Game/Outfit Data")]
public sealed class OutfitData : ScriptableObject
{
    [Tooltip("Stable save ID. Keep it the same when renaming or regenerating an outfit.")]
    public string outfitId;
    public string displayName;
    [TextArea] public string description;
    [Min(0)] public int price = 500;
    public CharacterId character;

    [Header("Artwork and Animation")]
    public Texture2D sourceSheet;
    public AnimatorOverrideController controller;
    public Sprite preview;
    public Sprite right, back, left;
    public Sprite mapIcon;
    public Sprite podiumSprite;
    public float headAnchorOffset;
    [Tooltip("Optional replacement sprites for outfits that share another outfit's animation clips.")]
    public Sprite[] spriteFrames = System.Array.Empty<Sprite>();

    internal Sprite Facing(int direction) => (direction switch { 1 => right, 2 => back, 3 => left, _ => preview }) ?? preview;
}
