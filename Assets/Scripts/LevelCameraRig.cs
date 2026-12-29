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
    private View secondary;
    private Vector3 overviewPosition;
    private Quaternion overviewRotation;
    private float overviewSize;
    private bool refreshRequested;
    private RectTransform divider;
    private int primaryPromptLayer;
    private int secondaryPromptLayer;

    internal Canvas SharedHud => sharedHud;

    internal bool TryGetPlayerView(int index, out Camera output, out PlayerInput owner)
    {
        var view = index == 0 ? primary : index == 1 ? secondary : null;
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
        var view = primary?.Owner == player ? primary : secondary?.Owner == player ? secondary : null;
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
        var view = primary?.Owner == player ? primary : secondary?.Owner == player ? secondary : null;
        if (player == null || view == null || view.Tracking == null) return;
        view.FocusTarget = null;
        view.RestoringZoom = true;
        view.FocusZoomVelocity = 0f;
        view.Framing.BeginFocusTransition(focusPanDamping);
        UpdatePanDamping(view);
        view.Tracking.Follow = player.transform;
        view.Framing.Configure(view.Output, confineToLevel ? levelLayout : null, snapToOutputPixels);
    }

    private void Awake()
    {
        if (players == null || primaryCamera == null || secondaryCamera == null || primaryCamera == secondaryCamera)
        {
            Debug.LogError("Assign the level's PlayerInputManager and two different output cameras.", this);
            enabled = false;
            return;
        }

        overviewPosition = primaryCamera.transform.position;
        overviewRotation = primaryCamera.transform.rotation;
        overviewSize = primaryCamera.orthographicSize;
        primaryPromptLayer = LayerMask.NameToLayer("Primary Player Prompts");
        secondaryPromptLayer = LayerMask.NameToLayer("Secondary Player Prompts");
        primaryCamera.cullingMask = (primaryCamera.cullingMask | (1 << primaryPromptLayer)) & ~(1 << secondaryPromptLayer);
        secondaryCamera.cullingMask = (secondaryCamera.cullingMask | (1 << secondaryPromptLayer)) & ~(1 << primaryPromptLayer);
        primary = CreateView(primaryCamera, OutputChannels.Channel01);
        secondary = CreateView(secondaryCamera, OutputChannels.Channel02);
        if (sharedHud != null)
        {
            var dividerObject = new GameObject("Split Screen Divider", typeof(RectTransform), typeof(Image));
            dividerObject.layer = sharedHud.gameObject.layer;
            divider = (RectTransform)dividerObject.transform;
            divider.SetParent(sharedHud.transform, false);
            divider.SetAsFirstSibling();
            var image = dividerObject.GetComponent<Image>();
            image.raycastTarget = false;
            image.color = dividerColor;
            dividerObject.SetActive(false);
        }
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
        if (secondaryCamera != null && secondary?.Tracking != null)
            ApplyView(secondary, null, FullScreen, splitOrthographicSize);
        if (primaryCamera != null && primary?.Tracking != null)
            ShowOverview();
        if (divider != null)
            divider.gameObject.SetActive(false);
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
        UpdateZoom(primary);
        UpdateZoom(secondary);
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
        if (view.Owner == null || !view.Owner.inputIsActive || view.Owner.hasMissingRequiredDevices || PlayerMapOverlay.BlocksGameplay(view.Owner))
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

        if (divider != null && divider.gameObject.activeSelf && sharedHud != null)
        {
            float width = dividerPixels / Mathf.Max(0.01f, sharedHud.scaleFactor);
            var size = layout == SplitLayout.SideBySide ? new Vector2(width, 0f) : new Vector2(0f, width);
            if (divider.sizeDelta != size) divider.sizeDelta = size;
        }
    }

    private void RefreshViews(PlayerInput leaving = null)
    {
        // The scene may destroy a camera before PlayerInputManager sends its final leave event.
        if (primaryCamera == null || secondaryCamera == null || primary?.Tracking == null || secondary?.Tracking == null)
            return;

        PlayerInput first = null;
        PlayerInput second = null;
        foreach (var player in PlayerInput.all)
        {
            if (player == leaving || player.gameObject.scene != gameObject.scene) continue;
            if (first == null || player.playerIndex < first.playerIndex)
            {
                second = first;
                first = player;
            }
            else if (second == null || player.playerIndex < second.playerIndex)
                second = player;
        }

        if (first != null && first.TryGetComponent<PlayerInteractionPrompts>(out var firstPrompts))
            firstPrompts.SetViewLayer(primaryPromptLayer);
        if (second != null && second.TryGetComponent<PlayerInteractionPrompts>(out var secondPrompts))
            secondPrompts.SetViewLayer(secondaryPromptLayer);

        bool split = splitScreen && second != null;
        Rect firstRect = FullScreen;
        Rect secondRect = FullScreen;
        if (split)
        {
            if (layout == SplitLayout.SideBySide)
            {
                firstRect = new Rect(0f, 0f, 0.5f, 1f);
                secondRect = new Rect(0.5f, 0f, 0.5f, 1f);
            }
            else
            {
                firstRect = new Rect(0f, 0.5f, 1f, 0.5f);
                secondRect = new Rect(0f, 0f, 1f, 0.5f);
            }
        }

        ApplyView(secondary, split ? second : null, secondRect, splitOrthographicSize);
        UpdateDivider(split);
        if (first != null)
            ApplyView(primary, first, firstRect, split ? splitOrthographicSize : soloOrthographicSize);
        else
            ShowOverview();
    }

    private void UpdateDivider(bool split)
    {
        if (divider == null) return;
        divider.gameObject.SetActive(split && dividerPixels > 0f);
        bool vertical = layout == SplitLayout.SideBySide;
        divider.anchorMin = vertical ? new Vector2(0.5f, 0f) : new Vector2(0f, 0.5f);
        divider.anchorMax = vertical ? new Vector2(0.5f, 1f) : new Vector2(1f, 0.5f);
        divider.anchoredPosition = Vector2.zero;
        divider.GetComponent<Image>().color = dividerColor;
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
            view.ZoomIn = owner != null ? owner.actions?.FindAction("Player/ZoomIn") : null;
            view.ZoomOut = owner != null ? owner.actions?.FindAction("Player/ZoomOut") : null;
        }
        view.DefaultSize = orthographicSize;
        view.Output.rect = viewport;
        if (view.FocusTarget == null && !view.RestoringZoom) ApplyZoom(view, GetZoomScale(owner));
        UpdatePanDamping(view);
        view.Framing.Configure(view.Output, confineToLevel && view.FocusTarget == null ? levelLayout : null, snapToOutputPixels);
        Transform target = view.FocusTarget != null ? view.FocusTarget : owner != null ? owner.transform : null;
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
