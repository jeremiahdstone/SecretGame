using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class LevelCameraRig : MonoBehaviour
{
    public enum SplitLayout { SideBySide, TopAndBottom }

    [SerializeField] private PlayerInputManager players;
    [SerializeField] private LevelLayout levelLayout;
    [SerializeField] private Camera primaryCamera;
    [SerializeField] private Camera secondaryCamera;
    [SerializeField] private Canvas sharedHud;
    [SerializeField] private bool splitScreen = true;
    [SerializeField] private SplitLayout layout = SplitLayout.SideBySide;
    [SerializeField, Min(0.1f)] private float soloOrthographicSize = 5f;
    [SerializeField, Min(0.1f)] private float splitOrthographicSize = 4f;
    [SerializeField, Min(0f)] private float zoomSpeed = 0.6f;
    [SerializeField, Range(0.1f, 1f)] private float minimumZoomScale = 0.625f;
    [SerializeField, Min(1f)] private float maximumZoomScale = 1.375f;
    [SerializeField, Min(0f)] private float damping = 0.12f;
    [SerializeField, Min(0f), Tooltip("Seconds used to ease the visible camera position when changing focus.")]
    private float focusPanDamping = 0.4f;
    [SerializeField, Min(0.01f)] private float focusZoomSmoothTime = 0.3f;
    [SerializeField] private bool confineToLevel = true;
    [SerializeField] private bool snapToOutputPixels = true;
    [SerializeField, Min(0f)] private float dividerPixels = 4f;
    [SerializeField] private Color dividerColor = new Color32(18, 15, 25, 255);

    private static readonly Rect FullScreen = new Rect(0f, 0f, 1f, 1f);
    private readonly Dictionary<PlayerInput, float> zoomScalesByPlayer = new Dictionary<PlayerInput, float>();
    private View primary;
    internal const int ViewCount = 4;
    private readonly View[] views = new View[ViewCount];
    private readonly List<PlayerInput> activePlayers = new(ViewCount);
    private RectTransform horizontalDivider;
    private static readonly string[] PromptLayers =
        { "Primary Player Prompts", "Secondary Player Prompts", "Third Player Prompts", "Fourth Player Prompts" };
    private Vector3 overviewPosition;
    private Quaternion overviewRotation;
    private float overviewSize;
    private bool refreshRequested;
    private RectTransform divider;

    internal Canvas SharedHud => sharedHud;

    internal bool TryGetPlayerView(int index, out Camera output, out PlayerInput owner)
    {
        var view = index >= 0 && index < views.Length ? views[index] : null;
        output = view?.Output;
        owner = view?.Owner;
        return isActiveAndEnabled && output != null && output.isActiveAndEnabled &&
            owner != null && owner.isActiveAndEnabled;
    }

    private sealed class View
    {
        internal Camera Output;
        internal CinemachineBrain Brain;
        internal CinemachineCamera Tracking;
        internal CinemachinePositionComposer Composer;
        internal LevelCameraFraming Framing;
        internal PlayerInput Owner;
        internal PlayerCarry Carry;
        internal InputAction ZoomIn;
        internal InputAction ZoomOut;
        internal float DefaultSize;
        internal Transform FocusTarget;
        internal float FocusSize;
        internal bool RestoringZoom;
        internal float FocusZoomVelocity;
    }

    internal bool FocusOn(PlayerInput player, Transform target, float size)
    {
        var view = System.Array.Find(views, view => view?.Owner == player);
        if (!isActiveAndEnabled || player == null || target == null || view == null) return false;
        view.FocusTarget = target;
        view.FocusSize = Mathf.Min(size, view.DefaultSize * GetZoomScale(player));
        view.RestoringZoom = false;
        view.FocusZoomVelocity = 0f;
        view.Framing.BeginFocusTransition(focusPanDamping);
        UpdatePanDamping(view);
        view.Tracking.Follow = target;
        view.Framing.Configure(view.Output, null, snapToOutputPixels);
        return true;
    }

    internal void RestorePlayerFocus(PlayerInput player)
    {
        var view = System.Array.Find(views, view => view?.Owner == player);
        if (player == null || view == null || view.Tracking == null) return;
        view.FocusTarget = null;
        view.RestoringZoom = true;
        view.FocusZoomVelocity = 0f;
        view.Framing.BeginFocusTransition(focusPanDamping);
        UpdatePanDamping(view);
        view.Tracking.Follow = FollowTarget(view);
        view.Framing.Configure(view.Output, confineToLevel ? levelLayout : null, snapToOutputPixels);
    }

    private void Awake()
    {
        if (!TryGetComponent<NewToadNotifications>(out _))
            gameObject.AddComponent<NewToadNotifications>();
        if (players == null || primaryCamera == null || secondaryCamera == null || primaryCamera == secondaryCamera)
        {
            Debug.LogError("Assign the level's PlayerInputManager and two different output cameras.", this);
            enabled = false;
            return;
        }

        overviewPosition = primaryCamera.transform.position;
        overviewRotation = primaryCamera.transform.rotation;
        overviewSize = primaryCamera.orthographicSize;
        views[0] = primary = CreateView(primaryCamera, OutputChannels.Channel01);
        views[1] = CreateView(secondaryCamera, OutputChannels.Channel02);
        for (int i = 2; i < ViewCount; i++)
        {
            var output = Instantiate(secondaryCamera, transform);
            output.name = $"Player {i + 1} Camera";
            views[i] = CreateView(output, i == 2 ? OutputChannels.Channel03 : OutputChannels.Channel04);
        }

        int promptMask = LayerMask.GetMask(PromptLayers);
        for (int i = 0; i < views.Length; i++)
            views[i].Output.cullingMask = (views[i].Output.cullingMask & ~promptMask) | LayerMask.GetMask(PromptLayers[i]);
        if (sharedHud != null)
        {
            divider = CreateDivider("Split Screen Divider");
            horizontalDivider = CreateDivider("Horizontal Split Screen Divider");
        }
    }

    private RectTransform CreateDivider(string name)
    {
        var line = new GameObject(name, typeof(RectTransform), typeof(Image));
        line.layer = sharedHud.gameObject.layer;
        var rect = (RectTransform)line.transform;
        rect.SetParent(sharedHud.transform, false);
        rect.SetAsFirstSibling();
        var image = line.GetComponent<Image>();
        image.raycastTarget = false;
        image.color = dividerColor;
        line.SetActive(false);
        return rect;
    }

    private void OnEnable()
    {
        players.onPlayerJoined += OnPlayerJoined;
        players.onPlayerLeft += OnPlayerLeft;
        RefreshViews();
    }

    private void OnDisable()
    {
        if (players != null)
        {
            players.onPlayerJoined -= OnPlayerJoined;
            players.onPlayerLeft -= OnPlayerLeft;
        }
        for (int i = 1; i < views.Length; i++)
            if (views[i]?.Output != null && views[i].Tracking != null)
                ApplyView(views[i], null, FullScreen, splitOrthographicSize);
        if (primaryCamera != null && primary?.Tracking != null)
            ShowOverview();
        if (divider != null) divider.gameObject.SetActive(false);
        if (horizontalDivider != null) horizontalDivider.gameObject.SetActive(false);
    }

    private void OnPlayerJoined(PlayerInput player) => RefreshViews();
    private void OnPlayerLeft(PlayerInput player)
    {
        zoomScalesByPlayer.Remove(player);
        RefreshViews(player);
    }

    private void OnValidate() => refreshRequested = true;

    private void Update()
    {
        if (FadeHandler.IsTransitioning || GameMenu.BlocksGameplay) return;
        foreach (var view in views)
        {
            Transform target = FollowTarget(view);
            if (view.Tracking.Follow != target)
            {
                view.Framing.BeginFocusTransition(focusPanDamping);
                view.Tracking.Follow = target;
            }
            UpdateZoom(view);
        }
    }

    private static Transform FollowTarget(View view)
    {
        if (view.FocusTarget != null)
            return view.FocusTarget;
        var bush = view.Carry != null ? view.Carry.CarrierBush : null;
        return bush != null ? bush.transform : view.Owner != null ? view.Owner.transform : null;
    }

    private void UpdateZoom(View view)
    {
        if (view.FocusTarget != null || view.RestoringZoom)
        {
            float target = view.FocusTarget != null ? view.FocusSize : view.DefaultSize * GetZoomScale(view.Owner);
            float size = Mathf.SmoothDamp(view.Tracking.Lens.OrthographicSize, target,
                ref view.FocusZoomVelocity, focusZoomSmoothTime, Mathf.Infinity, Time.deltaTime);
            if (Mathf.Abs(size - target) < 0.001f)
            {
                size = target;
                view.RestoringZoom = false;
                view.FocusZoomVelocity = 0f;
                UpdatePanDamping(view);
            }
            SetViewSize(view, size);
            return;
        }
        if (DeveloperConsole.BlocksInput || view.Owner == null || !view.Owner.inputIsActive || view.Owner.hasMissingRequiredDevices || PlayerMapOverlay.BlocksGameplay(view.Owner))
            return;

        float zoomIn = view.ZoomIn?.ReadValue<float>() ?? 0f;
        float zoomOut = view.ZoomOut?.ReadValue<float>() ?? 0f;
        float direction = zoomOut - zoomIn;
        if (direction == 0f) return;

        float scale = GetZoomScale(view.Owner);
        float next = Mathf.Clamp(scale + direction * zoomSpeed * Time.deltaTime, minimumZoomScale, maximumZoomScale);
        if (scale == next) return;
        zoomScalesByPlayer[view.Owner] = next;
        ApplyZoom(view, next);
    }

    private float GetZoomScale(PlayerInput owner)
    {
        return owner != null && zoomScalesByPlayer.TryGetValue(owner, out float scale) ? scale : 1f;
    }

    private void UpdatePanDamping(View view)
    {
        // LevelCameraFraming eases the rendered position during focus changes.
        float amount = view.FocusTarget != null || view.RestoringZoom ? 0f : damping;
        view.Composer.Damping = new Vector3(amount, amount, 0f);
    }

    private static void ApplyZoom(View view, float scale)
    {
        SetViewSize(view, view.DefaultSize * scale);
    }

    private static void SetViewSize(View view, float size)
    {
        var lens = view.Tracking.Lens;
        lens.OrthographicSize = size;
        view.Tracking.Lens = lens;
        view.Output.orthographicSize = size;
    }

    private void LateUpdate()
    {
        if (refreshRequested)
        {
            refreshRequested = false;
            RefreshViews();
        }

        if (divider != null)
        {
            float width = dividerPixels / Mathf.Max(0.01f, sharedHud.scaleFactor);
            divider.sizeDelta = divider.anchorMin.x == divider.anchorMax.x ? new Vector2(width, 0f) : new Vector2(0f, width);
            horizontalDivider.sizeDelta = new Vector2(0f, width);
        }
    }

    private void RefreshViews(PlayerInput leaving = null)
    {
        foreach (var view in views)
            if (view?.Output == null || view.Tracking == null) return;

        activePlayers.Clear();
        foreach (var player in PlayerInput.all)
            if (player != leaving && player.gameObject.scene == gameObject.scene) activePlayers.Add(player);
        activePlayers.Sort((a, b) => a.playerIndex.CompareTo(b.playerIndex));
        int count = Mathf.Min(activePlayers.Count, splitScreen ? ViewCount : 1);
        bool grid = count >= 3;
        for (int i = 0; i < views.Length; i++)
        {
            var player = i < count ? activePlayers[i] : null;
            if (player != null && player.TryGetComponent<PlayerInteractionPrompts>(out var prompts))
                prompts.SetViewLayer(LayerMask.NameToLayer(PromptLayers[i]));
            Rect viewport = FullScreen;
            if (player != null && count == 3 && i == 2)
                viewport = new Rect(0f, 0f, 1f, .5f);
            else if (player != null && grid)
                viewport = new Rect(i % 2 * .5f, i < 2 ? .5f : 0f, .5f, .5f);
            else if (player != null && count == 2)
                viewport = layout == SplitLayout.SideBySide ? new Rect(i * .5f, 0f, .5f, 1f) :
                    new Rect(0f, (1 - i) * .5f, 1f, .5f);
            ApplyView(views[i], player, viewport, count > 1 ? splitOrthographicSize : soloOrthographicSize);
        }
        if (count == 0) ShowOverview();
        SetDivider(divider, count > 1, grid || layout == SplitLayout.SideBySide);
        if (count == 3 && divider != null) divider.anchorMin = new Vector2(.5f, .5f);
        SetDivider(horizontalDivider, grid, false);
    }

    private void SetDivider(RectTransform line, bool visible, bool vertical)
    {
        if (line == null) return;
        line.gameObject.SetActive(visible && dividerPixels > 0f);
        line.anchorMin = vertical ? new Vector2(.5f, 0f) : new Vector2(0f, .5f);
        line.anchorMax = vertical ? new Vector2(.5f, 1f) : new Vector2(1f, .5f);
        line.anchoredPosition = Vector2.zero;
    }

    private void ShowOverview()
    {
        ApplyView(primary, null, FullScreen, overviewSize);
        primaryCamera.transform.SetPositionAndRotation(overviewPosition, overviewRotation);
        primaryCamera.enabled = true;
    }

    private void ApplyView(View view, PlayerInput owner, Rect viewport, float orthographicSize)
    {
        if (view.Owner != owner || view.Output.rect != viewport)
            view.Tracking.PreviousStateIsValid = false;

        if (view.Owner != owner)
        {
            view.Framing.ClearFocusTransition();
            view.FocusTarget = null;
            view.RestoringZoom = false;
            view.FocusZoomVelocity = 0f;
            view.Owner = owner;
            view.Carry = owner != null ? owner.GetComponent<PlayerCarry>() : null;
            view.ZoomIn = owner != null ? owner.actions?.FindAction("Player/ZoomIn") : null;
            view.ZoomOut = owner != null ? owner.actions?.FindAction("Player/ZoomOut") : null;
        }
        view.DefaultSize = orthographicSize;
        view.Output.rect = viewport;
        if (view.FocusTarget == null && !view.RestoringZoom) ApplyZoom(view, GetZoomScale(owner));
        UpdatePanDamping(view);
        view.Framing.Configure(view.Output, confineToLevel && view.FocusTarget == null ? levelLayout : null, snapToOutputPixels);
        Transform target = FollowTarget(view);
        view.Tracking.Follow = target;
        view.Tracking.enabled = target != null;
        view.Brain.enabled = target != null;
        view.Output.enabled = target != null;
    }

    private View CreateView(Camera output, OutputChannels channel)
    {
        var brain = output.GetComponent<CinemachineBrain>();
        if (brain == null) brain = output.gameObject.AddComponent<CinemachineBrain>();
        brain.ChannelMask = channel;
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);

        var trackingObject = new GameObject(output.name + " Tracking");
        trackingObject.transform.SetParent(transform, false);
        trackingObject.transform.SetPositionAndRotation(output.transform.position, output.transform.rotation);
        var tracking = trackingObject.AddComponent<CinemachineCamera>();
        tracking.Lens = LensSettings.FromCamera(output);
        tracking.OutputChannel = channel;
        var composer = trackingObject.AddComponent<CinemachinePositionComposer>();
        composer.CameraDistance = Mathf.Abs(output.transform.position.z);
        return new View
        {
            Output = output,
            Brain = brain,
            Tracking = tracking,
            Composer = composer,
            Framing = trackingObject.AddComponent<LevelCameraFraming>()
        };
    }
}
