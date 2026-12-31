using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
public sealed class NewToadPopup : MonoBehaviour
{
    [SerializeField] private TMP_Text toadName;
    [SerializeField] private Image toadImage;
    [SerializeField] private Material paletteMaterial;
    [SerializeField, Min(0.1f)] private float visibleDuration = 3.5f;
    [SerializeField] private string discoveryHeading;

    private Material palette;
    private Sequence popupTween;

    internal RectTransform Rect => (RectTransform)transform;

    internal void Populate(FrogData data, FrogSize size, Sprite sprite)
    {
        if (paletteMaterial != null && data.palette != null)
        {
            palette = new Material(paletteMaterial);
            palette.SetColor("_GreenReplacement", data.palette.body);
            palette.SetColor("_BlueReplacement", data.palette.bodyDetail);
            palette.SetColor("_YellowReplacement", data.palette.belly);
            palette.SetColor("_WhiteReplacement", data.palette.eyes);
            palette.SetColor("_RedReplacement", data.palette.pupils);
            palette.SetColor("_BlackReplacement", data.palette.outline);
            toadImage.material = palette;
        }
        PopulateVisuals($"{size} {data.ToadName}", RarityColor(data.rarity), sprite);
    }

    internal void PopulateDuck(string duckName, Sprite icon, DuckPalette duckPalette)
    {
        if (paletteMaterial != null && duckPalette != null)
        {
            palette = new Material(paletteMaterial);
            duckPalette.Apply(palette.SetColor);
            toadImage.material = palette;
        }
        PopulateVisuals($"<size=55%><color=#FBB954>{discoveryHeading}</color></size>\n{duckName}",
            new Color32(0xc7, 0xdc, 0xd0, 0xff), icon);
    }

    private void PopulateVisuals(string title, Color32 color, Sprite sprite)
    {
        toadName.text = title;
        toadName.color = color;
        toadName.textWrappingMode = TextWrappingModes.NoWrap;
        toadImage.sprite = sprite;
        toadImage.enabled = sprite != null;
        toadImage.preserveAspect = true;
        Vector3 imageScale = toadImage.rectTransform.localScale;
        imageScale.x = Mathf.Abs(imageScale.x);
        toadImage.rectTransform.localScale = imageScale;
        foreach (var graphic in GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
        var group = GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        group.alpha = 1f;
        Rect.anchorMin = Rect.anchorMax = Rect.pivot = Vector2.zero;
        Rect.anchoredPosition = Vector2.zero;
        LayoutRebuilder.ForceRebuildLayoutImmediate(Rect);
    }

    internal static Color32 RarityColor(FrogRarity rarity) => rarity switch
    {
        FrogRarity.Uncommon => new Color32(0x91, 0xdb, 0x69, 0xff),
        FrogRarity.Rare => new Color32(0x8f, 0xd3, 0xff, 0xff),
        FrogRarity.Legendary => new Color32(0xfb, 0xb9, 0x54, 0xff),
        _ => new Color32(0xc7, 0xdc, 0xd0, 0xff)
    };

    internal void Play(float leftInset, Action completed)
    {
        // Account for the stretched and tilted panel so its right edge starts outside the viewport.
        float offscreenX = -leftInset - Rect.rect.width * 1.2f - Rect.rect.height * 0.15f - 8f;
        Rect.anchoredPosition = new Vector2(offscreenX, 0f);
        Rect.localScale = new Vector3(1.2f, 0.75f, 1f);
        Rect.localRotation = Quaternion.Euler(0f, 0f, 7f);
        popupTween = DOTween.Sequence().SetUpdate(true)
            .Append(SlideTo(0f, 0.48f).SetEase(Ease.OutBack, 1.15f))
            .Join(Rect.DOScale(new Vector3(0.88f, 1.16f, 1f), 0.17f).SetEase(Ease.OutQuad))
            .Join(Rect.DOLocalRotate(new Vector3(0f, 0f, -5f), 0.17f))
            .Insert(0.17f, Rect.DOScale(new Vector3(1.07f, 0.94f, 1f), 0.15f))
            .Insert(0.17f, Rect.DOLocalRotate(new Vector3(0f, 0f, 3f), 0.15f))
            .Insert(0.32f, Rect.DOScale(Vector3.one, 0.2f).SetEase(Ease.OutSine))
            .Insert(0.32f, Rect.DOLocalRotate(Vector3.zero, 0.2f).SetEase(Ease.OutBack))
            .AppendInterval(visibleDuration)
            .Append(SlideTo(offscreenX, 0.25f).SetEase(Ease.InQuad))
            .Join(DOTween.To(() => GetComponent<CanvasGroup>().alpha,
                value => GetComponent<CanvasGroup>().alpha = value, 0f, 0.2f))
            .OnComplete(() => completed?.Invoke());
    }

    private Tween SlideTo(float x, float duration) => DOTween.To(() => Rect.anchoredPosition,
        value => Rect.anchoredPosition = value, new Vector2(x, 0f), duration);

    private void OnDisable() => popupTween?.Kill();

    private void OnDestroy()
    {
        popupTween?.Kill();
        if (palette == null) return;
        if (Application.isPlaying) Destroy(palette);
        else DestroyImmediate(palette);
    }
}
