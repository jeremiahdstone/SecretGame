using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

/// <summary>An independently controlled map inside each player's own camera viewport.</summary>
[DefaultExecutionOrder(-100), DisallowMultipleComponent, RequireComponent(typeof(LevelCameraRig))]
public sealed class PlayerMapOverlay : MonoBehaviour
{
    [Header("Terrain")]
    [SerializeField] private Tilemap ground;
    [SerializeField] private Tilemap water;
    [SerializeField] private Tilemap bridges;
    [SerializeField] private Tilemap fences;
    [SerializeField] private Tilemap tallObstacles;
    [SerializeField] private TileBase[] pathTiles = System.Array.Empty<TileBase>();
    [Header("Map colors")]
    [SerializeField] private Color landColor = new Color32(75, 100, 68, 255);
    [SerializeField] private Color waterColor = new Color32(64, 167, 202, 255);
    [SerializeField] private Color pathColor = new Color32(190, 163, 112, 255);
    [SerializeField] private Color backgroundColor = new Color32(22, 27, 31, 250);
    [SerializeField] private Color borderColor = new Color32(209, 195, 150, 255);
    [Header("Marker sprites")]
    [SerializeField] private Sprite mailboxIcon;
    [SerializeField] private Sprite manholeIcon;
    [SerializeField] private Sprite occupiedHabitatIcon;
    [SerializeField] private Sprite emptyHabitatIcon;
    [SerializeField, Tooltip("Common, Uncommon, Rare, Legendary habitat icons, in that order.")]
    private Sprite[] habitatRarityIcons = new Sprite[4];
    [SerializeField] private Sprite playerIcon;
    [Header("Marker colors")]
    [SerializeField] private Color mailboxColor = Color.white;
    [SerializeField] private Color manholeColor = Color.white;
    [SerializeField] private Color occupiedHabitatColor = Color.white;
    [SerializeField] private Color emptyHabitatColor = Color.white;
    [SerializeField] private Color ownPlayerColor = new Color32(255, 219, 102, 255);
    [SerializeField] private Color otherPlayerColor = Color.white;
    [Header("Presentation and controls")]
    [SerializeField, Min(8f)] private float markerSize = 40f;
    [SerializeField, Min(1f)] private float maximumZoom = 8f;
    [SerializeField, Min(0f)] private float panSpeed = 30f;
    [SerializeField, Min(0f)] private float zoomSpeed = 1.5f;
    [SerializeField, Min(0f)] private float wheelZoomStep = 0.2f;
    [Header("Show / hide animation (UITween)")]
    [SerializeField, Min(0f)] private float showDuration = 0.18f;
    [SerializeField, Min(0f)] private float hideDuration = 0.12f;

    private static readonly Dictionary<PlayerInput, View> openPlayers = new();
    private static readonly Dictionary<PlayerInput, int> closedFrames = new Dictionary<PlayerInput, int>();
    private readonly View[] views = { new View(), new View(), new View(), new View() };
    private readonly List<Marker> markers = new List<Marker>();
    private readonly HashSet<FrogWanderArea> occupiedAreas = new HashSet<FrogWanderArea>();
    private LevelCameraRig cameras;
    private Texture2D terrain;
    private Bounds mapBounds;
    private bool dirty = true;
    private (Color land, Color path, Color fence, Color obstacle) terrainPalette;

    private sealed class View
    {
        internal bool WasPanning, WasZooming;
        internal bool WasMoving;
        internal float Opacity = 1f;
        internal Tween OpacityTween;
        internal PlayerInput Owner;
        internal InputAction Toggle, Pan, ZoomIn, ZoomOut, Scroll, Cancel;
        internal bool ScrollWasEnabled, CancelWasEnabled, Open;
        internal Vector2 Center;
        internal float Zoom = 1f;
        internal bool IsZoomedIn => Zoom > 1f;
        internal RectTransform Root, Panel, Clip;
        internal Image Border, Background;
        internal RawImage Terrain;
        internal UITween Slide;
        internal readonly List<Image> Icons = new List<Image>();
    }

