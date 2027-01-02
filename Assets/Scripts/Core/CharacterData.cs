using System;
using System.Collections.Generic;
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
    internal static int CustomCount => SaveSlots.Progress is GameData progress
        ? progress.characters.Count - 2 : PlayerPrefs.GetInt(ProfileCountKey, 0);
    internal static bool HasLegacyProfiles => PlayerPrefs.HasKey(ProfileCountKey) ||
        PlayerPrefs.HasKey("characters.nina.outfit") || PlayerPrefs.HasKey("characters.jeremiah.outfit");
    private string SaveKey => profileNumber > 0 ? $"characters.custom.{profileNumber}.outfit" :
        characterId == CharacterId.Nina ? "characters.nina.outfit" : "characters.jeremiah.outfit";

    internal static CharacterData DefaultProfile(CharacterId id, int number = 0) => new CharacterData
    {
        characterId = id, profileNumber = number, equippedOutfitId = DefaultOutfitId(id),
        hairColor = CharacterAppearance.DefaultHair(id), skinColor = CharacterAppearance.DefaultSkin
    };

    internal static CharacterData NewProfile(CharacterId id) => DefaultProfile(id, CustomCount + 1);

    internal void RegisterProfile()
    {
        if (SaveSlots.Progress == null)
        {
            PlayerPrefs.SetInt($"characters.custom.{profileNumber}.base", (int)characterId);
            PlayerPrefs.SetInt(ProfileCountKey, profileNumber);
        }
        Save();
    }

    internal static CharacterData LoadCustom(int number) =>
        SaveSlots.Progress != null ? Load(CharacterId.Nina, number) :
            Load((CharacterId)PlayerPrefs.GetInt($"characters.custom.{number}.base"), number);

    internal static string DefaultOutfitId(CharacterId id) => id == CharacterId.Nina ? "nina-standard" : "jeremiah-standard";

    internal static void UnequipLockedOutfits(HashSet<string> locked)
    {
        if (SaveSlots.Progress is GameData progress)
        {
            foreach (var profile in progress.characters)
                if (locked.Contains(profile.equippedOutfitId))
                    profile.equippedOutfitId = DefaultOutfitId(profile.characterId);
            return;
        }

        ResetLegacyOutfit(Load(CharacterId.Nina));
        ResetLegacyOutfit(Load(CharacterId.Jeremiah));
        for (int i = 1; i <= CustomCount; i++) ResetLegacyOutfit(LoadCustom(i));

        void ResetLegacyOutfit(CharacterData profile)
        {
            if (locked.Contains(profile.equippedOutfitId))
                PlayerPrefs.SetString(profile.SaveKey, DefaultOutfitId(profile.characterId));
        }
    }

    public static CharacterData Load(CharacterId id, int profileNumber = 0)
    {
        if (SaveSlots.Progress is GameData progress)
        {
            var saved = progress.characters.Find(character => character.profileNumber == profileNumber &&
                (profileNumber > 0 || character.characterId == id));
            return saved != null ? (CharacterData)saved.MemberwiseClone() : DefaultProfile(id, profileNumber);
        }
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
        if (SaveSlots.Progress is GameData progress)
        {
            int index = progress.characters.FindIndex(character => character.profileNumber == profileNumber &&
                (profileNumber > 0 || character.characterId == characterId));
            var snapshot = (CharacterData)MemberwiseClone();
            if (index >= 0) progress.characters[index] = snapshot;
            else progress.characters.Add(snapshot);
            SaveSlots.Checkpoint();
            return;
        }
        PlayerPrefs.SetString(SaveKey, equippedOutfitId ?? "");
        PlayerPrefs.SetInt(SaveKey + ".hairPreset", hairColor);
        PlayerPrefs.SetInt(SaveKey + ".skinPreset", skinColor);
        PlayerPrefs.Save();
    }
}
