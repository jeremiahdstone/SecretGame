using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DefaultExecutionOrder(-1000)]
internal sealed class DeveloperConsole : MonoBehaviour
{
    private const int HistoryLimit = 100;
    private const int OutputLimit = 250;
    private const string OpeningHelp =
        "help  ·  money add 1000  ·  outfit list  ·  duck list  ·  time freeze";
    private static readonly (Key Key, KeyCode Code)[] EditingKeys =
    {
        (Key.Backspace, KeyCode.Backspace), (Key.Delete, KeyCode.Delete),
        (Key.LeftArrow, KeyCode.LeftArrow), (Key.RightArrow, KeyCode.RightArrow),
        (Key.Home, KeyCode.Home), (Key.End, KeyCode.End)
    };
    private static DeveloperConsole instance;

    private readonly List<string> history = new();
    private readonly List<string> output = new();
    private int historyIndex;
    private string draft;
    private int closedFrame = -1;
    private DeveloperCommands commands;
    private GameObject overlay;
    private Canvas canvas;
    private EventSystem consoleEvents, previousEvents;
    private PlayerInputManager suspendedJoining;
    private Keyboard textKeyboard;
    private TMP_InputField input;
    private TMP_Text outputText;
    private ScrollRect scroll;
    private bool open;
    private Event editEvent;

