using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

internal enum MainMenuAction { Continue, NewGame, Load, Options, Quit, Slot, Back, Music, Sound, KeepSave, DeleteSave }

[DisallowMultipleComponent]
public sealed class MainMenuItem : Selectable, ISubmitHandler, IPointerClickHandler
{
    [SerializeField] private MainMenu menu;
    [SerializeField] private MainMenuAction action;
    [SerializeField] private int slotNumber;
    [SerializeField] private TMP_Text label;

    internal MainMenuAction Action => action;
    internal int SlotNumber => slotNumber;
    internal string Label { set => label.text = value; }
    private bool IsVolume => action == MainMenuAction.Music || action == MainMenuAction.Sound;

    public override void OnMove(AxisEventData eventData)
    {
        if (!menu.Accepts(this)) return;
        if (IsVolume && (eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right))
        {
            GetComponent<ButtonTween>()?.PlayPressFeedback();
            menu.Activate(this, eventData.moveDir == MoveDirection.Right ? 1 : -1);
            eventData.Use();
        }
        else base.OnMove(eventData);
    }

    public void OnSubmit(BaseEventData eventData) => menu.Submit(this);

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Right)
        {
            menu.OpenSaveOptions(this);
            return;
        }
        if (eventData.button != PointerEventData.InputButton.Left) return;
        var rect = (RectTransform)transform;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, eventData.pressEventCamera, out var point);
        menu.Activate(this, IsVolume && point.x < rect.rect.center.x ? -1 : 1,
            (eventData as ExtendedPointerEventData)?.device);
    }
}
