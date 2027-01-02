using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent, RequireComponent(typeof(Collider2D))]
public sealed class DuckShopProp : MonoBehaviour
{
    [SerializeField] private DuckShop shop;
    [SerializeField] private Transform discoveryMarker;
    [SerializeField, Min(.1f)] private float interactionRange = .9f;
    private static DuckShopProp active;
    private Collider2D interactionCollider;
    private Vector3 restScale;
    private Sequence bounce;
    private Tween markerBob;
    private Vector3 markerRest;
    private DuckCatalog catalog;

    private void Awake()
    {
        interactionCollider = GetComponent<Collider2D>();
        restScale = transform.localScale;
        if (discoveryMarker != null) markerRest = discoveryMarker.localPosition;
        catalog = DuckCatalog.Load();
    }

    private void OnEnable()
    {
        active = this;
        DuckCatalog.DiscoveriesChanged += RefreshDiscoveryMarker;
        RefreshDiscoveryMarker();
    }

    private void RefreshDiscoveryMarker()
    {
        if (discoveryMarker == null) return;
        bool show = catalog != null && catalog.HasUnviewed;
        discoveryMarker.gameObject.SetActive(show);
        if (show)
        {
            if (markerBob == null)
                markerBob = discoveryMarker.DOLocalMoveY(markerRest.y + .16f, .65f)
                    .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true);
            return;
        }
        markerBob?.Kill();
        markerBob = null;
        discoveryMarker.localPosition = markerRest;
    }

    private void OnDisable()
    {
        if (active == this) active = null;
        DuckCatalog.DiscoveriesChanged -= RefreshDiscoveryMarker;
        markerBob?.Kill();
        markerBob = null;
        if (discoveryMarker != null) discoveryMarker.localPosition = markerRest;
        bounce?.Kill();
        transform.localScale = restScale;
    }

    internal static DuckShopProp FindTarget(PlayerInput player, Vector2 origin)
    {
        if (active == null || player == null || active.gameObject.scene != player.gameObject.scene ||
            GameMenu.BlocksGameplay || FadeHandler.IsTransitioning || LocalMultiplayer.IsChoosingCharacter)
            return null;
        var point = active.interactionCollider.ClosestPoint(origin);
        return (point - origin).sqrMagnitude <= active.interactionRange * active.interactionRange &&
            CarryPlacement.CanReach(origin, point, Physics2D.DefaultRaycastLayers, active.interactionCollider) ? active : null;
    }

    internal void Interact(PlayerInput player)
    {
        if (bounce != null && bounce.IsActive()) return;
        var control = player.actions.FindAction("Player/Interact")?.activeControl;
        if (!shop.Open(player)) return;
        shop.SetOpeningControl(control);
        UIAudio.PlayBigPress();
        bounce = DOTween.Sequence().SetUpdate(true)
            .Append(transform.DOScale(Vector3.Scale(restScale, new Vector3(1.08f, .92f, 1f)), .06f))
            .Append(transform.DOScale(Vector3.Scale(restScale, new Vector3(.96f, 1.06f, 1f)), .07f))
            .Append(transform.DOScale(restScale, .09f));
    }
}
