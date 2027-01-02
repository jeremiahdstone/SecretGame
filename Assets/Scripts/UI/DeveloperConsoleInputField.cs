using TMPro;
using UnityEngine.EventSystems;

internal sealed class DeveloperConsoleInputField : TMP_InputField
{
    // The console feeds this field from the Input System's keyboard events.
    public override void OnUpdateSelected(BaseEventData eventData) => eventData.Use();
}
