using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public enum WaypointKind { Mailbox, Manhole, OtherPlayer, LooseFrog, OccupiedFrogZone, EmptyFrogZone, PursuingEnemy }

/// <summary>Pixel-aligned, off-screen indicators for each camera's own player and viewport.</summary>
[DefaultExecutionOrder(1000), DisallowMultipleComponent, RequireComponent(typeof(LevelCameraRig))]
public sealed class ScreenEdgeWaypoints : MonoBehaviour
{
    [Tooltip("Sprites 0–6: mailbox, manhole, other player, loose frog, occupied zone, empty zone, pursuing enemy.")]
    [SerializeField] private Sprite[] icons = new Sprite[7];
    [Tooltip("Screen height in art pixels. Icon size is independent of camera zoom.")]
    [SerializeField, Min(1)] private int referencePixelHeight = 160;
    [SerializeField, Min(0.125f)] private float iconScale = 1f;
    [Tooltip("Waypoints within this distance of the player use their full normal size, in world units.")]
    [SerializeField, Min(0f)] private float fullSizeDistance = 5f;
    [Tooltip("Waypoints at or beyond this distance of the player shrink to half size, in world units.")]
    [SerializeField, Min(0f)] private float halfSizeDistance = 25f;
    [Tooltip("Gap from each player's screen edge, in art pixels.")]
    [SerializeField, Min(0)] private int edgePadding = 2;
    [SerializeField, Min(0)] private int iconSpacing = 1;

    private LevelCameraRig cameras;
    private readonly View[] views = { new View(), new View(), new View(), new View() };
    private readonly List<Target> targets = new List<Target>();
    private readonly HashSet<FrogWanderArea> occupiedAreas = new HashSet<FrogWanderArea>();

    private struct Target
    {
        internal Component Source;
        internal WaypointKind Kind;
        internal Vector3 Position;
        internal Bounds Bounds;
        internal Sprite OutfitIcon;
        internal Material OutfitIconMaterial;
    }

    private struct Indicator
    {
        internal Sprite Sprite;
        internal Material Material;
        internal Vector2 Position;
        internal int Edge;
        internal int TargetId;
        internal float Scale;
        internal float Coordinate => Edge < 2 ? Position.y : Position.x;
    }

    private sealed class View
    {
        internal RectTransform Root;
        internal readonly Plane[] Frustum = new Plane[6];
        internal readonly List<Image> Images = new List<Image>();
        internal readonly List<Indicator> Indicators = new List<Indicator>();
    }

    private sealed class IndicatorComparer : IComparer<Indicator>
    {
        internal static readonly IndicatorComparer Instance = new IndicatorComparer();
        public int Compare(Indicator a, Indicator b)
        {
            int comparison = a.Edge.CompareTo(b.Edge);
            if (comparison == 0) comparison = a.Coordinate.CompareTo(b.Coordinate);
            return comparison != 0 ? comparison : a.TargetId.CompareTo(b.TargetId);
        }
    }

    private void Awake() => cameras = GetComponent<LevelCameraRig>();

    private void LateUpdate()
    {
        var hud = cameras.SharedHud;
        if (hud == null || !hud.isActiveAndEnabled || FadeHandler.IsTransitioning ||
            GameMenu.BlocksGameplay || LocalMultiplayer.IsChoosingCharacter)
        {
            HideViews();
            return;
        }

        // Share one world snapshot between both views. Containment uses current
        // position in any zone, not just the frog's originally assigned habitat.
        CollectTargets();
        float pixelScale = Mathf.Max(1, Mathf.RoundToInt((float)Screen.height / Mathf.Max(1, referencePixelHeight))) *
            Mathf.Max(0.125f, iconScale);
        Vector2 iconSize = Vector2.one;
        foreach (var sprite in icons)
            if (sprite != null) iconSize = Vector2.Max(iconSize, sprite.rect.size);
        foreach (var target in targets)
            if (target.OutfitIcon != null) iconSize = Vector2.Max(iconSize, target.OutfitIcon.rect.size);
        iconSize *= pixelScale;

        for (int i = 0; i < views.Length; i++)
        {
            var view = views[i];
            if (!cameras.TryGetPlayerView(i, out var camera, out var owner) || PlayerMapOverlay.BlocksGameplay(owner))
            {
                if (view.Root != null) view.Root.gameObject.SetActive(false);
                continue;
            }
            if (view.Root == null) CreateRoot(view, hud, i);
            view.Root.gameObject.SetActive(true);
            view.Root.anchorMin = camera.rect.min;
            view.Root.anchorMax = camera.rect.max;
            view.Root.offsetMin = view.Root.offsetMax = Vector2.zero;
            DrawView(view, camera, owner, hud.scaleFactor, pixelScale, iconSize);
        }
    }

