using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(Button))]
public class ButtonTween : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler,
    ISelectHandler, IDeselectHandler, ISubmitHandler
{
    [Header("Hover")]
    [SerializeField, Min(0f)] private float hoverScale = 1.08f;
    [SerializeField, Min(0f)] private float hoverDuration = 0.18f;
    [SerializeField] private Ease hoverEase = Ease.OutBack;

    [Header("Click")]
    [SerializeField, Min(0f)] private float pressedScale = 0.9f;
    [SerializeField, Min(0f)] private float pressDuration = 0.08f;
    [SerializeField, Min(0f)] private float releaseDuration = 0.2f;
    [SerializeField] private Ease pressEase = Ease.OutCubic;
    [SerializeField] private Ease releaseEase = Ease.OutBack;

    [Header("Click Jolt")]
    [SerializeField, Min(0f)] private float joltStrength = 4f;
    [SerializeField, Min(0f)] private float joltDuration = 0.18f;
    [SerializeField, Min(1)] private int joltVibrato = 8;

    [Header("Behavior")]
    [SerializeField] private bool useUnscaledTime = true;

    private Button button;
    private RectTransform rectTransform;
    private Vector3 normalScale;
    private Quaternion normalRotation;
    private Tween scaleTween;
    private Tween rotationTween;
    private bool isHovered;
    private bool isSelected;
    private int? pressingPointer;
    private bool wasInteractable;

    private bool CanAnimate => isActiveAndEnabled && button.isActiveAndEnabled && button.IsInteractable();
    private Vector3 RestScale => normalScale * (isHovered || isSelected ? hoverScale : 1f);

    private void Awake()
    {
        button = GetComponent<Button>();
        rectTransform = (RectTransform)transform;
        normalScale = rectTransform.localScale;
        normalRotation = rectTransform.localRotation;
    }

    private void OnEnable()
    {
        isSelected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
        wasInteractable = CanAnimate;
        if (isSelected) UpdateRestScale();
    }

    private void Update()
    {
        bool interactable = CanAnimate;
        if (interactable == wasInteractable) return;

        wasInteractable = interactable;
        if (interactable)
            UpdateRestScale();
        else
            ResetVisuals();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovered = true;
        UpdateRestScale();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        UpdateRestScale();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!CanAnimate || pressingPointer.HasValue || eventData.button != PointerEventData.InputButton.Left)
            return;

        pressingPointer = eventData.pointerId;
        AnimateScale(normalScale * pressedScale, pressDuration, pressEase);
        Jolt();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (pressingPointer != eventData.pointerId || eventData.button != PointerEventData.InputButton.Left)
            return;

        pressingPointer = null;
        if (CanAnimate)
            AnimateScale(RestScale, releaseDuration, releaseEase);
        else
            ResetVisuals();
    }

    public void OnSelect(BaseEventData eventData)
    {
        isSelected = true;
        UpdateRestScale();
    }

    public void OnDeselect(BaseEventData eventData)
    {
        isSelected = false;
        UpdateRestScale();
    }

    public void OnSubmit(BaseEventData eventData)
    {
        if (!CanAnimate || pressingPointer.HasValue) return;

        scaleTween?.Kill();
        scaleTween = DOTween.Sequence()
            .Append(rectTransform.DOScale(normalScale * pressedScale, pressDuration).SetEase(pressEase))
            .Append(rectTransform.DOScale(RestScale, releaseDuration).SetEase(releaseEase))
            .SetUpdate(useUnscaledTime)
            .SetRecyclable(false);
        Jolt();
    }

    private void UpdateRestScale()
    {
        if (CanAnimate && !pressingPointer.HasValue)
            AnimateScale(RestScale, hoverDuration, isHovered || isSelected ? hoverEase : Ease.OutCubic);
    }

    private void AnimateScale(Vector3 target, float duration, Ease ease)
    {
        scaleTween?.Kill();
        scaleTween = rectTransform.DOScale(target, duration)
            .SetEase(ease)
            .SetUpdate(useUnscaledTime)
            .SetRecyclable(false);
    }

    private void Jolt()
    {
        rotationTween?.Kill();
        rectTransform.localRotation = normalRotation;
        if (joltDuration > 0f && joltStrength > 0f)
            rotationTween = rectTransform.DOShakeRotation(joltDuration, new Vector3(0f, 0f, joltStrength),
                    joltVibrato, 45f, true)
                .SetUpdate(useUnscaledTime)
                .SetRecyclable(false);
    }

    private void ResetVisuals()
    {
        pressingPointer = null;
        scaleTween?.Kill();
        rotationTween?.Kill();
        rectTransform.localScale = normalScale;
        rectTransform.localRotation = normalRotation;
    }

    private void OnDisable()
    {
        ResetVisuals();
        isHovered = false;
        isSelected = false;
    }
}
