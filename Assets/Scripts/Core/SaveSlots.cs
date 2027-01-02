using System;
using System.Collections.Generic;
using UnityEngine;

internal static class SaveSlots
{
    internal const int Count = 3;
    private const string CatalogKey = "saves.v1";
    private const string LegacySavedKey = "saves.legacyCheckpoint";
    private const string LegacyDucksKey = "saves.legacyDucks";

    [Serializable]
    internal sealed class Slot
    {
        public int number;
        public long lastSavedUtc;
        public long lastOpenedUtc;
        public GameData progress;

        internal long LastUsedUtc => lastOpenedUtc != 0 ? lastOpenedUtc : lastSavedUtc;
    }

    [Serializable]
    private sealed class Catalog
    {
        public List<Slot> slots = new();
    }

    private static Catalog catalog;
    private static Slot active;
    private static DuckCollection legacyDucks;
    private static Catalog Saves => catalog ??= PlayerPrefs.HasKey(CatalogKey)
        ? JsonUtility.FromJson<Catalog>(PlayerPrefs.GetString(CatalogKey)) ?? new Catalog()
        : new Catalog();
    internal static GameData Progress => active?.progress;
    internal static DuckCollection Ducks => Progress is GameData progress
        ? (progress.ducks ??= new DuckCollection())
        : (legacyDucks ??= JsonUtility.FromJson<DuckCollection>(PlayerPrefs.GetString(LegacyDucksKey, "{}"))
            ?? new DuckCollection());

    internal static void SaveDucks()
    {
        if (Progress == null) PlayerPrefs.SetString(LegacyDucksKey, JsonUtility.ToJson(Ducks));
        Checkpoint();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        active = null;
        catalog = null;
        legacyDucks = null;
    }

    internal static Slot Get(int number) => Saves.slots.Find(slot => slot.number == number);

    internal static Slot MostRecent() => Saves.slots.Count > 0 ? Saves.slots[0] : null;

    internal static int FirstFree()
    {
        for (int number = 1; number <= Count; number++)
            if (Get(number) == null) return number;
        return 0;
    }

    internal static void Open(int number)
    {
        active = Get(number);
        if (active == null)
            active = new Slot { number = number, progress = NewProgress(), lastSavedUtc = DateTime.UtcNow.Ticks };
        else Saves.slots.Remove(active);
        active.lastOpenedUtc = DateTime.UtcNow.Ticks;
        Saves.slots.Insert(0, active);
        Write();
    }

    internal static void Delete(int number)
    {
        var slot = Get(number);
        if (slot == null || slot == active) return;
        Saves.slots.Remove(slot);
        Write();
    }

    internal static void Close() => active = null;

    internal static void Checkpoint()
    {
        if (active != null)
        {
            active.lastSavedUtc = DateTime.UtcNow.Ticks;
            Write();
        }
        else
        {
            // Opening Hub directly in the editor still uses the original progress.
            PlayerPrefs.SetInt(LegacySavedKey, 1);
            PlayerPrefs.Save();
        }
    }

    internal static void ImportLegacy(FrogData[] varieties, PlayerCharacter playerTemplate)
    {
        if (PlayerPrefs.HasKey(CatalogKey)) return;
        var progress = NewProgress();
        progress.money = GameSession.BankedMoney;
        progress.ducks = JsonUtility.FromJson<DuckCollection>(JsonUtility.ToJson(Ducks));
        bool hasLegacy = PlayerPrefs.HasKey(GameSession.BankedMoneyKey) || PlayerPrefs.HasKey(LegacySavedKey) ||
            CharacterData.HasLegacyProfiles;
        foreach (var variety in varieties)
        {
            if (variety == null || string.IsNullOrEmpty(variety.id)) continue;
            if (GameSession.HasCollectedFrog(variety, FrogSize.Small))
                progress.discoveredFrogs.Add(new DepositedFrog { varietyId = variety.id, size = FrogSize.Small,
                    hubArrivalPending = GameSession.HasPendingFrogArrival(variety, FrogSize.Small) });
            if (GameSession.HasCollectedFrog(variety, FrogSize.Large))
                progress.discoveredFrogs.Add(new DepositedFrog { varietyId = variety.id, size = FrogSize.Large,
                    hubArrivalPending = GameSession.HasPendingFrogArrival(variety, FrogSize.Large) });
        }
        if (playerTemplate != null) playerTemplate.ReadLegacyOutfits(progress.unlockedOutfitIds);
        hasLegacy |= progress.unlockedOutfitIds.Count > 0 || progress.discoveredFrogs.Count > 0;
        if (hasLegacy)
        {
            progress.characters[0] = CharacterData.Load(CharacterId.Nina);
            progress.characters[1] = CharacterData.Load(CharacterId.Jeremiah);
            for (int i = 1; i <= CharacterData.CustomCount; i++) progress.characters.Add(CharacterData.LoadCustom(i));
            Saves.slots.Add(new Slot { number = 1, progress = progress, lastSavedUtc = DateTime.UtcNow.Ticks });
        }
        Write();
    }

    private static GameData NewProgress()
    {
        var progress = new GameData();
        progress.characters.Add(CharacterData.DefaultProfile(CharacterId.Nina));
        progress.characters.Add(CharacterData.DefaultProfile(CharacterId.Jeremiah));
        return progress;
    }

    private static void Write()
    {
        PlayerPrefs.SetString(CatalogKey, JsonUtility.ToJson(Saves));
        PlayerPrefs.Save();
    }
}
