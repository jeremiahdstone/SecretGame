using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class DuckShopItem : MonoBehaviour, IMoveHandler, IPointerMoveHandler, IPointerClickHandler
{
    [SerializeField] private Image portrait;
    [SerializeField] private RectTransform visual;
    [SerializeField] private GameObject selection, equipped, discovery;
    private DuckShop shop;
    private Material palette;
    internal Duck Duck { get; private set; }
    internal RectTransform Visual => visual;

    internal void Bind(DuckShop owner, Duck duck, Material source)
    {
        shop = owner;
        Duck = duck;
        portrait.sprite = duck.Icon;
        portrait.material = palette = new Material(source);
    }

    internal void Refresh()
    {
        DuckShop.ApplyPalette(Duck, palette);
        equipped.SetActive(Duck.Enabled);
        discovery.SetActive(Duck.DiscoveryUnviewed);
    }

    internal void SetSelected(bool value) => selection.SetActive(value);
    public void OnMove(AxisEventData eventData) => shop.Move(this, eventData);
    public void OnPointerMove(PointerEventData eventData)
    {
        // Opening the panel under a stationary pointer must leave badges unread.
        if (eventData.delta.sqrMagnitude > 0f && shop.OwnsPointer(eventData)) shop.Select(this);
    }
    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && shop.OwnsPointer(eventData)) shop.Select(this);
    }

    private void OnDestroy() { if (palette != null) Destroy(palette); }
}
