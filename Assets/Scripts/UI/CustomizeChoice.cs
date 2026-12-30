using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class CustomizeChoice : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler,
    IDeselectHandler, ISubmitHandler
{
    [SerializeField] private Button button;
    [SerializeField] private Image portrait;
    [SerializeField] private Image selectionFrame;
    [SerializeField] private Image equippedFrame;

    internal Button Button => button;
    internal Image Portrait => portrait;
    internal Image SelectionFrame => selectionFrame;
    internal Image EquippedFrame => equippedFrame;
    internal bool PointerOver { get; private set; }
    internal bool NavigationFocus { get; private set; }

    public void OnPointerEnter(PointerEventData eventData) => PointerOver = true;
    public void OnPointerExit(PointerEventData eventData) => PointerOver = false;
    public void OnSelect(BaseEventData eventData) => NavigationFocus = eventData is AxisEventData;
    public void OnDeselect(BaseEventData eventData) => NavigationFocus = false;
    public void OnSubmit(BaseEventData eventData) => NavigationFocus = true;

    private void OnDisable()
    {
        PointerOver = false;
        NavigationFocus = false;
    }
}
