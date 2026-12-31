using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class DuckCatalog : MonoBehaviour
{
    [SerializeField] private Duck[] ducks = Array.Empty<Duck>();

    public static DuckCatalog Load() => Resources.Load<DuckCatalog>("DuckCatalog");
    public IReadOnlyList<Duck> Ducks => ducks;

    internal Duck ChooseUndiscovered(System.Random random)
    {
        var undiscovered = new List<Duck>();
        foreach (var duck in ducks)
            if (duck != null && !string.IsNullOrEmpty(duck.Id) && !duck.Discovered)
                undiscovered.Add(duck);
        return undiscovered.Count == 0 ? null : undiscovered[random.Next(undiscovered.Count)];
    }

    internal static bool Discover(Duck duck)
    {
        if (duck == null || string.IsNullOrEmpty(duck.Id) || duck.Discovered) return false;
        SaveSlots.Ducks.GetOrAdd(duck.Id).discovered = true;
        SaveSlots.SaveDucks();
        return true;
    }

    public bool TryPurchase(string id)
    {
        var duck = Find(id);
        if (duck == null || !duck.Discovered || duck.Purchased || GameSession.BankedMoney < duck.Price)
            return false;
        int money = GameSession.BankedMoney - duck.Price;
        if (SaveSlots.Progress is GameData progress) progress.money = money;
        else PlayerPrefs.SetInt(GameSession.BankedMoneyKey, money);
        SaveSlots.Ducks.GetOrAdd(id).purchased = true;
        SaveSlots.SaveDucks();
        return true;
    }

    public bool TrySetEnabled(string id, bool enabled)
    {
        var duck = Find(id);
        if (duck == null || !duck.Purchased || duck.Ability == null) return false;

        string group = duck.Ability.ExclusiveGroup;
        if (enabled && !string.IsNullOrEmpty(group))
            foreach (var other in ducks)
                if (other != null && other != duck && other.Enabled && other.Ability?.ExclusiveGroup == group)
                    SaveSlots.Ducks.GetOrAdd(other.Id).enabled = false;
        SaveSlots.Ducks.GetOrAdd(id).enabled = enabled;
        SaveSlots.SaveDucks();
        return true;
    }

    internal void ApplyEnabledAbilities(RunData run)
    {
        var appliedIds = new HashSet<string>();
        var groups = new HashSet<string>();
        foreach (var duck in ducks)
        {
            if (duck == null || !duck.Enabled || duck.Ability == null || !appliedIds.Add(duck.Id)) continue;
            string group = duck.Ability.ExclusiveGroup;
            if (string.IsNullOrEmpty(group) || groups.Add(group))
                duck.Ability.Apply(run);
        }
    }

    private Duck Find(string id) => string.IsNullOrEmpty(id) ? null :
        Array.Find(ducks, duck => duck != null && duck.Id == id);
}

[Serializable]
internal sealed class DuckCollection
{
    [Serializable]
    internal sealed class Entry
    {
        public string id;
        public bool discovered;
        public bool purchased;
        public bool enabled;
    }

    [SerializeField] private List<Entry> entries = new();

    internal Entry Find(string id) => string.IsNullOrEmpty(id) ? null :
        entries?.Find(entry => entry != null && entry.id == id);

    internal Entry GetOrAdd(string id)
    {
        var entry = Find(id);
        if (entry != null) return entry;
        entry = new Entry { id = id };
        (entries ??= new List<Entry>()).Add(entry);
        return entry;
    }
}
