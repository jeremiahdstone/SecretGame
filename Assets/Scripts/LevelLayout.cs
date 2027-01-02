using System;
using System.Collections.Generic;
using Pathfinding;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Readies a level's painted geometry, navigation, and authored player spawns.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(AstarPath))]
public sealed class LevelLayout : MonoBehaviour
{
    [SerializeField] private Vector2 center;
    [SerializeField] private Vector2 size = new Vector2(20f, 12f);
    [SerializeField] private Vector2[] playerSpawns = Array.Empty<Vector2>();
    [SerializeField] private bool spawnDuck;

    public Bounds WorldBounds => new Bounds(center, new Vector3(size.x, size.y, 1f));
    internal IReadOnlyList<Vector2> PlayerSpawns => playerSpawns;
    private bool prepared;

    internal void SetGeneratedLayout(Vector2 origin, Vector2 dimensions, Vector2[] spawns)
    {
        center = origin;
        size = dimensions;
        playerSpawns = spawns;
    }

    internal bool Prepare(GameObject playerPrefab, int playerLimit, Transform[] spawnOverrides = null)
    {
        if (prepared) return true;
        var navigation = GetComponent<AstarPath>();
        var grid = FindStealthGrid(navigation);
        if (grid == null || size.x <= 0f || size.y <= 0f || playerLimit <= 0 || playerPrefab == null ||
            !playerPrefab.TryGetComponent<CapsuleCollider2D>(out var capsule))
        {
            Debug.LogError("Level layout needs positive bounds, a stealth grid, a player capsule, and a spawn for each player.", this);
            return false;
        }

        var positions = new Vector2[playerLimit];
        for (int i = 0; i < positions.Length; i++)
        {
            if (spawnOverrides != null && i < spawnOverrides.Length && spawnOverrides[i] != null)
                positions[i] = spawnOverrides[i].position;
            else if (i < playerSpawns.Length)
                positions[i] = playerSpawns[i];
            else
            {
                Debug.LogError($"Missing player spawn {i + 1}.", this);
                return false;
            }
        }

        PrepareColliders();
        if (!ValidateSpawns(capsule, positions)) return false;

        float nodeSize = StealthNavigationClearance.NodeSize;
        ScanNavigation(navigation, grid);
        var constraint = NNConstraint.Default;
        constraint.graphMask = GraphMask.FromGraph(grid);
        var firstSpawn = navigation.GetNearest(positions[0], constraint);
        for (int i = 0; i < playerLimit; i++)
        {
            var nearest = navigation.GetNearest(positions[i], constraint);
            if (nearest.node != null && firstSpawn.node != null &&
                Vector2.Distance(nearest.position, positions[i]) <= nodeSize * 1.5f &&
                PathUtilities.IsPathPossible(firstSpawn.node, nearest.node))
                continue;

            Debug.LogError($"Player spawn {i + 1} has no nearby path to the starting area.", this);
            return false;
        }
        if (TryGetComponent<ProceduralLevel>(out var level))
        {
            level.RoutesConnected = true;
            foreach (var position in level.Checkpoints)
            {
                var nearest = navigation.GetNearest(position, constraint);
                if (nearest.node == null || Vector2.Distance(nearest.position, position) > .6f ||
                    !PathUtilities.IsPathPossible(firstSpawn.node, nearest.node))
                {
                    level.RoutesConnected = false;
                    Debug.LogWarning($"Unreachable route at {position} in {level.Preset}, seed {level.Seed}.", this);
                    break;
                }
            }
        }
        if (spawnDuck) SpawnDuck(grid, firstSpawn.node, level);
        prepared = true;
        if (TryGetComponent<HubDucks>(out var hubDucks)) hubDucks.Initialize(grid, firstSpawn.node);
        return true;
    }

    private void SpawnDuck(GridGraph grid, GraphNode playerSpawn, ProceduralLevel level)
    {
        var random = new System.Random(level != null ? level.Seed ^ 0x5d2ca7 : Guid.NewGuid().GetHashCode());
        var duck = DuckCatalog.Load()?.ChooseUndiscovered(random);
        if (duck == null) return;
        if (TryFindDuckPosition(grid, playerSpawn, duck, random, level != null ? level.IsDryGround : null, out var position))
        {
            Instantiate(duck, position, Quaternion.identity, transform);
            Physics2D.SyncTransforms();
        }
        else Debug.LogError($"No accessible duck spawn in {gameObject.scene.name}.", this);
    }

