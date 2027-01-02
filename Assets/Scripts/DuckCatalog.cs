using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class DuckCatalog : MonoBehaviour
{
    [SerializeField] private GameObject[] duckPrefabs = Array.Empty<GameObject>();
    [SerializeField] private DuckVisual[] visuals;
    private Duck[] ducks;
    internal static event Action DiscoveriesChanged;
    internal static event Action ProgressOverridden;

    public static DuckCatalog Load() => Resources.Load<DuckCatalog>("DuckCatalog");
    private Duck[] Definitions => ducks ??= Array.ConvertAll(duckPrefabs, prefab =>
        prefab != null ? prefab.GetComponent<Duck>() : null);
    public IReadOnlyList<Duck> Ducks => Definitions;
    private void OnValidate() => ducks = null;
    internal DuckVisual VisualFor(DuckAppearance appearance) => visuals[(int)appearance];
    internal bool HasUnviewed => Array.Exists(Definitions, duck => duck != null && duck.DiscoveryUnviewed);

    internal DuckSeason EquippedSeason => Array.Find(Definitions,
        duck => duck != null && duck.Enabled && duck.Ability is DuckSeason)?.Ability as DuckSeason;

    internal Duck ChooseUndiscovered(System.Random random)
    {
        var undiscovered = new List<Duck>();
        foreach (var duck in Definitions)
            if (duck != null && !string.IsNullOrEmpty(duck.Id) && !duck.Discovered)
                undiscovered.Add(duck);
        return undiscovered.Count == 0 ? null : undiscovered[random.Next(undiscovered.Count)];
    }

    internal static bool Discover(Duck duck)
    {
        if (duck == null || string.IsNullOrEmpty(duck.Id) || duck.Discovered) return false;
        var entry = SaveSlots.Ducks.GetOrAdd(duck.Id);
        entry.discovered = true;
        entry.discoveryUnviewed = true;
        SaveSlots.SaveDucks();
        DiscoveriesChanged?.Invoke();
        return true;
    }

    internal static void MarkViewed(Duck duck)
    {
        if (!duck.DiscoveryUnviewed) return;
        SaveSlots.Ducks.Find(duck.Id).discoveryUnviewed = false;
        SaveSlots.SaveDucks();
        DiscoveriesChanged?.Invoke();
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
            foreach (var other in Definitions)
                if (other != null && other != duck && other.Enabled && other.Ability?.ExclusiveGroup == group)
                    SaveSlots.Ducks.GetOrAdd(other.Id).enabled = false;
        SaveSlots.Ducks.GetOrAdd(id).enabled = enabled;
        SaveSlots.SaveDucks();
        var session = GameSession.instance;
        if (session != null && (session.CurrentRun != null || duck.Ability is DuckSeason))
            session.RefreshDuckEquipment(this);
        return true;
    }

    internal int OverrideOwnership(IEnumerable<Duck> targets, bool purchased)
    {
        int changed = 0;
        bool equipmentChanged = false;
        foreach (var duck in targets)
        {
            var entry = SaveSlots.Ducks.Find(duck.Id);
            if (purchased)
            {
                if (duck.Discovered && duck.Purchased) continue;
                entry ??= SaveSlots.Ducks.GetOrAdd(duck.Id);
                if (!entry.discovered) entry.discoveryUnviewed = true;
                entry.discovered = entry.purchased = true;
            }
            else
            {
                if (entry == null || !(entry.discovered || entry.purchased || entry.enabled || entry.discoveryUnviewed))
                    continue;
                equipmentChanged |= duck.Enabled;
                entry.discovered = entry.purchased = entry.enabled = entry.discoveryUnviewed = false;
            }
            changed++;
        }
        if (changed > 0)
        {
            SaveSlots.SaveDucks();
            DiscoveriesChanged?.Invoke();
            RefreshOverriddenProgress(equipmentChanged);
        }
        return changed;
    }

    internal void RefreshOverriddenProgress(bool equipmentChanged)
    {
        if (equipmentChanged) GameSession.instance?.RefreshDuckEquipment(this);
        ProgressOverridden?.Invoke();
    }

    internal void ApplyEnabledAbilities(RunData run)
    {
        var appliedIds = new HashSet<string>();
        var groups = new HashSet<string>();
        foreach (var duck in Definitions)
        {
            if (duck == null || !duck.Enabled || duck.Ability == null || !appliedIds.Add(duck.Id)) continue;
            string group = duck.Ability.ExclusiveGroup;
            if (string.IsNullOrEmpty(group) || groups.Add(group))
                duck.Ability.Apply(run);
        }
    }

    private Duck Find(string id) => string.IsNullOrEmpty(id) ? null :
        Array.Find(Definitions, duck => duck != null && duck.Id == id);
}

[Serializable]
internal sealed class DuckVisual
{
    [SerializeField] private RuntimeAnimatorController controller;
    [SerializeField] private AnimationClip walk;
    [SerializeField] private Sprite[] frames;

    internal RuntimeAnimatorController Controller => controller;
    internal Sprite Icon => frames[0];
    internal Sprite WalkFrame(float elapsed) =>
        frames[Mathf.FloorToInt(elapsed * walk.frameRate) % frames.Length];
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
        public bool discoveryUnviewed;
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
