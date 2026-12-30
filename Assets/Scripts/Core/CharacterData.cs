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
    public int hairColor;
    public int skinColor;

    public int profileNumber;
    private const string ProfileCountKey = "characters.custom.count";
    internal static int CustomCount => PlayerPrefs.GetInt(ProfileCountKey, 0);
    private string SaveKey => profileNumber > 0 ? $"characters.custom.{profileNumber}.outfit" :
        characterId == CharacterId.Nina ? "characters.nina.outfit" : "characters.jeremiah.outfit";

    internal static CharacterData NewProfile(CharacterId id) => new CharacterData
    {
        characterId = id, profileNumber = CustomCount + 1, equippedOutfitId = DefaultOutfitId(id),
        hairColor = CharacterAppearance.DefaultHair(id), skinColor = CharacterAppearance.DefaultSkin
    };

    internal void RegisterProfile()
    {
        PlayerPrefs.SetInt($"characters.custom.{profileNumber}.base", (int)characterId);
        PlayerPrefs.SetInt(ProfileCountKey, profileNumber);
        Save();
    }

    internal static CharacterData LoadCustom(int number) =>
        Load((CharacterId)PlayerPrefs.GetInt($"characters.custom.{number}.base"), number);

    internal static string DefaultOutfitId(CharacterId id) => id == CharacterId.Nina ? "nina-standard" : "jeremiah-standard";

    public static CharacterData Load(CharacterId id, int profileNumber = 0)
    {
        var data = new CharacterData { characterId = id, profileNumber = profileNumber };
        string defaultOutfit = DefaultOutfitId(id);
        string previousDefault = id == CharacterId.Nina ? "nina-test" : "jeremiah-test";
        string savedOutfit = PlayerPrefs.GetString(data.SaveKey, defaultOutfit);
        data.equippedOutfitId = savedOutfit == previousDefault ? defaultOutfit : savedOutfit;
        int defaultHair = CharacterAppearance.DefaultHair(id);
        data.hairColor = PlayerPrefs.GetInt(data.SaveKey + ".hairPreset", defaultHair);
        if (data.hairColor < 0 || data.hairColor >= CharacterAppearance.HairColors.Length) data.hairColor = defaultHair;
        data.skinColor = PlayerPrefs.GetInt(data.SaveKey + ".skinPreset", CharacterAppearance.DefaultSkin);
        if (data.skinColor < 0 || data.skinColor >= CharacterAppearance.SkinColors.Length)
            data.skinColor = CharacterAppearance.DefaultSkin;
        return data;
    }

    public void Save()
    {
        PlayerPrefs.SetString(SaveKey, equippedOutfitId ?? "");
        PlayerPrefs.SetInt(SaveKey + ".hairPreset", hairColor);
        PlayerPrefs.SetInt(SaveKey + ".skinPreset", skinColor);
        PlayerPrefs.Save();
    }
}
