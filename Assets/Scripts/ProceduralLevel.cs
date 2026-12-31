using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.Serialization;
using Cell = System.ValueTuple<int, int>;

[DisallowMultipleComponent, RequireComponent(typeof(LevelLayout))]
public sealed class ProceduralLevel : MonoBehaviour
{
    public const string ScenePath = "Assets/Scenes/LevelLoader.unity";
    [Tooltip("Used for direct scene play. The hub sign supplies its own selection.")]
    [SerializeField] private LevelPreset preset;
    [SerializeField, Tooltip("Map size for direct play. The hub supplies its own size.")]
    private LevelSize mapSize = LevelSize.Medium;
    [SerializeField, Tooltip("Choose a random preset for the main menu backdrop.")]
    private bool randomPreset;
    [SerializeField] private bool randomSeed = true;
    [SerializeField] private int seed = 42;
    [FormerlySerializedAs("riverbend"), SerializeField] private RiverSettings generation;

    [Header("Tilemaps")]
    [SerializeField] private Tilemap ground, water, bridges, hedges, fences;
    [SerializeField] private TileBase grass, path, pond, horizontalBridge, verticalBridge, hedge, fence;
    [Header("Population")]
    [SerializeField] private GameObject mailbox, manhole;
    [SerializeField] private StealthEnemyAI guard;
    [SerializeField] private FrogWander smallFrog, largeFrog;
    [SerializeField] private FrogData[] species;
    [SerializeField] private GameObject[] trees;
    [SerializeField] private GameObject[] stumpsAndRocks;
    [SerializeField, Range(0f, 1f)] private float stumpAndRockChance = .075f;
    [SerializeField, Min(0f)] private float stumpAndRockSpacing = 6f;
    [Header("Sparse logs")]
    [SerializeField] private GameObject[] logs = Array.Empty<GameObject>();
    [SerializeField, Range(0f, 1f)] private float logChance = 0.003f;
    [SerializeField, Min(1f)] private float logSpacing = 14f;
    [SerializeField, Min(2f)] private float logClearingRadius = 2f;
    [Header("Hiding bushes")]
    [SerializeField] private GameObject bush;
    [SerializeField, Range(0f, 1f)] private float bushChance = 0.025f;
    [SerializeField, Min(1f)] private float bushSpacing = 7f;
    [Tooltip("Keep other forest props this far away so players have room to enter and leave.")]
    [SerializeField, Min(1f)] private float bushClearingRadius = 1.5f;

    private static (LevelPreset preset, LevelSize size)? nextLevel;
    private static readonly LevelPreset[] BackdropPresets = { LevelPreset.DenseForest, LevelPreset.Riverbend, LevelPreset.Islands };
    public static void SelectNextPreset(LevelPreset value, LevelSize size = LevelSize.Medium) =>
        nextLevel = (value, size);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSelection() => nextLevel = null;

    public LevelPreset Preset => preset;
    public LevelSize MapSize => mapSize;
    public int Seed => seed;
    public bool RoutesConnected { get; internal set; }
    private RiverLevelPlan plan;
    private readonly List<Vector2> checkpoints = new();
    internal IReadOnlyList<Vector2> Checkpoints => checkpoints;

    private Vector3Int Tile(Cell point)
    {
        var (x, y) = point;
        return plan.Transpose ? new Vector3Int(y, x, 0) : new Vector3Int(x, y, 0);
    }

    private Vector3 World(Cell point) => ground.GetCellCenterWorld(Tile(point));

