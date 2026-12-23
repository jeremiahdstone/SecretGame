using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
public sealed class PlayerCharacter : MonoBehaviour
{
    public CharacterData Data { get; private set; }

    public static Color Tint(CharacterId id) => id == CharacterId.Nina
        ? new Color32(255, 152, 209, 255)
        : new Color32(136, 226, 136, 255);

    internal void Assign(CharacterId id)
    {
        Data = CharacterData.Load(id);
        GetComponent<SpriteRenderer>().color = Tint(id);
        gameObject.name = id.ToString();
    }

    public void EquipOutfit(string outfitId)
    {
        Data.equippedOutfitId = outfitId;
        Data.Save();
    }
}
