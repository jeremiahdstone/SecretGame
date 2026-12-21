using DG.Tweening;
using UnityEngine;

public partial class StealthEnemyAI
{
    [Header("Detection bar")]
    [SerializeField] private bool showDetectionBar = true;
    [SerializeField] private Vector3 detectionBarOffset = new Vector3(0f, 1.1f, -0.1f);
    [SerializeField] private Vector2 detectionBarSize = new Vector2(0.75f, 0.25f);
    [SerializeField] private Color detectionBarBackground = new Color(0.16f, 0.12f, 0.1f, 0.9f);
    [SerializeField] private Color detectionBarLowColor = new Color(1f, 0.85f, 0.25f);
    [SerializeField] private Color detectionBarHighColor = new Color(1f, 0.25f, 0.2f);
    [SerializeField, Min(0f)] private float detectionBarPopupDuration = 0.08f;
    [SerializeField, Range(1f, 1.5f)] private float detectionBarPopupPeakScale = 1.15f;

    private Transform detectionBarRoot;
    private SpriteRenderer detectionBarTrack;
    private SpriteRenderer detectionBarFill;
    private Sprite detectionBarSprite;
    private SpriteRenderer detectionBarOwnerSprite;
    private Sequence detectionBarPopupTween;

    private void LateUpdate()
    {
        UpdateDetectionBar();
        if (activeReaction != null)
            PositionReaction();
    }

    private void UpdateDetectionBar()
    {
        bool visible = showDetectionBar && Suspicion > 0f && CurrentState != State.Incapacitated;
        if (!visible)
        {
            if (detectionBarRoot != null && detectionBarRoot.gameObject.activeSelf)
            {
                detectionBarPopupTween?.Kill();
                detectionBarPopupTween = null;
                detectionBarRoot.gameObject.SetActive(false);
            }
            return;
        }
        bool appearing = detectionBarRoot == null || !detectionBarRoot.gameObject.activeSelf;
        EnsureDetectionBar();
        detectionBarRoot.gameObject.SetActive(true);
        if (appearing)
            PlayDetectionBarPopup();
        detectionBarRoot.localPosition = detectionBarOffset;
        float pixelsPerUnit = detectionBarOwnerSprite != null && detectionBarOwnerSprite.sprite != null
            ? detectionBarOwnerSprite.sprite.pixelsPerUnit : 16f;
        float border = 1f / Mathf.Max(1f, pixelsPerUnit);
        // Size the frame in whole art pixels, with two pixels of interior height.
        float width = Mathf.Max(3f, Mathf.Round(detectionBarSize.x / border)) * border;
        float height = Mathf.Max(4f, Mathf.Round(detectionBarSize.y / border)) * border;
        float innerWidth = width - border * 2f;
        float fillWidth = innerWidth * Mathf.Clamp01(Suspicion);
        detectionBarTrack.transform.localScale = new Vector3(width, height, 1f);
        detectionBarTrack.color = detectionBarBackground;
        detectionBarFill.transform.localScale = new Vector3(fillWidth, height - border * 2f, 1f);
        detectionBarFill.transform.localPosition = new Vector3((fillWidth - innerWidth) * 0.5f, 0f, -0.01f);
        detectionBarFill.color = Color.Lerp(detectionBarLowColor, detectionBarHighColor, Suspicion);
        if (detectionBarOwnerSprite != null)
        {
            detectionBarTrack.sortingLayerID = detectionBarOwnerSprite.sortingLayerID;
            detectionBarFill.sortingLayerID = detectionBarOwnerSprite.sortingLayerID;
            detectionBarTrack.sortingOrder = detectionBarOwnerSprite.sortingOrder + 10;
            detectionBarFill.sortingOrder = detectionBarOwnerSprite.sortingOrder + 11;
        }
    }

    private void PlayDetectionBarPopup()
    {
        detectionBarPopupTween?.Kill();
        detectionBarRoot.localScale = Vector3.zero;
        float duration = detectionBarPopupDuration;
        if (duration <= 0f)
        {
            detectionBarRoot.localScale = Vector3.one;
            return;
        }
        detectionBarPopupTween = DOTween.Sequence()
            .SetTarget(detectionBarRoot)
            .Append(detectionBarRoot.DOScale(detectionBarPopupPeakScale, duration * 0.4f).SetEase(Ease.OutCubic))
            .Append(detectionBarRoot.DOScale(Vector3.one, duration * 0.6f).SetEase(Ease.OutCubic))
            .OnComplete(() => detectionBarPopupTween = null);
    }

    private void EnsureDetectionBar()
    {
        if (detectionBarRoot != null)
            return;
        // A tiny runtime sprite keeps this temporary display independent of Canvas/UI setup.
        detectionBarSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f),
            new Vector2(0.5f, 0.5f), 1f);
        detectionBarSprite.name = "Enemy Detection Bar";
        detectionBarOwnerSprite = GetComponent<SpriteRenderer>();
        detectionBarRoot = new GameObject("Detection Bar").transform;
        detectionBarRoot.SetParent(transform, false);
        detectionBarTrack = CreateDetectionBarPart("Background");
        detectionBarFill = CreateDetectionBarPart("Fill");
    }

    private SpriteRenderer CreateDetectionBarPart(string partName)
    {
        var part = new GameObject(partName);
        part.layer = gameObject.layer;
        part.transform.SetParent(detectionBarRoot, false);
        var renderer = part.AddComponent<SpriteRenderer>();
        renderer.sprite = detectionBarSprite;
        return renderer;
    }
}