    private void Awake()
    {
        if (randomPreset)
            preset = BackdropPresets[UnityEngine.Random.Range(0, BackdropPresets.Length)];
        else
        {
            if (nextLevel.HasValue) (preset, mapSize) = nextLevel.Value;
            ResetSelection();
        }
        if (randomSeed) seed = Guid.NewGuid().GetHashCode();
        var settings = generation;
        plan = new RiverLevelPlan(settings, seed, mapSize, preset);
        var random = new System.Random(seed ^ 0x7654321);
        var extent = Tile((plan.HalfWidth, plan.HalfLength));
        var bounds = new BoundsInt(-extent, extent * 2 + Vector3Int.one);
        var terrain = new TileBase[bounds.size.x * bounds.size.y];
        Array.Fill(terrain, grass);
        ground.SetTilesBlock(bounds, terrain);
        Paint(ground, plan.Paths, path);
        Paint(water, plan.Water, pond);
        ExtendWaterBorder(bounds);
        Paint(bridges, plan.Deck, plan.Transpose ? verticalBridge : horizontalBridge);
        Paint(bridges, plan.VerticalDeck, plan.Transpose ? horizontalBridge : verticalBridge);
        Paint(hedges, plan.Hedges, hedge);
        Paint(fences, plan.Fences, fence);

        var center = World((0, 0));
        Vector2 size = (Vector3)bounds.size;
        Vector2 start = World(plan.Spawn);
        GetComponent<LevelLayout>().SetGeneratedLayout(center, size,
            new[] { start - Vector2.right * .5f, start + Vector2.right * .5f,
                start + new Vector2(-.5f, 1f), start + new Vector2(.5f, 1f) });
        foreach (var point in plan.Checkpoints) checkpoints.Add(World(point));
        AddBorders(center, size);

        foreach (var point in plan.Mailboxes) Instantiate(mailbox, World(point), Quaternion.identity, transform);
        foreach (var point in plan.Manholes) Instantiate(manhole, World(point), Quaternion.identity, transform);
        foreach (var (point, tier, dimensions) in plan.Habitats)
        {
            var area = Marker($"{tier} Habitat", point, transform).gameObject.AddComponent<FrogWanderArea>();
            var clearing = Tile(dimensions);
            area.Configure(tier, species, new Vector2(clearing.x, clearing.y), random.Next(),
                smallFrog, largeFrog, settings.largeFrogChance);
        }
        foreach (var route in plan.Patrols)
        {
            var group = Marker("Patrol", route[0], transform);
            var points = Array.ConvertAll(route, p => Marker("Waypoint", p, group));
            Instantiate(guard, group.position, Quaternion.identity, group)
                .SetPatrol(points, .35f + (float)random.NextDouble() * 1.25f);
        }
        foreach (var (point, facing) in plan.Sentries)
        {
            var post = Marker("Sentry Post", point, transform);
            Instantiate(guard, post.position, Quaternion.identity, post)
                .SetGuard(World(facing) - World((0, 0)));
        }
        var bushPositions = SpawnBushes();
        if (trees.Length + stumpsAndRocks.Length + logs.Length > 0)
        {
            var forest = Marker("Forest", (0, 0), transform);
            var logPositions = SpawnLogs(bushPositions, forest);
            var scattered = new List<Vector3>();
            var scatterRandom = new System.Random(seed ^ 0x34152);
            bool CanScatter(Vector3 position)
            {
                if (scatterRandom.NextDouble() >= stumpAndRockChance) return false;
                foreach (var other in scattered)
                    if ((other - position).sqrMagnitude < stumpAndRockSpacing * stumpAndRockSpacing)
                        return false;
                scattered.Add(position);
                return true;
            }

            if (trees.Length + stumpsAndRocks.Length > 0)
            {
                foreach (var cell in plan.Props)
                {
                    // Keep the same tree rolls and offsets when thinning out smaller props.
                    int index = random.Next(trees.Length + stumpsAndRocks.Length);
                    // Keep trunks pixel-aligned without lining every rock up on the same grid.
                    var offset = new Vector3(random.Next(-1, 2), random.Next(-2, 3), 0) / 16f;
                    var position = World(cell) + offset;
                    if (bushPositions.Exists(point => (point - position).sqrMagnitude < bushClearingRadius * bushClearingRadius))
                        continue;
                    if (logPositions.Exists(point => (point - position).sqrMagnitude < logClearingRadius * logClearingRadius))
                        continue;
                    bool tree = index < trees.Length;
                    var prefab = tree ? trees[index] : stumpsAndRocks[index - trees.Length];
                    if (prefab == null || (!tree && !CanScatter(position))) continue;
                    Instantiate(prefab, position, Quaternion.identity, forest);
                }
            }
            ForestPaletteShadow.CacheScenery(forest, GetComponent<LevelLayout>().WorldBounds);
        }
        Debug.Log($"Generated {preset} ({mapSize}, {bounds.size.x} x {bounds.size.y}), seed {seed}", this);
    }

    internal bool IsDryGround(Vector2 position)
    {
        var tile = ground.WorldToCell(position);
        return ground.HasTile(tile) && !water.HasTile(tile);
    }

