using System.Collections.Generic;
using UnityEngine;

/// <summary>Wandering bounds shared by frogs; solid scenery may occupy part of the habitat.</summary>
[DisallowMultipleComponent]
public class FrogWanderArea : MonoBehaviour
{
    [SerializeField, Tooltip("Wandering bounds, which may include hedges, fences, and other solid props. Frogs spawn and hop around their colliders.")]
    private Vector2 size = new Vector2(14f, 8f);
    [SerializeField] private FrogRarity rarity;
    [SerializeField] private FrogData[] spawnPool = System.Array.Empty<FrogData>();
    [SerializeField] private FrogWander collectionFrogPrefab;
    [SerializeField] private FrogWander largeCollectionFrogPrefab;
    [Header("Generated population (leave prefabs empty for hand-placed frogs)")]
    [SerializeField] private FrogWander smallPopulationPrefab;
    [SerializeField] private FrogWander largePopulationPrefab;
    [SerializeField, Range(0f, 1f)] private float largeFrogChance = 0.25f;

    // Rows are habitat rarity and columns are frog rarity, from Common to Legendary.
    private static readonly int[,] SpawnWeights =
    {
        { 76, 19, 4, 1 },
        { 55, 30, 12, 3 },
        { 34, 33, 25, 8 },
        { 20, 25, 40, 15 }
    };

    public FrogRarity Rarity => rarity;
    public int PopulationValue { get; private set; }
    private int? spawnSeed;
    private readonly HashSet<(string Id, FrogSize Size)> collectedResidents = new();
    private static readonly List<FrogWanderArea> activeAreas = new List<FrogWanderArea>();
    internal static IReadOnlyList<FrogWanderArea> ActiveAreas => activeAreas;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetAreas() => activeAreas.Clear();

    private void OnEnable()
    {
        if (!activeAreas.Contains(this)) activeAreas.Add(this);
    }

    private void OnDisable() => activeAreas.Remove(this);

    internal void Configure(FrogRarity tier, FrogData[] pool, Vector2 dimensions, int seed,
        FrogWander smallPrefab, FrogWander largePrefab, float largeChance)
    {
        rarity = tier;
        spawnPool = pool;
        size = dimensions;
        spawnSeed = seed;
        smallPopulationPrefab = smallPrefab;
        largePopulationPrefab = largePrefab;
        largeFrogChance = largeChance;
    }

    public Bounds Bounds => new Bounds(transform.position, new Vector3(size.x, size.y, 1f));

    private void Start()
    {
        if (collectionFrogPrefab != null)
        {
            RefreshCollection();
            return;
        }

        if (!spawnSeed.HasValue)
        {
            PopulateHabitat();
            return;
        }
        var state = Random.state;
        try
        {
            Random.InitState(spawnSeed.Value);
            PopulateHabitat();
        }
        finally { Random.state = state; }
    }

    private void PopulateHabitat()
    {
        if (smallPopulationPrefab == null || largePopulationPrefab == null) Populate();
        else PopulateGenerated();
    }

    public readonly struct PopulationEntry
    {
        public FrogData Data { get; }
        public FrogSize Size { get; }
        public int Value => Frog.SellValueFor(Data, Size);
        internal PopulationEntry(FrogData data, FrogSize size) { Data = data; Size = size; }
    }

    public static (int Min, int Max) PopulationRange(FrogRarity tier) => tier switch
    {
        FrogRarity.Common => (3, 4),
        FrogRarity.Uncommon => (4, 5),
        FrogRarity.Rare => (5, 7),
        _ => (7, 8)
    };

    /// <summary>Roll a rarity-based count, guarantee its tier, then roll the remaining frogs.</summary>
    public static List<PopulationEntry> PlanPopulation(FrogRarity tier, FrogData[] pool,
        float largeChance, int seed)
    {
        var available = new List<FrogData>[4];
        for (int i = 0; i < available.Length; i++) available[i] = new List<FrogData>();
        foreach (var data in pool)
            if (data != null && !available[(int)data.rarity].Contains(data))
                available[(int)data.rarity].Add(data);
        if (available[(int)tier].Count == 0)
            throw new System.InvalidOperationException($"The {tier} habitat needs a {tier} frog in its spawn pool.");

        var random = new System.Random(seed);
        var range = PopulationRange(tier);
        int count = random.Next(range.Min, range.Max + 1);
        largeChance = Mathf.Clamp01(largeChance);
        int totalWeight = 0;
        for (int i = 0; i < available.Length; i++)
            if (available[i].Count > 0) totalWeight += SpawnWeights[(int)tier, i];

        var result = new List<PopulationEntry>(count);
        for (int i = 0; i < count; i++)
        {
            int frogTier = (int)tier;
            if (i > 0)
            {
                int roll = random.Next(totalWeight);
                for (int candidate = 0; candidate < available.Length; candidate++)
                {
                    if (available[candidate].Count == 0) continue;
                    roll -= SpawnWeights[(int)tier, candidate];
                    if (roll < 0) { frogTier = candidate; break; }
                }
            }
            var choices = available[frogTier];
            var data = choices[random.Next(choices.Count)];
            var size = random.NextDouble() < largeChance ? FrogSize.Large : FrogSize.Small;
            result.Add(new PopulationEntry(data, size));
        }
        return result;
    }

