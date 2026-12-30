using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum PauseMenuOption { Music, Sound, DropOut, EndRun, Resume, SaveGame, MainMenu }

[DisallowMultipleComponent]
public sealed class PauseMenuItem : Selectable, ISubmitHandler, IPointerClickHandler
{
    [SerializeField] private PauseMenu menu;
    [SerializeField] private PauseMenuOption option;
    [SerializeField] private TMP_Text label;
    public PauseMenuOption Option => option;

    public override void OnMove(AxisEventData eventData)
    {
        if (!IsActive() || !IsInteractable() || !menu.AcceptingInput) return;
        if (option <= PauseMenuOption.Sound &&
            (eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right))
        {
            menu.Activate(option, eventData.moveDir == MoveDirection.Right ? 1 : -1);
            GetComponent<ButtonTween>()?.PlayPressFeedback();
            eventData.Use();
        }
        else base.OnMove(eventData);
    }

    public void OnSubmit(BaseEventData eventData)
    {
        if (IsActive() && IsInteractable()) menu.Activate(option);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!IsActive() || !IsInteractable() || eventData.button != PointerEventData.InputButton.Left) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,
            eventData.position, eventData.pressEventCamera, out var point);
        menu.Activate(option, point.x < ((RectTransform)transform).rect.center.x ? -1 : 1);
    }

    internal void Refresh(GameAudioSettings audio, bool confirming, bool extracting = false)
    {
        label.text = option switch
        {
            PauseMenuOption.Music => $"Music Volume: < {audio.MusicPercent}% >",
            PauseMenuOption.Sound => $"Sound Volume: < {audio.SoundPercent}% >",
            PauseMenuOption.DropOut => "Drop Out",
            PauseMenuOption.EndRun => extracting ? "Yes" : confirming ? "Yes, discard all run earnings" : "End Run",
            PauseMenuOption.SaveGame => "Save Game",
            PauseMenuOption.MainMenu => "Main Menu",
            _ => extracting ? "No" : confirming ? "No, go back" : "Resume"
        };
    }
}
