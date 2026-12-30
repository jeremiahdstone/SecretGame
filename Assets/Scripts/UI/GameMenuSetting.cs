using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum GameMenuOption { Time, MapSize, Preset, FrogBonus, TacklePenalty, Quota, Music }

/// <summary>A selectable value row: vertical navigation, horizontal adjustment.</summary>
[DisallowMultipleComponent]
public sealed class GameMenuSetting : Selectable, ISubmitHandler, IPointerClickHandler
{
    [SerializeField] private GameMenu menu;
    [SerializeField] private GameMenuOption option;
    [SerializeField] private TMP_Text label;
    private ButtonTween feedback;

    public GameMenuOption Option => option;

    protected override void Awake()
    {
        base.Awake();
        feedback = GetComponent<ButtonTween>();
    }

    public override void OnMove(AxisEventData eventData)
    {
        if (!IsActive() || !IsInteractable() || !menu.AcceptingInput) return;
        if (eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right)
        {
            menu.Adjust(option, eventData.moveDir == MoveDirection.Right ? 1 : -1);
            feedback?.PlayPressFeedback();
            eventData.Use();
        }
        else base.OnMove(eventData);
    }

    public void OnSubmit(BaseEventData eventData)
    {
        if (IsActive() && IsInteractable()) menu.Adjust(option, 1);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!IsActive() || !IsInteractable() || eventData.button != PointerEventData.InputButton.Left) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,
            eventData.position, eventData.pressEventCamera, out var point);
        menu.Adjust(option, point.x < ((RectTransform)transform).rect.center.x ? -1 : 1);
    }

    internal void Refresh(GameSettings settings)
    {
        string value = option switch
        {
            GameMenuOption.Time => $"Time: < {settings.durationSeconds / 60}:{settings.durationSeconds % 60:00} >",
            GameMenuOption.MapSize => $"Map Size: < {settings.mapSize} >",
            GameMenuOption.Preset => $"Level: < {PresetName(settings.preset)} >",
            GameMenuOption.FrogBonus => $"Frog Time Bonus: < {settings.secondsPerFrog}s >",
            GameMenuOption.TacklePenalty => $"Tackle Penalty: < {settings.tackleTimePenalty}s >",
            GameMenuOption.Quota => settings.quotaPercent == 0 ? "Quota: < Off >" : $"Quota: < {settings.quotaPercent}% >",
            GameMenuOption.Music => settings.musicTrack == 0 ? "Music: < Random >" : $"Music: < Track {settings.musicTrack} >",
            _ => string.Empty
        };
        label.text = value;
    }

    private static string PresetName(LevelPreset value) => value switch
    {
        LevelPreset.DenseForest => "Dense Forest",
        LevelPreset.Islands => "Islands",
        _ => "Riverbend"
    };
}