    private void PopulateGenerated()
    {
        var population = PlanPopulation(rarity, spawnPool, largeFrogChance,
            spawnSeed ?? Random.Range(0, int.MaxValue));
        // Generated habitats replace any preview frogs placed in the scene.
        foreach (var existing in new List<FrogWander>(FrogWander.ActiveFrogs))
            if (existing != null && existing.WanderArea == this)
            {
                existing.gameObject.SetActive(false);
                Destroy(existing.gameObject);
            }
        PopulationValue = 0;
        foreach (var entry in population)
        {
            var prefab = entry.Size == FrogSize.Large ? largePopulationPrefab : smallPopulationPrefab;
            var wanderer = Instantiate(prefab, Bounds.center, Quaternion.identity, transform);
            wanderer.WanderArea = this;
            wanderer.GetComponent<Frog>().Data = entry.Data;
            Physics2D.SyncTransforms();
            if (!RandomizePosition(wanderer))
            {
                wanderer.gameObject.SetActive(false);
                Destroy(wanderer.gameObject);
                Debug.LogError($"The {rarity} habitat has insufficient clear ground for its frogs.", this);
                break;
            }
            PopulationValue += entry.Value;
        }
    }

    private void Populate()
    {
        var available = new List<FrogData>[SpawnWeights.GetLength(1)];
        for (int i = 0; i < available.Length; i++)
            available[i] = new List<FrogData>();
        foreach (var data in spawnPool)
            if (data != null && !available[(int)data.rarity].Contains(data))
                available[(int)data.rarity].Add(data);

        int totalWeight = 0;
        for (int i = 0; i < available.Length; i++)
            if (available[i].Count > 0)
                totalWeight += SpawnWeights[(int)rarity, i];
        Physics2D.SyncTransforms();
        foreach (var wanderer in FrogWander.ActiveFrogs)
        {
            if (wanderer == null || wanderer.WanderArea != this || !wanderer.TryGetComponent<Frog>(out var frog))
                continue;

            if (totalWeight > 0)
                frog.Data = RollFrog(available, totalWeight);

            RandomizePosition(wanderer);
        }
    }

    internal void RefreshCollection()
    {
        if (collectionFrogPrefab == null) return;
        var hubAnimals = FindFirstObjectByType<HubDucks>();
        if (hubAnimals != null && hubAnimals.gameObject.scene != gameObject.scene) hubAnimals = null;
        var sizes = new[] { FrogSize.Small, FrogSize.Large };
        foreach (var data in spawnPool)
        {
            foreach (var size in sizes)
            {
                if (!GameSession.HasCollectedFrog(data, size) || !collectedResidents.Add((data.id, size))) continue;

                var prefab = size == FrogSize.Large ? largeCollectionFrogPrefab : collectionFrogPrefab;
                if (prefab == null)
                {
                    Debug.LogError($"The collection needs a {size} frog prefab to display {data.displayName}.", this);
                    continue;
                }
                var wanderer = Instantiate(prefab, Bounds.center, Quaternion.identity, transform);
                wanderer.WanderArea = this;
                var frog = wanderer.GetComponent<Frog>();
                frog.Data = data;
                Physics2D.SyncTransforms();
                if (RandomizePosition(wanderer) && hubAnimals != null)
                    hubAnimals.QueueFrogArrival(frog);
            }
        }
    }

    private bool RandomizePosition(FrogWander wanderer)
    {
        if (!CarryPlacement.TryFindSpawnPosition(wanderer.Carry, this, out var position)) return false;
        wanderer.GetComponent<Rigidbody2D>().position = position;
        wanderer.transform.position = new Vector3(position.x, position.y, wanderer.transform.position.z);
        Physics2D.SyncTransforms();
        return true;
    }

    private FrogData RollFrog(List<FrogData>[] available, int totalWeight)
    {
        int roll = Random.Range(0, totalWeight);
        for (int i = 0; i < available.Length; i++)
        {
            var tier = available[i];
            if (tier.Count == 0) continue;
            roll -= SpawnWeights[(int)rarity, i];
            if (roll < 0) return tier[Random.Range(0, tier.Count)];
        }
        return null;
    }

    public bool Contains(Vector2 position)
    {
        Bounds bounds = Bounds;
        return bounds.Contains(new Vector3(position.x, position.y, bounds.center.z));
    }

    public bool TryGetPlacementBounds(Vector2 frogExtents, float padding, out Bounds placementBounds)
    {
        Bounds bounds = Bounds;
        Vector2 inset = frogExtents + Vector2.one * padding;
        Vector2 available = (Vector2)bounds.size - inset * 2f;
        placementBounds = new Bounds(bounds.center, new Vector3(Mathf.Max(0f, available.x), Mathf.Max(0f, available.y), 1f));
        return available.x > 0f && available.y > 0f;
    }

    private void OnValidate()
    {
        size = Vector2.Max(size, Vector2.one);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.9f, 0.4f, 0.8f);
        Gizmos.DrawWireCube(Bounds.center, Bounds.size);
    }
}