    internal static bool TryFindDuckPosition(GridGraph grid, GraphNode playerSpawn, Duck duck,
        System.Random random, Predicate<Vector2> dryGround, out Vector2 result)
    {
        // Use the player's connected navigation area after bridge and scenery colliders are ready.
        var candidates = new List<Vector2>();
        grid.GetNodes(node =>
        {
            if (!node.Walkable || node.Area != playerSpawn.Area) return;
            Vector2 position = (Vector3)node.position;
            if (dryGround == null || dryGround(position)) candidates.Add(position);
        });

        var collider = duck.GetComponent<CircleCollider2D>();
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(duck.GetComponent<Carryable>().BlockingLayers);
        var overlaps = new List<Collider2D>();
        while (candidates.Count > 0)
        {
            int index = random.Next(candidates.Count);
            Vector2 position = candidates[index];
            candidates[index] = candidates[candidates.Count - 1];
            candidates.RemoveAt(candidates.Count - 1);
            if (Physics2D.OverlapCircle(position + collider.offset, collider.radius + 0.03f, filter, overlaps) != 0)
                continue;

            result = position;
            return true;
        }
        result = default;
        return false;
    }

    internal void PrepareBackdropNavigation()
    {
        var navigation = GetComponent<AstarPath>();
        var grid = FindStealthGrid(navigation);
        if (grid == null || size.x <= 0f || size.y <= 0f)
        {
            Debug.LogError("The main menu backdrop needs positive bounds and a stealth grid.", this);
            return;
        }

        PrepareColliders();
        ScanNavigation(navigation, grid);
    }

    private static GridGraph FindStealthGrid(AstarPath navigation) => Array.Find(navigation.data.graphs,
        graph => graph is GridGraph && graph.name == StealthNavigationClearance.GraphName) as GridGraph;

    private void PrepareColliders()
    {
        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            // Runtime bridge painting must cut the water before the first navigation scan.
            foreach (var cutout in root.GetComponentsInChildren<BridgeWaterCutout>())
                if (cutout.isActiveAndEnabled) cutout.RebuildCutout();
            foreach (var tileCollider in root.GetComponentsInChildren<TilemapCollider2D>())
                if (tileCollider.hasTilemapChanges) tileCollider.ProcessTilemapChanges();
            foreach (var composite in root.GetComponentsInChildren<CompositeCollider2D>())
                if (composite.generationType == CompositeCollider2D.GenerationType.Manual)
                    composite.GenerateGeometry();
        }
        Physics2D.SyncTransforms();
    }

    private void ScanNavigation(AstarPath navigation, GridGraph grid)
    {
        float nodeSize = StealthNavigationClearance.NodeSize;
        grid.center = WorldBounds.center;
        grid.SetDimensions(Mathf.CeilToInt(size.x / nodeSize), Mathf.CeilToInt(size.y / nodeSize), nodeSize);
        StealthNavigationClearance.RegisterCallbacks();
        navigation.Scan();
    }

    private bool ValidateSpawns(CapsuleCollider2D capsule, Vector2[] positions)
    {
        Vector3 prefabScale = capsule.transform.localScale;
        Vector2 footprint = Vector2.Scale(capsule.size, new Vector2(Mathf.Abs(prefabScale.x), Mathf.Abs(prefabScale.y)));
        Vector2 offset = Vector2.Scale(capsule.offset, prefabScale);
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(Physics2D.DefaultRaycastLayers);
        var colliders = new List<Collider2D>();
        Bounds bounds = WorldBounds;
        for (int i = 0; i < positions.Length; i++)
        {
            Vector2 position = positions[i] + offset;
            Physics2D.OverlapCapsule(position, footprint, capsule.direction, 0f, filter, colliders);
            if (!bounds.Contains(position - footprint * 0.5f) || !bounds.Contains(position + footprint * 0.5f) ||
                colliders.Exists(hit => !FrogCollisionRules.IsCharacter(hit) && !FrogCollisionRules.IsFrog(hit)))
            {
                Debug.LogError($"Player spawn {i + 1} is outside the level or overlaps a solid collider.", this);
                return false;
            }
            for (int j = 0; j < i; j++)
            {
                Vector2 delta = positions[i] - positions[j];
                if (Mathf.Abs(delta.x) >= footprint.x || Mathf.Abs(delta.y) >= footprint.y) continue;
                Debug.LogError($"Player spawns {j + 1} and {i + 1} overlap.", this);
                return false;
            }
        }
        return true;
    }
}