    private struct Marker
    {
        internal Vector2 Position;
        internal Sprite Sprite;
        internal Material Material;
        internal Color Color;
        internal PlayerInput Player;
    }

    public static bool IsOpen(PlayerInput player) => player != null && openPlayers.ContainsKey(player);

    // Consume the closing frame too: UI Cancel can share a binding with a gameplay action.
    public static bool BlocksGameplay(PlayerInput player) => player != null &&
        ((openPlayers.TryGetValue(player, out var view) && view.IsZoomedIn) ||
         (closedFrames.TryGetValue(player, out int frame) && frame == Time.frameCount));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetMaps()
    {
        openPlayers.Clear();
        closedFrames.Clear();
    }

    private void Awake() => cameras = GetComponent<LevelCameraRig>();

    private void OnEnable()
    {
        Tilemap.tilemapTileChanged += OnTilesChanged;
        dirty = true;
    }

    private void OnValidate() => dirty = true;

    private void OnTilesChanged(Tilemap changed, Tilemap.SyncTile[] changes)
    {
        if (changed == ground || changed == water || changed == bridges ||
            changed == fences || changed == tallObstacles) dirty = true;
    }

    private void Update()
    {
        if (DeveloperConsole.BlocksInput) return;
        for (int i = 0; i < views.Length; i++)
        {
            var view = views[i];
            if (!cameras.TryGetPlayerView(i, out var camera, out var owner))
            {
                Close(view, true);
                BindOwner(view, null);
                continue;
            }
            if (view.Owner != owner)
            {
                Close(view, true);
                BindOwner(view, owner);
            }
            var movement = owner.GetComponent<Movement>();
            bool available = ground != null && cameras.SharedHud != null && owner.inputIsActive &&
                !owner.hasMissingRequiredDevices && !FadeHandler.IsTransitioning && !GameMenu.BlocksGameplay &&
                !LocalMultiplayer.IsChoosingCharacter && !BushHideout.IsTransitioning(owner) && !OutfitPodium.BlocksGameplay(owner) &&
                (movement == null || (!movement.IsTransported &&
                    ((view.Open && !view.IsZoomedIn) || (!movement.IsHitReacting && !movement.IsAttacking))));
            if (!available)
            {
                Close(view, true);
                continue;
            }
            if (view.Toggle?.WasPressedThisFrame() == true)
            {
                if (view.Open) Close(view);
                else
                {
                    Open(view, i);
                    continue;
                }
            }
            // At full map view the map toggle handles closing, so shared Cancel controls can reach gameplay.
            else if (view.Open && view.IsZoomedIn && view.Cancel?.WasPerformedThisFrame() == true) Close(view);
            if (!view.Open) continue;
            float zoom = (view.ZoomIn?.ReadValue<float>() ?? 0f) - (view.ZoomOut?.ReadValue<float>() ?? 0f);
            float scroll = view.Scroll != null ? view.Scroll.ReadValue<Vector2>().y : 0f;
            view.Zoom = Mathf.Clamp(view.Zoom * Mathf.Exp(zoom * zoomSpeed * Time.unscaledDeltaTime +
                Mathf.Clamp(scroll, -1f, 1f) * wheelZoomStep), 1f, Mathf.Max(1f, maximumZoom));
            Vector2 pan = view.IsZoomedIn && view.Pan != null ? view.Pan.ReadValue<Vector2>() : Vector2.zero;
            view.Center += Vector2.ClampMagnitude(pan, 1f) * (panSpeed * Time.unscaledDeltaTime / view.Zoom);
            bool panning = pan.sqrMagnitude >= 0.01f;
            bool zooming = Mathf.Abs(zoom) >= 0.1f;
            if ((panning && !view.WasPanning) || (zooming && !view.WasZooming) || scroll != 0f)
                UIAudio.PlayPress();
            view.WasPanning = panning;
            view.WasZooming = zooming;
        }
    }

