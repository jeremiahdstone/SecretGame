using System.Collections.Generic;
using UnityEngine;

/// <summary>An axis-aligned habitat shared by any number of wandering frogs.</summary>
[DisallowMultipleComponent]
public class FrogWanderArea : MonoBehaviour
{
    [SerializeField] private Vector2 size = new Vector2(14f, 8f);
    [SerializeField] private FrogRarity rarity;
    [SerializeField] private FrogData[] spawnPool = System.Array.Empty<FrogData>();
    [SerializeField] private FrogWander collectionFrogPrefab;
    [SerializeField] private FrogWander largeCollectionFrogPrefab;

    // Rows are habitat rarity and columns are frog rarity, from Common to Legendary.
    private static readonly int[,] SpawnWeights =
    {
        { 76, 19, 4, 1 },
        { 55, 30, 12, 3 },
        { 34, 33, 25, 8 },
        { 20, 25, 40, 15 }
    };

    public FrogRarity Rarity => rarity;
    private int? spawnSeed;
    private static readonly List<FrogWanderArea> activeAreas = new List<FrogWanderArea>();
    internal static IReadOnlyList<FrogWanderArea> ActiveAreas => activeAreas;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetAreas() => activeAreas.Clear();

    private void OnEnable()
    {
        if (!activeAreas.Contains(this)) activeAreas.Add(this);
    }

    private void OnDisable() => activeAreas.Remove(this);

    internal void Configure(FrogRarity tier, FrogData[] pool, Vector2 dimensions, int seed)
    {
        rarity = tier;
        spawnPool = pool;
        size = dimensions;
        spawnSeed = seed;
    }

    public Bounds Bounds => new Bounds(transform.position, new Vector3(size.x, size.y, 1f));

    private void Start()
    {
        if (collectionFrogPrefab != null)
        {
            SpawnCollectedFrogs();
            return;
        }

        if (!spawnSeed.HasValue)
        {
            Populate();
            return;
        }
        var state = Random.state;
        try
        {
            Random.InitState(spawnSeed.Value);
            Populate();
        }
        finally { Random.state = state; }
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

    private void SpawnCollectedFrogs()
    {
        var spawnedIds = new HashSet<string>();
        foreach (var data in spawnPool)
        {
            if (!GameSession.TryGetCollectedFrogSize(data, out var size) || !spawnedIds.Add(data.id)) continue;

            var prefab = size == FrogSize.Large && largeCollectionFrogPrefab != null
                ? largeCollectionFrogPrefab : collectionFrogPrefab;
            var wanderer = Instantiate(prefab, Bounds.center, Quaternion.identity, transform);
            wanderer.WanderArea = this;
            wanderer.GetComponent<Frog>().Data = data;
            Physics2D.SyncTransforms();
            RandomizePosition(wanderer);
        }
    }

    private void RandomizePosition(FrogWander wanderer)
    {
        if (!FrogPlacement.TryFindSpawnPosition(wanderer, this, out var position)) return;
        wanderer.GetComponent<Rigidbody2D>().position = position;
        wanderer.transform.position = new Vector3(position.x, position.y, wanderer.transform.position.z);
        Physics2D.SyncTransforms();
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