    internal static bool BlocksInput => instance != null &&
        (instance.open || instance.closedFrame == Time.frameCount ||
         Keyboard.current?.backquoteKey.wasPressedThisFrame == true);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || SECRET_GAME_DEV_CONSOLE
        var root = new GameObject("Developer Console");
        DontDestroyOnLoad(root);
        instance = root.AddComponent<DeveloperConsole>();
#endif
    }

    private void Awake()
    {
        editEvent = new Event { type = EventType.KeyDown };
        commands = new DeveloperCommands(output.Clear);
        BuildOverlay();
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (!open)
        {
            if (keyboard?.backquoteKey.wasPressedThisFrame == true) Open(keyboard);
            return;
        }
        SuspendJoining();
        ListenTo(keyboard);
        if (keyboard == null) return;
        if (keyboard.backquoteKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
        {
            Close();
            return;
        }

        if (consoleEvents.currentSelectedGameObject != input.gameObject)
        {
            consoleEvents.SetSelectedGameObject(input.gameObject);
            input.ActivateInputField();
        }

        if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Submit(input.text);
        else if (keyboard.upArrowKey.wasPressedThisFrame) BrowseHistory(-1);
        else if (keyboard.downArrowKey.wasPressedThisFrame) BrowseHistory(1);
        else EditCommand(keyboard);
    }

    private void Open(Keyboard keyboard)
    {
        open = true;
        SuspendJoining();
        ListenTo(keyboard);
        previousEvents = EventSystem.current;
        overlay.SetActive(true);
        canvas.enabled = true;
        EventSystem.current = consoleEvents;
        input.text = "";
        draft = "";
        historyIndex = history.Count;
        consoleEvents.SetSelectedGameObject(input.gameObject);
        input.ActivateInputField();
        RefreshOutput();
    }

    private void Close()
    {
        open = false;
        closedFrame = Time.frameCount;
        ListenTo(null);
        consoleEvents.SetSelectedGameObject(null);
        canvas.enabled = false;
    }

    private void LateUpdate()
    {
        // Keep the closing key away from the previous EventSystem's Update.
        if (!open && overlay.activeSelf) ReleaseOverlay();
    }

    private void ReleaseOverlay()
    {
        overlay.SetActive(false);
        if (previousEvents != null && previousEvents.isActiveAndEnabled)
            EventSystem.current = previousEvents;
        previousEvents = null;
        if (suspendedJoining != null && suspendedJoining.isActiveAndEnabled)
            suspendedJoining.EnableJoining();
        suspendedJoining = null;
    }

    private void SuspendJoining()
    {
        var manager = PlayerInputManager.instance;
        if (manager == null || !manager.joiningEnabled) return;
        manager.DisableJoining();
        suspendedJoining = manager;
    }

    private void ListenTo(Keyboard keyboard)
    {
        if (textKeyboard == keyboard) return;
        if (textKeyboard != null) textKeyboard.onTextInput -= TypeCharacter;
        textKeyboard = keyboard;
        if (textKeyboard != null) textKeyboard.onTextInput += TypeCharacter;
    }

    private void TypeCharacter(char letter)
    {
        if (!char.IsControl(letter) && letter != '`' && letter != '~')
            EditInput(KeyCode.None, letter, EventModifiers.None);
    }

    private void EditCommand(Keyboard keyboard)
    {
        EventModifiers modifiers = EventModifiers.None;
        if (keyboard.shiftKey.isPressed) modifiers |= EventModifiers.Shift;
        if (keyboard.ctrlKey.isPressed) modifiers |= EventModifiers.Control;
        if (keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed) modifiers |= EventModifiers.Command;
        if (keyboard.altKey.isPressed) modifiers |= EventModifiers.Alt;
        foreach (var (key, code) in EditingKeys)
            if (keyboard[key].wasPressedThisFrame) EditInput(code, '\0', modifiers);
        if ((modifiers & (EventModifiers.Control | EventModifiers.Command)) == 0) return;
        if (keyboard.aKey.wasPressedThisFrame) EditInput(KeyCode.A, '\0', modifiers);
        if (keyboard.cKey.wasPressedThisFrame) EditInput(KeyCode.C, '\0', modifiers);
        if (keyboard.vKey.wasPressedThisFrame) EditInput(KeyCode.V, '\0', modifiers);
        if (keyboard.xKey.wasPressedThisFrame) EditInput(KeyCode.X, '\0', modifiers);
    }

    private void EditInput(KeyCode key, char letter, EventModifiers modifiers)
    {
        editEvent.keyCode = key;
        editEvent.character = letter;
        editEvent.modifiers = modifiers;
        input.ProcessEvent(editEvent);
        input.ForceLabelUpdate();
    }

    private void Submit(string value)
    {
        string line = value.Trim();
        if (line.Length > 0)
        {
            if (history.Count == 0 || history[history.Count - 1] != line) history.Add(line);
            if (history.Count > HistoryLimit) history.RemoveAt(0);
            output.Add("> " + line);
            try
            {
                string result = commands.Execute(line);
                if (result != null) output.AddRange(result.Split('\n'));
            }
            catch (Exception exception)
            {
                output.Add("Error: " + exception.Message);
                Debug.LogException(exception);
            }
            if (output.Count > OutputLimit) output.RemoveRange(0, output.Count - OutputLimit);
            RefreshOutput();
        }
        input.text = "";
        draft = "";
        historyIndex = history.Count;
    }

    private void BrowseHistory(int direction)
    {
        int index = Mathf.Clamp(historyIndex + direction, 0, history.Count);
        if (index == historyIndex) return;
        if (historyIndex == history.Count) draft = input.text;
        historyIndex = index;
        input.text = index == history.Count ? draft : history[index];
        input.MoveTextEnd(false);
    }

    private void RefreshOutput()
    {
        outputText.text = string.Join("\n", output);
        Canvas.ForceUpdateCanvases();
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 0f;
    }

    private void BuildOverlay()
    {
        overlay = new GameObject("Console Overlay", typeof(RectTransform));
        overlay.SetActive(false);
        overlay.transform.SetParent(transform, false);
        canvas = overlay.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        overlay.AddComponent<GraphicRaycaster>();
        consoleEvents = overlay.AddComponent<EventSystem>();
        consoleEvents.sendNavigationEvents = false;
        overlay.AddComponent<InputSystemUIInputModule>();

        var shade = overlay.AddComponent<Image>();
        shade.color = new Color(0f, 0f, 0f, 0.30f);
        var panel = Region("Console", overlay.transform, new Vector2(0f, 0.48f), Vector2.one,
            Vector2.zero, Vector2.zero);
        panel.gameObject.AddComponent<Image>().color = new Color(0.035f, 0.045f, 0.06f, 0.95f);

        var heading = Region("Commands", panel, new Vector2(0f, 1f), Vector2.one,
            new Vector2(14f, -38f), new Vector2(-14f, -8f));
        AddText(heading, 16).text = OpeningHelp;

        var viewport = Region("Output", panel, Vector2.zero, Vector2.one,
            new Vector2(14f, 50f), new Vector2(-14f, -42f));
        viewport.gameObject.AddComponent<RectMask2D>();
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        var content = Region("Output Text", viewport, new Vector2(0f, 1f), Vector2.one,
            Vector2.zero, Vector2.zero);
        content.pivot = new Vector2(0f, 1f);
        outputText = AddText(content, 17);
        outputText.alignment = TextAlignmentOptions.TopLeft;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 28f;

        var field = Region("Command Input", panel, Vector2.zero, Vector2.right,
            new Vector2(14f, 10f), new Vector2(-14f, 42f));
        var background = field.gameObject.AddComponent<Image>();
        background.color = new Color(0.12f, 0.14f, 0.18f);
        var textArea = Region("Text Area", field, Vector2.zero, Vector2.one,
            new Vector2(9f, 0f), new Vector2(-9f, 0f));
        textArea.gameObject.AddComponent<RectMask2D>();
        var text = AddText(Region("Text", textArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), 18);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        input = field.gameObject.AddComponent<DeveloperConsoleInputField>();
        input.targetGraphic = background;
        input.textViewport = textArea;
        input.textComponent = text;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.characterLimit = 256;
    }

    private static RectTransform Region(string name, Transform parent, Vector2 min, Vector2 max,
        Vector2 lowerOffset, Vector2 upperOffset)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = lowerOffset;
        rect.offsetMax = upperOffset;
        return rect;
    }

    private static TMP_Text AddText(RectTransform rect, float size)
    {
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.color = Color.white;
        text.richText = false;
        text.raycastTarget = false;
        return text;
    }

    private void OnDestroy()
    {
        ListenTo(null);
        if (overlay != null && overlay.activeSelf) ReleaseOverlay();
        if (instance == this) instance = null;
    }
}