    private static void BindOwner(View view, PlayerInput owner)
    {
        if (view.Owner != null && view.Owner != owner) closedFrames.Remove(view.Owner);
        view.Owner = owner;
        view.Toggle = owner != null ? owner.actions?.FindAction("Player/Map") : null;
        view.Pan = owner != null ? owner.actions?.FindAction("Player/Move") : null;
        view.ZoomIn = owner != null ? owner.actions?.FindAction("Player/ZoomIn") : null;
        view.ZoomOut = owner != null ? owner.actions?.FindAction("Player/ZoomOut") : null;
        view.Scroll = owner != null ? owner.actions?.FindAction("UI/ScrollWheel") : null;
        view.Cancel = owner != null ? owner.actions?.FindAction("UI/Cancel") : null;
    }

    private void Open(View view, int index)
    {
        RefreshTerrain();
        if (terrain == null) return;
        view.Open = true;
        view.WasPanning = view.WasZooming = false;
        view.Center = mapBounds.center;
        view.Zoom = 1f;
        view.ScrollWasEnabled = view.Scroll?.enabled == true;
        view.CancelWasEnabled = view.Cancel?.enabled == true;
        view.Scroll?.Enable();
        view.Cancel?.Enable();
        openPlayers.Add(view.Owner, view);
        if (view.Root == null) CreateView(view, cameras.SharedHud, index);
        view.WasMoving = false;
        view.Opacity = 1f;
        if (cameras.TryGetPlayerView(index, out var camera, out var owner)) FitViewport(view, camera);
        AnimateVisibility(view, true);
    }

    private void Close(View view, bool immediate = false)
    {
        bool wasOpen = view.Open;
        if (view.Open)
        {
            view.OpacityTween?.Kill();
            view.OpacityTween = null;
            openPlayers.Remove(view.Owner);
            if (view.Owner != null) closedFrames[view.Owner] = Time.frameCount;
            if (!view.ScrollWasEnabled) view.Scroll?.Disable();
            if (!view.CancelWasEnabled) view.Cancel?.Disable();
        }
        view.Open = false;
        if (view.Root == null) return;
        if (immediate)
        {
            if (wasOpen && isActiveAndEnabled && !FadeHandler.IsTransitioning)
                UIAudio.PlayMenu(false);
            view.Slide.HideImmediately();
            view.Root.gameObject.SetActive(false);
        }
        else if (wasOpen) AnimateVisibility(view, false);
    }

    private void AnimateVisibility(View view, bool visible)
    {
        view.Slide.ConfigureSlide(UITweenDirection.Top, Mathf.Max(1f, view.Root.rect.height), showDuration, hideDuration);
        if (visible)
        {
            view.Root.gameObject.SetActive(true);
            view.Slide.Show();
        }
        else view.Slide.Hide();
    }

    private void LateUpdate()
    {
        bool anyVisible = false;
        foreach (var view in views) anyVisible |= view.Open || (view.Panel != null && view.Panel.gameObject.activeInHierarchy);
        if (!anyVisible) return;
        RefreshTerrain();
        if (terrain == null)
        {
            foreach (var view in views) Close(view, true);
            return;
        }
        CollectMarkers();
        for (int i = 0; i < views.Length; i++)
        {
            var view = views[i];
            if (view.Panel == null || !view.Panel.gameObject.activeInHierarchy ||
                !cameras.TryGetPlayerView(i, out var camera, out var owner)) continue;
            FitViewport(view, camera);
            if (view.Open)
                UpdateOpacity(view, owner);
            Draw(view);
        }
    }

    private static void UpdateOpacity(View view, PlayerInput owner)
    {
        bool moving = !view.IsZoomedIn && owner.TryGetComponent<Rigidbody2D>(out var body) &&
            body.simulated && body.linearVelocity.sqrMagnitude > 0.0001f;
        if (moving == view.WasMoving) return;
        view.WasMoving = moving;
        view.OpacityTween?.Kill();
        view.OpacityTween = DOTween.To(() => view.Opacity, alpha => view.Opacity = alpha,
                moving ? 0.5f : 1f, 0.15f)
            .SetEase(Ease.OutQuad)
            .SetUpdate(true)
            .SetRecyclable(false);
    }

