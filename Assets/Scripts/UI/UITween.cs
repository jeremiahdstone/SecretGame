using UnityEngine;
using DG.Tweening;

public enum UITweenDirection
{
    Top,
    Bottom,
    Left,
    Right
}

[DisallowMultipleComponent, RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
public class UITween : MonoBehaviour
{
    [Header("Direction")]
    public UITweenDirection direction = UITweenDirection.Top;

    [Tooltip("Distance from the visible position to the hidden position.")]
    [SerializeField, Min(0f)] private float offscreenDistance = 800f;

    [Header("Open Tween")]
    [Min(0f)] public float showDuration = 0.4f;
    [SerializeField] private Ease showEase = Ease.OutCubic;

    [Header("Hide Tween")]
    [SerializeField, Min(0f)] private float hideDuration = 0.25f;
    [SerializeField] private Ease hideEase = Ease.InCubic;

    [Header("Behavior")]
    [SerializeField] private bool showOnEnable = true;
    [SerializeField] private bool ShowOnAwake;
    [SerializeField] private bool useUnscaledTime = true;
    [SerializeField] private bool disableAfterHiding = true;

    private enum Visibility { Hidden, Showing, Visible, Hiding }

    private RectTransform rectTransform;
    private CanvasGroup canvasGroup;
    private Vector2 visiblePosition;
    private float visibleAlpha;
    private bool visibleInteractable;
    private bool visibleBlocksRaycasts;
    private Tween activeTween;
    private Visibility visibility;
    private bool hasEnabled;

    internal bool UsePauseSounds { get; set; }

    public bool IsHiding() => visibility == Visibility.Hiding;

    internal void CopyPresentationFrom(UITween source)
    {
        source.Initialize();
        Initialize();
        visiblePosition = source.visiblePosition;
        visibleAlpha = source.visibleAlpha;
        visibleInteractable = source.visibleInteractable;
        visibleBlocksRaycasts = source.visibleBlocksRaycasts;
        HideImmediately();
    }

    // Runtime panels can size their travel to their own viewport before showing.
    public void ConfigureSlide(UITweenDirection from, float distance, float showSeconds, float hideSeconds)
    {
        direction = from;
        offscreenDistance = Mathf.Max(0f, distance);
        showDuration = Mathf.Max(0f, showSeconds);
        hideDuration = Mathf.Max(0f, hideSeconds);
        if (rectTransform != null && visibility == Visibility.Hidden)
            rectTransform.anchoredPosition = HiddenPosition;
    }

    private Vector2 HiddenPosition => visiblePosition + offscreenDistance * (direction switch
    {
        UITweenDirection.Top => Vector2.up,
        UITweenDirection.Bottom => Vector2.down,
        UITweenDirection.Left => Vector2.left,
        UITweenDirection.Right => Vector2.right,
        _ => Vector2.zero
    });

    private void Awake() => Initialize();

    private void OnEnable()
    {
        Initialize();
        bool autoShow = showOnEnable || (!hasEnabled && ShowOnAwake);
        hasEnabled = true;

        if (visibility == Visibility.Showing || (visibility == Visibility.Hidden && autoShow))
            Animate(true);
    }

    public void Show()
    {
        Initialize();
        if (visibility == Visibility.Visible || visibility == Visibility.Showing) return;

        visibility = Visibility.Showing;
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);
        else if (isActiveAndEnabled)
            Animate(true);
    }

    public void Hide()
    {
        Initialize();
        if (visibility == Visibility.Hidden || visibility == Visibility.Hiding) return;
        if (isActiveAndEnabled)
            Animate(false);
        else
            HideImmediately();
    }

    public void Toggle()
    {
        if (visibility == Visibility.Hidden || visibility == Visibility.Hiding)
            Show();
        else
            Hide();
    }

    public void ShowImmediately()
    {
        Initialize();
        ApplyVisibility(true);
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);
    }

    public void HideImmediately()
    {
        Initialize();
        ApplyVisibility(false);
        if (disableAfterHiding && gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    private void Initialize()
    {
        if (rectTransform != null) return;

        rectTransform = GetComponent<RectTransform>();
        canvasGroup = GetComponent<CanvasGroup>();
        visiblePosition = rectTransform.anchoredPosition;
        visibleAlpha = canvasGroup.alpha;
        visibleInteractable = canvasGroup.interactable;
        visibleBlocksRaycasts = canvasGroup.blocksRaycasts;
        ApplyVisibility(false);
    }

    private void Animate(bool show)
    {
        activeTween?.Kill();
        UIAudio.PlayMenu(show, UsePauseSounds);
        float duration = show ? showDuration : hideDuration;
        if (duration <= 0f)
        {
            FinishAnimation(show);
            return;
        }

        visibility = show ? Visibility.Showing : Visibility.Hiding;
        canvasGroup.alpha = visibleAlpha;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        // Use DOTween's core API so this works inside the runtime assembly.
        activeTween = DOTween.To(() => rectTransform.anchoredPosition,
                position => rectTransform.anchoredPosition = position,
                show ? visiblePosition : HiddenPosition, duration)
            .SetEase(show ? showEase : hideEase)
            .SetUpdate(useUnscaledTime)
            .SetRecyclable(false)
            .OnComplete(() => FinishAnimation(show));
    }

    private void FinishAnimation(bool show)
    {
        activeTween = null;
        if (show)
            ApplyVisibility(true);
        else
            HideImmediately();
    }

    private void ApplyVisibility(bool show)
    {
        activeTween?.Kill();
        activeTween = null;
        visibility = show ? Visibility.Visible : Visibility.Hidden;
        rectTransform.anchoredPosition = show ? visiblePosition : HiddenPosition;
        canvasGroup.alpha = show ? visibleAlpha : 0f;
        canvasGroup.interactable = show && visibleInteractable;
        canvasGroup.blocksRaycasts = show && visibleBlocksRaycasts;
    }

    private void OnDisable()
    {
        if (rectTransform != null)
            ApplyVisibility(false);
    }
}