    private List<Vector3> SpawnLogs(List<Vector3> bushPositions, Transform forest)
    {
        var positions = new List<Vector3>();
        if (logs.Length == 0 || logChance <= 0f) return positions;
        // Separate rolls leave the terrain, population, and existing tree rolls unchanged.
        var random = new System.Random(seed ^ 0x10a571);
        int clearance = Mathf.CeilToInt(logClearingRadius);
        float bushDistance = bushClearingRadius + logClearingRadius;
        foreach (var cell in plan.Props)
        {
            if (random.NextDouble() >= logChance || !plan.HasPropClearing(cell, clearance)) continue;
            Vector3 position = World(cell);
            if (positions.Exists(other => (other - position).sqrMagnitude < logSpacing * logSpacing) ||
                bushPositions.Exists(other => (other - position).sqrMagnitude < bushDistance * bushDistance)) continue;
            var prefab = logs[random.Next(logs.Length)];
            if (prefab == null) continue;
            Instantiate(prefab, position, Quaternion.identity, forest);
            positions.Add(position);
        }
        return positions;
    }

    private List<Vector3> SpawnBushes()
    {
        var positions = new List<Vector3>();
        if (bush == null || bushChance <= 0f) return positions;
        // Independent rolls preserve the level's existing layout and population seed.
        var random = new System.Random(seed ^ 0x2b0519);
        Transform parent = null;
        foreach (var cell in plan.Props)
        {
            if (random.NextDouble() >= bushChance) continue;
            var (x, y) = cell;
            if (Mathf.Abs(x) >= plan.HalfWidth - 2 || Mathf.Abs(y) >= plan.HalfLength - 2) continue;
            bool nearPath = false;
            bool clear = true;
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                {
                    Cell neighbor = (x + dx, y + dy);
                    if (plan.Paths.Contains(neighbor)) nearPath = true;
                    if (Mathf.Abs(dx) <= 1 && Mathf.Abs(dy) <= 1 &&
                        (plan.Water.Contains(neighbor) || plan.Deck.Contains(neighbor) ||
                         plan.Hedges.Contains(neighbor) || plan.Fences.Contains(neighbor)))
                        clear = false;
                }
            if (!nearPath || !clear) continue;
            Vector3 position = World(cell);
            if (positions.Exists(other => (other - position).sqrMagnitude < bushSpacing * bushSpacing)) continue;
            // Keep animated shadows outside the static forest-shadow cache.
            if (parent == null) parent = Marker("Hiding Bushes", (0, 0), transform);
            Instantiate(bush, position, Quaternion.identity, parent);
            positions.Add(position);
        }
        return positions;
    }

    private Transform Marker(string label, Cell cell, Transform parent)
    {
        var marker = new GameObject(label).transform;
        marker.SetParent(parent, false);
        marker.position = World(cell);
        return marker;
    }

    private void Paint(Tilemap map, HashSet<Cell> cells, TileBase tile)
    {
        var positions = new Vector3Int[cells.Count];
        var tiles = new TileBase[cells.Count];
        int i = 0;
        foreach (var point in cells) positions[i++] = Tile(point);
        Array.Fill(tiles, tile);
        map.SetTiles(positions, tiles);
    }

    private void ExtendWaterBorder(BoundsInt bounds)
    {
        // Repeat the boundary water outside the playable area, including diagonal corner
        // neighbors, so RuleTiles don't draw a shoreline against the level boundary.
        void Extend(int x, int y)
        {
            var source = new Vector3Int(Mathf.Clamp(x, bounds.xMin, bounds.xMax - 1),
                Mathf.Clamp(y, bounds.yMin, bounds.yMax - 1), 0);
            var tile = water.GetTile(source);
            if (tile != null) water.SetTile(new Vector3Int(x, y, 0), tile);
        }
        for (int x = bounds.xMin - 1; x <= bounds.xMax; x++)
        {
            Extend(x, bounds.yMin - 1);
            Extend(x, bounds.yMax);
        }
        for (int y = bounds.yMin; y < bounds.yMax; y++)
        {
            Extend(bounds.xMin - 1, y);
            Extend(bounds.xMax, y);
        }
    }

    private void AddBorders(Vector2 center, Vector2 size)
    {
        var border = new GameObject("Map boundary");
        border.transform.SetParent(transform, false);
        border.transform.position = center;
        border.layer = fences.gameObject.layer;
        foreach (var axis in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
        {
            var wall = border.AddComponent<BoxCollider2D>();
            wall.size = axis.x == 0 ? new Vector2(size.x, 1) : new Vector2(1, size.y);
            wall.offset = Vector2.Scale(axis, size + Vector2.one) * .5f;
        }
    }
}