    private static void FitViewport(View view, Camera camera)
    {
        view.Root.anchorMin = camera.rect.min;
        view.Root.anchorMax = camera.rect.max;
        view.Root.offsetMin = view.Root.offsetMax = Vector2.zero;
    }

    private void RefreshTerrain()
    {
        var material = GameSession.instance?.ForestMaterial;
        var palette = (land: Replacement(material, "_GreenReplacement", landColor),
            path: Replacement(material, "_YellowReplacement", pathColor),
            fence: Replacement(material, "_RedReplacement", Color.red),
            obstacle: Replacement(material, "_BlueReplacement", Color.blue));
        if (!dirty && terrain != null && palette.Equals(terrainPalette)) return;
        terrainPalette = palette;
        dirty = false;
        if (terrain != null) Destroy(terrain);
        terrain = ground != null ? LevelMapRaster.Build(ground, water, bridges, pathTiles,
            palette.land, waterColor, palette.path, fences, tallObstacles,
            palette.fence, palette.obstacle, out mapBounds) : null;
    }

    private static Color Replacement(Material material, string property, Color fallback) =>
        material != null && material.HasProperty(property) ? material.GetColor(property) : fallback;

    private void CollectMarkers()
    {
        markers.Clear();
        occupiedAreas.Clear();
        foreach (var area in FrogWanderArea.ActiveAreas)
            if (InScene(area))
                foreach (var frog in FrogWander.ActiveFrogs)
                    if (InScene(frog) && frog.Carry.IsGrounded && area.Contains(frog.transform.position))
                    {
                        occupiedAreas.Add(area);
                        break;
                    }
        foreach (var mailbox in Mailbox.ActiveMailboxes)
            if (InScene(mailbox)) AddMarker(mailbox.transform.position, mailboxIcon, mailboxColor);
        foreach (var exit in ManholeExit.ActiveExits)
            if (InScene(exit)) AddMarker(exit.transform.position, manholeIcon, manholeColor);
        foreach (var area in FrogWanderArea.ActiveAreas)
            if (InScene(area))
            {
                bool occupied = occupiedAreas.Contains(area);
                int rarity = (int)area.Rarity;
                Sprite icon = occupied && rarity < habitatRarityIcons.Length ? habitatRarityIcons[rarity] : null;
                Color color = occupied ? occupiedHabitatColor : emptyHabitatColor;
                AddMarker(area.Bounds.center, icon != null ? icon : occupied ? occupiedHabitatIcon : emptyHabitatIcon, color);
            }
        foreach (var player in PlayerInput.all)
            if (InScene(player))
            {
                var character = player.GetComponent<PlayerCharacter>();
                var icon = character != null ? character.MapIcon : null;
                markers.Add(new Marker
                {
                    Position = player.transform.position,
                    Sprite = icon != null ? icon : playerIcon,
                    Material = icon != null ? character.MapIconMaterial : null,
                    Player = player
                });
            }
    }

    private bool InScene(Behaviour source) =>
        source != null && source.isActiveAndEnabled && source.gameObject.scene == gameObject.scene;

    private void AddMarker(Vector2 position, Sprite sprite, Color color) =>
        markers.Add(new Marker { Position = position, Sprite = sprite, Color = color });

