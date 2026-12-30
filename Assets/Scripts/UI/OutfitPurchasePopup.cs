using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
public sealed class OutfitPurchasePopup : MonoBehaviour
{
    [SerializeField] private TMP_Text costLabel;
    [SerializeField] private TMP_Text outfitName;
    [SerializeField] private TMP_Text outfitDescription;
    [SerializeField] private TMP_Text purchaseLabel;
    [SerializeField] private Image purchaseGlyph;

    private static readonly Color32 Affordable = new Color32(0xfb, 0xb9, 0x54, 255);
    private static readonly Color32 Unaffordable = new Color32(0xe8, 0x3b, 0x3b, 255);

    private RectTransform panel, viewport, frame;
    private CanvasGroup group;
    private Vector2 rest, hidden;
    private Vector2 authoredPosition;
    private float authoredHeight;
    private Tween motion;
    private int? displayedPrice;

    internal bool Ready { get; private set; }

    internal static OutfitPurchasePopup Create(OutfitPurchasePopup template, Canvas hud)
    {
        var viewport = new GameObject("Outfit Purchase Viewport", typeof(RectTransform), typeof(RectMask2D))
            .GetComponent<RectTransform>();
        viewport.SetParent(hud.transform, false);
        viewport.gameObject.layer = hud.gameObject.layer;
        var frame = new GameObject("Popup Frame", typeof(RectTransform)).GetComponent<RectTransform>();
        frame.SetParent(viewport, false);
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0f);
        frame.sizeDelta = Vector2.zero;

        var popup = Instantiate(template, frame);
        popup.viewport = viewport;
        popup.frame = frame;
        popup.panel = (RectTransform)popup.transform;
        popup.group = popup.GetComponent<CanvasGroup>();
        popup.authoredPosition = popup.panel.anchoredPosition;
        popup.authoredHeight = popup.panel.rect.height;
        popup.SetDetails(null);
        popup.panel.anchoredPosition = popup.hidden;
        popup.group.alpha = 0f;
        popup.group.blocksRaycasts = false;
        popup.group.interactable = false;
        return popup;
    }

    internal void FitViewport(Rect rect)
    {
        viewport.anchorMin = rect.min;
        viewport.anchorMax = rect.max;
        viewport.offsetMin = viewport.offsetMax = Vector2.zero;
        float horizontal = viewport.rect.width * 0.9f / panel.rect.width;
        float vertical = viewport.rect.height * 0.4f / panel.rect.height;
        frame.localScale = Vector3.one * Mathf.Min(1f, Mathf.Min(horizontal, vertical));
    }

    internal void Show(OutfitData outfit, int price, bool canAfford, PlayerInteractionPrompts prompts, InputAction purchase)
    {
        Ready = false;
        motion?.Kill();
        SetDetails(outfit);
        SetPrice(price, canAfford);
        Sprite icon = null;
        string binding = null;
        if (prompts != null) prompts.TryGetBindingHint(purchase, out icon, out binding);
        purchaseGlyph.sprite = icon;
        purchaseGlyph.gameObject.SetActive(icon != null);
        purchaseLabel.enableAutoSizing = icon == null && binding != null;
        purchaseLabel.text = icon != null || binding == null ? "PURCHASE" : $"{binding}  PURCHASE";

        panel.anchoredPosition = hidden;
        panel.localScale = new Vector3(1.16f, 0.76f, 1f);
        panel.localRotation = Quaternion.Euler(0f, 0f, -5f);
        group.alpha = 1f;
        motion = DOTween.Sequence().SetUpdate(true).SetRecyclable(false)
            .Append(MoveTo(rest, 0.37f).SetEase(Ease.OutBack))
            .Join(panel.DOScale(new Vector3(0.91f, 1.12f, 1f), 0.16f))
            .Join(panel.DOLocalRotate(Vector3.forward * 4f, 0.16f))
            .Insert(0.16f, panel.DOScale(new Vector3(1.06f, 0.95f, 1f), 0.12f))
            .Insert(0.16f, panel.DOLocalRotate(Vector3.back * 2f, 0.12f))
            .Insert(0.28f, panel.DOScale(Vector3.one, 0.14f))
            .Insert(0.28f, panel.DOLocalRotate(Vector3.zero, 0.14f))
            .OnComplete(() => Ready = true);
    }

    private void SetDetails(OutfitData outfit)
    {
        outfitName.text = outfit?.displayName ?? string.Empty;
        outfitDescription.text = outfit?.description ?? string.Empty;
        bool hasDescription = !string.IsNullOrWhiteSpace(outfitDescription.text);
        outfitDescription.gameObject.SetActive(hasDescription);
        float removedHeight = hasDescription ? 0f : outfitDescription.rectTransform.sizeDelta.y;
        float height = authoredHeight - removedHeight;
        panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        rest = authoredPosition - Vector2.up * (removedHeight * panel.pivot.y);
        hidden = new Vector2(rest.x, -height - 32f);
    }

    internal void SetPrice(int price, bool canAfford)
    {
        if (displayedPrice != price)
        {
            costLabel.text = $"${price}";
            displayedPrice = price;
        }
        costLabel.color = canAfford ? Affordable : Unaffordable;
    }

    internal void Reject()
    {
        motion?.Kill();
        panel.localRotation = Quaternion.identity;
        motion = panel.DOPunchRotation(Vector3.forward * 9f, 0.32f, 7, 0.7f).SetUpdate(true).SetRecyclable(false);
    }

    internal void Hide(bool remove = false)
    {
        Ready = false;
        motion?.Kill();
        motion = DOTween.Sequence().SetUpdate(true).SetRecyclable(false)
            .Append(MoveTo(hidden, 0.17f).SetEase(Ease.InQuad))
            .Join(DOTween.To(() => group.alpha, alpha => group.alpha = alpha, 0f, 0.17f))
            .OnComplete(() =>
            {
                if (remove && viewport != null) Destroy(viewport.gameObject);
            });
    }

    private Tween MoveTo(Vector2 position, float duration) => DOTween.To(() => panel.anchoredPosition,
        value => panel.anchoredPosition = value, position, duration);

    private void OnDestroy() => motion?.Kill();
}
