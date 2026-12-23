using System;
using UnityEngine;

public enum CharacterId
{
    Nina = 0,
    Jeremiah = 1
}

[Serializable]
public class CharacterData
{
    public CharacterId characterId;
    public string equippedOutfitId;

    private string SaveKey => characterId == CharacterId.Nina ? "characters.nina.outfit" : "characters.jeremiah.outfit";

    internal static string DefaultOutfitId(CharacterId id) => id == CharacterId.Nina ? "nina-test" : "jeremiah-test";

    public static CharacterData Load(CharacterId id)
    {
        var data = new CharacterData { characterId = id };
        data.equippedOutfitId = PlayerPrefs.GetString(data.SaveKey, DefaultOutfitId(id));
        return data;
    }

    public void Save()
    {
        PlayerPrefs.SetString(SaveKey, equippedOutfitId ?? "");
        PlayerPrefs.Save();
    }
}