    private void Draw(View view)
    {
        Vector2 viewport = view.Clip.rect.size;
        if (viewport.x <= 0f || viewport.y <= 0f) return;
        float scale = Mathf.Min(viewport.x / mapBounds.size.x, viewport.y / mapBounds.size.y) * view.Zoom;
        view.Center = ClampCenter(view.Center, mapBounds, viewport, scale);
        view.Terrain.texture = terrain;
        view.Terrain.rectTransform.sizeDelta = (Vector2)mapBounds.size * scale;
        view.Terrain.rectTransform.anchoredPosition = ((Vector2)mapBounds.center - view.Center) * scale;
        view.Terrain.color = new Color(1f, 1f, 1f, view.Opacity);
        var fadedBorder = borderColor;
        fadedBorder.a *= view.Opacity;
        view.Border.color = fadedBorder;
        var fadedBackground = backgroundColor;
        fadedBackground.a *= view.Opacity;
        view.Background.color = fadedBackground;
        int used = 0;
        foreach (var marker in markers)
        {
            if (marker.Sprite == null) continue;
            if (used == view.Icons.Count)
            {
                var icon = NewRect("Map Marker", view.Clip).gameObject.AddComponent<Image>();
                icon.raycastTarget = false;
                icon.preserveAspect = true;
                view.Icons.Add(icon);
            }
            var image = view.Icons[used++];
            image.gameObject.SetActive(true);
            image.sprite = marker.Sprite;
            image.material = marker.Material;
            image.color = marker.Player != null
                ? (marker.Player == view.Owner ? ownPlayerColor : otherPlayerColor) : marker.Color;
            image.rectTransform.sizeDelta = Vector2.one * markerSize;
            image.rectTransform.anchoredPosition = (marker.Position - view.Center) * scale;
        }
        for (int i = used; i < view.Icons.Count; i++) view.Icons[i].gameObject.SetActive(false);
    }

    internal static Vector2 ClampCenter(Vector2 center, Bounds bounds, Vector2 viewport, float scale)
    {
        Vector2 range = Vector2.Max(Vector2.zero, (Vector2)bounds.extents - viewport / (2f * Mathf.Max(0.001f, scale)));
        return new Vector2(Mathf.Clamp(center.x, bounds.center.x - range.x, bounds.center.x + range.x),
            Mathf.Clamp(center.y, bounds.center.y - range.y, bounds.center.y + range.y));
    }

    private void CreateView(View view, Canvas hud, int index)
    {
        view.Root = NewRect($"Player {index + 1} Map", hud.transform);
        view.Root.gameObject.SetActive(false);
        view.Root.SetAsFirstSibling();
        // Keep this mask fixed to the player's viewport while its panel slides.
        view.Root.gameObject.AddComponent<RectMask2D>();
        view.Panel = NewRect("Map Panel", view.Root);
        Stretch(view.Panel, Vector2.zero, Vector2.zero);
        var group = view.Panel.gameObject.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        view.Border = view.Panel.gameObject.AddComponent<Image>();
        view.Border.raycastTarget = false;
        var background = NewRect("Background", view.Panel);
        Stretch(background, new Vector2(3f, 3f), new Vector2(-3f, -3f));
        view.Background = background.gameObject.AddComponent<Image>();
        view.Background.raycastTarget = false;
        view.Clip = NewRect("Map Viewport", view.Panel);
        Stretch(view.Clip, new Vector2(24f, 24f), new Vector2(-24f, -24f));
        view.Clip.gameObject.AddComponent<RectMask2D>();
        view.Terrain = NewRect("Terrain", view.Clip).gameObject.AddComponent<RawImage>();
        view.Terrain.raycastTarget = false;
        view.Slide = view.Panel.gameObject.AddComponent<UITween>();
        view.Slide.HideImmediately();
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var instance = new GameObject(name, typeof(RectTransform));
        instance.layer = parent.gameObject.layer;
        var rect = (RectTransform)instance.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = min;
        rect.offsetMax = max;
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= OnTilesChanged;
        foreach (var view in views) Close(view, true);
    }

    private void OnDestroy()
    {
        if (terrain != null) Destroy(terrain);
        foreach (var view in views)
        {
            if (view.Owner != null) closedFrames.Remove(view.Owner);
            if (view.Root != null) Destroy(view.Root.gameObject);
        }
    }
}