    private void CollectTargets()
    {
        targets.Clear();
        occupiedAreas.Clear();
        foreach (var mailbox in Mailbox.ActiveMailboxes)
            if (IsInScene(mailbox)) AddTarget(mailbox, WaypointKind.Mailbox);
        foreach (var exit in ManholeExit.ActiveExits)
            if (IsInScene(exit)) AddTarget(exit, WaypointKind.Manhole);
        foreach (var player in PlayerInput.all)
            if (IsInScene(player)) AddTarget(player, WaypointKind.OtherPlayer);

        foreach (var frog in FrogWander.ActiveFrogs)
        {
            if (!IsInScene(frog) || !frog.Carry.IsGrounded) continue;
            bool insideZone = false;
            foreach (var area in FrogWanderArea.ActiveAreas)
            {
                if (!IsInScene(area) || !area.Contains(frog.transform.position)) continue;
                insideZone = true;
                occupiedAreas.Add(area);
            }
            if (!insideZone) AddTarget(frog, WaypointKind.LooseFrog);
        }
        foreach (var area in FrogWanderArea.ActiveAreas)
            if (IsInScene(area))
                targets.Add(new Target
                {
                    Source = area,
                    Kind = occupiedAreas.Contains(area) ? WaypointKind.OccupiedFrogZone : WaypointKind.EmptyFrogZone,
                    Position = area.Bounds.center,
                    Bounds = area.Bounds
                });
        foreach (var enemy in StealthEnemyAI.ActiveEnemies)
            if (IsInScene(enemy) && enemy.IsPursuing) AddTarget(enemy, WaypointKind.PursuingEnemy);
    }

    private bool IsInScene(Behaviour source) =>
        source != null && source.isActiveAndEnabled && source.gameObject.scene == gameObject.scene;

    private void AddTarget(Component source, WaypointKind kind)
    {
        // Prefer the character's own sprite over shadows, carried frogs and prompts.
        var renderer = source.GetComponent<SpriteRenderer>();
        if (renderer == null) renderer = source.GetComponentInChildren<SpriteRenderer>();
        var bounds = renderer != null && renderer.sprite != null
            ? renderer.bounds : new Bounds(source.transform.position, Vector3.zero);
        var character = kind == WaypointKind.OtherPlayer ? source.GetComponent<PlayerCharacter>() : null;
        var outfitIcon = character != null ? character.MapIcon : null;
        targets.Add(new Target
        {
            Source = source, Kind = kind, Position = bounds.center, Bounds = bounds,
            OutfitIcon = outfitIcon, OutfitIconMaterial = outfitIcon != null ? character.MapIconMaterial : null
        });
    }

