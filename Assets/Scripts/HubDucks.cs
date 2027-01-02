using System.Collections;
using System.Collections.Generic;
using Pathfinding;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Audio;
using UnityEngine.Playables;
using UnityEngine.Tilemaps;

[DisallowMultipleComponent]
public sealed class HubDucks : MonoBehaviour
{
    [SerializeField] private Tilemap ground, water;
    [SerializeField] private AnimationClip smoke;
    [SerializeField] private AudioClip smokeSound;
    [SerializeField, Range(0f, 1f)] private float smokeVolume = .12f;
    [SerializeField] private AudioMixerGroup soundOutput;

    private readonly Dictionary<string, Duck> residents = new();
    private readonly HashSet<string> restoredDucks = new();
    private readonly Queue<Frog> frogArrivals = new();
    private readonly List<Puff> puffs = new();
    private readonly System.Random random = new();
    private GridGraph grid;
    private GraphNode playerSpawn;
    private Coroutine reconciliation;
    private NearbyAudio audioPlayer;
    private float nextSpawn;
    private float nextFrogArrival;

    private struct Puff
    {
        internal GameObject Object;
        internal PlayableGraph Graph;
        internal float End;
    }

    private void Awake() => audioPlayer = new NearbyAudio(transform, soundOutput);

    private void OnEnable()
    {
        DuckShop.Closed += ShopClosed;
        DuckCatalog.ProgressOverridden += Reconcile;
        if (grid != null) Reconcile();
    }

    internal void Initialize(GridGraph navigation, GraphNode spawn)
    {
        grid = navigation;
        playerSpawn = spawn;
        var catalog = DuckCatalog.Load();
        if (catalog == null) return;
        foreach (var prefab in catalog.Ducks)
        {
            if (prefab == null || !prefab.Enabled || !restoredDucks.Add(prefab.Id)) continue;
            SpawnResident(prefab);
        }
    }

    internal void QueueFrogArrival(Frog frog)
    {
        if (GameSession.HasPendingFrogArrival(frog.Data, frog.Size)) frogArrivals.Enqueue(frog);
    }

    private void ShopClosed(DuckShop shop)
    {
        if (shop.gameObject.scene == gameObject.scene) Reconcile();
    }

    private void Reconcile()
    {
        if (grid == null || !isActiveAndEnabled) return;
        if (reconciliation != null) StopCoroutine(reconciliation);
        reconciliation = StartCoroutine(UpdateResidents());
    }

    private IEnumerator UpdateResidents()
    {
        // Closing-frame input suppression and the scene fade still own the Hub.
        yield return null;
        yield return new WaitUntil(() => NearbyAudio.CanPlay);
        var catalog = DuckCatalog.Load();
        if (catalog == null)
        {
            reconciliation = null;
            yield break;
        }
        foreach (var prefab in catalog.Ducks)
            if (prefab != null && !prefab.Enabled) restoredDucks.Remove(prefab.Id);

        foreach (var entry in new List<KeyValuePair<string, Duck>>(residents))
        {
            var duck = entry.Value;
            if (duck != null && duck.Enabled) continue;
            residents.Remove(entry.Key);
            if (duck == null) continue;
            PuffAt(duck.VisualRenderer);
            duck.gameObject.SetActive(false);
            Destroy(duck.gameObject);
        }

        foreach (var prefab in catalog.Ducks)
        {
            if (prefab == null || !prefab.Enabled || residents.ContainsKey(prefab.Id)) continue;
            while (Time.time < nextSpawn || !NearbyAudio.CanPlay) yield return null;
            if (!prefab.Enabled) continue;
            var duck = SpawnResident(prefab);
            if (duck == null) continue;
            if (!restoredDucks.Contains(prefab.Id)) PuffAt(duck.VisualRenderer);
            nextSpawn = Time.time + .25f;
        }
        reconciliation = null;
    }

    private Duck SpawnResident(Duck prefab)
    {
        if (!LevelLayout.TryFindDuckPosition(grid, playerSpawn, prefab, random, IsDryGround, out var point))
        {
            Debug.LogWarning($"No accessible Hub spawn for {prefab.DisplayName}.", this);
            return null;
        }

        var duck = Instantiate(prefab, point, Quaternion.identity, transform);
        duck.IsHubResident = true;
        residents.Add(duck.Id, duck);
        Physics2D.SyncTransforms();
        return duck;
    }

    private bool IsDryGround(Vector2 point) =>
        ground.HasTile(ground.WorldToCell(point)) && !water.HasTile(water.WorldToCell(point));

    private void PuffAt(SpriteRenderer sprite)
    {
        Vector3 point = sprite.bounds.center;
        audioPlayer.Play(smokeSound, smokeVolume * Mathf.Max(.3f, audioPlayer.GainAt(point)), 1f);
        if (smoke == null || smoke.length <= 0f) return;

        var puff = new GameObject("Hub Smoke Puff", typeof(SpriteRenderer), typeof(Animator));
        puff.transform.SetParent(transform, false);
        puff.transform.position = point;
        var renderer = puff.GetComponent<SpriteRenderer>();
        renderer.sortingLayerID = sprite.sortingLayerID;
        renderer.sortingOrder = sprite.sortingOrder + 1;
        var graph = PlayableGraph.Create("Hub Smoke");
        var output = AnimationPlayableOutput.Create(graph, "Smoke", puff.GetComponent<Animator>());
        output.SetSourcePlayable(AnimationClipPlayable.Create(graph, smoke));
        graph.Play();
        graph.Evaluate(0f);
        puffs.Add(new Puff { Object = puff, Graph = graph, End = Time.time + smoke.length });
    }

    private void Update()
    {
        if (frogArrivals.Count > 0 && Time.time >= nextFrogArrival && NearbyAudio.CanPlay)
        {
            var frog = frogArrivals.Dequeue();
            if (frog != null && frog.VisualRenderer != null && GameSession.TryConsumeFrogArrival(frog))
            {
                PuffAt(frog.VisualRenderer);
                nextFrogArrival = Time.time + .25f;
            }
        }
        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            var puff = puffs[i];
            if (Time.time < puff.End) continue;
            puff.Graph.Destroy();
            Destroy(puff.Object);
            puffs.RemoveAt(i);
        }
    }

    private void OnDisable()
    {
        DuckShop.Closed -= ShopClosed;
        DuckCatalog.ProgressOverridden -= Reconcile;
        if (reconciliation != null) StopCoroutine(reconciliation);
        reconciliation = null;
        foreach (var puff in puffs)
        {
            puff.Graph.Destroy();
            Destroy(puff.Object);
        }
        puffs.Clear();
    }
}
