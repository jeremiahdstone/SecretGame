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
    [SerializeField, Min(0f)] private float damping = 0.12f;
    [SerializeField] private bool confineToLevel = true;
    [SerializeField] private bool snapToOutputPixels = true;
    [SerializeField, Min(0f)] private float dividerPixels = 4f;
    [SerializeField] private Color dividerColor = new Color32(18, 15, 25, 255);

    private static readonly Rect FullScreen = new Rect(0f, 0f, 1f, 1f);
    private View primary;
    private View secondary;
    private Vector3 overviewPosition;
    private Quaternion overviewRotation;
    private float overviewSize;
    private bool refreshRequested;
    private RectTransform divider;

    private sealed class View
    {
        internal Camera Output;
        internal CinemachineBrain Brain;
        internal CinemachineCamera Tracking;
        internal CinemachinePositionComposer Composer;
        internal LevelCameraFraming Framing;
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
    private void OnPlayerLeft(PlayerInput player) => RefreshViews(player);

    private void OnValidate() => refreshRequested = true;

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

        ApplyView(secondary, split ? second.transform : null, secondRect, splitOrthographicSize);
        UpdateDivider(split);
        if (first != null)
            ApplyView(primary, first.transform, firstRect, split ? splitOrthographicSize : soloOrthographicSize);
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

    private void ApplyView(View view, Transform target, Rect viewport, float orthographicSize)
    {
        if (view.Tracking.Follow != target || view.Output.rect != viewport)
            view.Tracking.PreviousStateIsValid = false;

        view.Output.rect = viewport;
        var lens = view.Tracking.Lens;
        lens.OrthographicSize = orthographicSize;
        view.Tracking.Lens = lens;
        view.Composer.Damping = new Vector3(damping, damping, 0f);
        view.Framing.Configure(view.Output, confineToLevel ? levelLayout : null, snapToOutputPixels);
        view.Tracking.Follow = target;
        view.Tracking.enabled = target != null;
        view.Brain.enabled = target != null;
        view.Output.orthographicSize = orthographicSize;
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