    private void DrawView(View view, Camera camera, PlayerInput owner, float canvasScale, float pixelScale, Vector2 iconSize)
    {
        canvasScale = Mathf.Max(0.01f, canvasScale);
        Rect viewport = camera.pixelRect;
        Vector2 inset = iconSize * 0.5f + Vector2.one * (edgePadding * pixelScale);
        bool holdingFrogs = owner.TryGetComponent<PlayerCarry>(out var carry) && carry.Count > 0;
        var run = GameSession.instance?.CurrentRun;
        bool quotaMet = run != null && run.QuotaInitialized && run.QuotaMet;
        GeometryUtility.CalculateFrustumPlanes(camera, view.Frustum);
        view.Indicators.Clear();
        foreach (var target in targets)
        {
            // Keep the other marker types hidden while their design is revisited.
            if (target.Kind != WaypointKind.OtherPlayer) continue;
            int index = (int)target.Kind;
            Sprite sprite = target.OutfitIcon;
            if (sprite == null && index < icons.Length) sprite = icons[index];
            if (sprite == null || target.Source == owner) continue;
            if (target.Kind == WaypointKind.Mailbox && !holdingFrogs) continue;
            if (target.Kind == WaypointKind.Manhole && !quotaMet) continue;
            if (target.Kind == WaypointKind.PursuingEnemy &&
                ((StealthEnemyAI)target.Source).TrackedPlayer != owner.transform) continue;
            // Keep markers hidden while any part of the object or zone is in view.
            if (GeometryUtility.TestPlanesAABB(view.Frustum, target.Bounds)) continue;
            Vector3 projected = camera.WorldToViewportPoint(target.Position);
            Vector2 direction = (Vector2)projected - Vector2.one * 0.5f;
            if (projected.z < 0f) direction = -direction;
            Vector2 point = EdgePosition(direction, viewport, inset, out int edge);
            float distance = Vector2.Distance(owner.transform.position, target.Source.transform.position);
            view.Indicators.Add(new Indicator
            {
                Sprite = sprite, Material = target.OutfitIconMaterial, Position = point, Edge = edge,
                TargetId = target.Source.GetInstanceID(),
                Scale = ScaleForDistance(distance)
            });
        }
        // Spread crowded markers along their own edge without crossing split-screen boundaries.
        view.Indicators.Sort(IndicatorComparer.Instance);
        SpaceIndicators(view.Indicators, viewport, inset, iconSize + Vector2.one * (iconSpacing * pixelScale));
        for (int i = 0; i < view.Indicators.Count; i++)
        {
            var indicator = view.Indicators[i];
            if (i == view.Images.Count)
            {
                var instance = new GameObject("Waypoint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                instance.layer = view.Root.gameObject.layer;
                instance.transform.SetParent(view.Root, false);
                var image = instance.GetComponent<Image>();
                image.raycastTarget = false;
                image.preserveAspect = true;
                view.Images.Add(image);
            }
            var graphic = view.Images[i];
            graphic.gameObject.SetActive(true);
            graphic.sprite = indicator.Sprite;
            graphic.material = indicator.Material;
            graphic.rectTransform.sizeDelta = indicator.Sprite.rect.size * (pixelScale * indicator.Scale / canvasScale);
            Vector2 screenPoint = new Vector2(Mathf.Round(indicator.Position.x), Mathf.Round(indicator.Position.y));
            graphic.rectTransform.anchoredPosition = (screenPoint - viewport.center) / canvasScale;
        }
        for (int i = view.Indicators.Count; i < view.Images.Count; i++)
            view.Images[i].gameObject.SetActive(false);
    }

    private float ScaleForDistance(float distance)
    {
        float near = Mathf.Max(0f, fullSizeDistance);
        float far = Mathf.Max(near + 0.01f, halfSizeDistance);
        return Mathf.Lerp(1f, 0.5f, Mathf.InverseLerp(near, far, distance));
    }

    private static Vector2 EdgePosition(Vector2 direction, Rect viewport, Vector2 inset, out int edge)
    {
        Vector2 halfSize = Vector2.Max(Vector2.zero, viewport.size * 0.5f - inset);
        Vector2 delta = Vector2.Scale(direction, viewport.size);
        if (delta.sqrMagnitude < 0.000001f) delta = Vector2.up;
        float scale = Mathf.Min(Mathf.Abs(delta.x) > 0f ? halfSize.x / Mathf.Abs(delta.x) : float.PositiveInfinity,
            Mathf.Abs(delta.y) > 0f ? halfSize.y / Mathf.Abs(delta.y) : float.PositiveInfinity);
        Vector2 offset = delta * scale;
        edge = Mathf.Abs(offset.x) >= halfSize.x - 0.001f ? (delta.x < 0f ? 0 : 1) : (delta.y < 0f ? 2 : 3);
        return viewport.center + offset;
    }

    private static void SpaceIndicators(List<Indicator> indicators, Rect viewport, Vector2 inset, Vector2 spacing)
    {
        int start = 0;
        while (start < indicators.Count)
        {
            int edge = indicators[start].Edge;
            int end = start + 1;
            while (end < indicators.Count && indicators[end].Edge == edge) end++;
            bool vertical = edge < 2;
            float extent = Mathf.Max(0f, (vertical ? viewport.height : viewport.width) * 0.5f -
                (vertical ? inset.y : inset.x));
            float center = vertical ? viewport.center.y : viewport.center.x;
            float min = center - extent;
            float max = center + extent;
            float step = end - start > 1 ? Mathf.Min(vertical ? spacing.y : spacing.x, (max - min) / (end - start - 1)) : 0f;
            float previous = min - step;
            for (int i = start; i < end; i++)
            {
                var indicator = indicators[i];
                float coordinate = Mathf.Max(indicator.Coordinate, previous + step);
                if (vertical) indicator.Position.y = coordinate; else indicator.Position.x = coordinate;
                indicators[i] = indicator;
                previous = coordinate;
            }
            float next = max + step;
            for (int i = end - 1; i >= start; i--)
            {
                var indicator = indicators[i];
                float coordinate = Mathf.Min(indicator.Coordinate, next - step);
                if (vertical) indicator.Position.y = coordinate; else indicator.Position.x = coordinate;
                indicators[i] = indicator;
                next = coordinate;
            }
            start = end;
        }
    }

    private static void CreateRoot(View view, Canvas hud, int index)
    {
        var instance = new GameObject($"Player {index + 1} Waypoints", typeof(RectTransform), typeof(RectMask2D));
        instance.layer = hud.gameObject.layer;
        view.Root = (RectTransform)instance.transform;
        view.Root.SetParent(hud.transform, false);
        view.Root.SetAsFirstSibling();
    }

    private void HideViews()
    {
        foreach (var view in views)
            if (view.Root != null) view.Root.gameObject.SetActive(false);
    }

    private void OnDisable() => HideViews();

    private void OnDestroy()
    {
        foreach (var view in views)
            if (view.Root != null) Destroy(view.Root.gameObject);
    }
}
