using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class GameMenu : MonoBehaviour
{
    [SerializeField] private UITween panel;
    [SerializeField] private InputSystemUIInputModule uiInput;
    [SerializeField] private GameMenuSetting[] settingsRows;
    [SerializeField] private Button resetButton;
    [SerializeField] private Button startButton;
    [SerializeField] private Button backButton;
    [SerializeField, Tooltip("Reset to Default restores these values. The timer is rounded to 30 seconds.")]
    private GameSettings defaults = new GameSettings();
    [SerializeField, Min(0f), Tooltip("Let Start and Back finish their press feedback before closing.")]
    private float buttonConfirmationDelay = 0.14f;

    private static GameMenu activeMenu;
    private static int closedFrame = -1;
    public static bool IsOpen => activeMenu != null;
    internal static bool BlocksGameplay => IsOpen || closedFrame == Time.frameCount || PauseMenu.BlocksGameplay ||
        GameSession.BlocksRoundGameplay || DuckShop.BlocksGameplay;
    public GameSettings Settings { get; private set; }
    internal bool AcceptingInput => activeMenu == this && acceptingInput && confirmation == null &&
        !FadeHandler.IsTransitioning && !DeveloperConsole.BlocksInput;

    private PlayerInput owner;
    private HubPlaySign sign;
    private EventSystem eventSystem;
    private InputActionAsset previousUIActions;
    private InputActionReference previousUIMove;
    private GameObject previousSelection;
    private string previousMap;
    private bool previousDeselect;
    private bool previousSendNavigationEvents;
    private InputAction submit, cancel;
    private BaseEventData submitEvent;
    private readonly MenuNavigationInput navigationInput = new();
    private readonly HashSet<InputAction> previouslyEnabled = new HashSet<InputAction>();
    private Selectable[] navigation;
    private CanvasGroup panelGroup;
    private int openedFrame;
    private bool acceptingInput;
    private Coroutine confirmation;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        activeMenu = null;
        closedFrame = -1;
    }

    private void Awake()
    {
        Settings = defaults.Copy();
        panelGroup = panel.GetComponent<CanvasGroup>();
        eventSystem = uiInput.GetComponent<EventSystem>();
        navigation = new Selectable[settingsRows.Length + 3];
        navigation[0] = startButton;
        for (int i = 0; i < settingsRows.Length; i++) navigation[i + 1] = settingsRows[i];
        navigation[settingsRows.Length + 1] = resetButton;
        navigation[settingsRows.Length + 2] = backButton;
        for (int i = 0; i < navigation.Length; i++)
        {
            navigation[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = navigation[(i + navigation.Length - 1) % navigation.Length],
                selectOnDown = navigation[(i + 1) % navigation.Length]
            };
        }
        resetButton.onClick.AddListener(ResetToDefaults);
        startButton.onClick.AddListener(StartGame);
        backButton.onClick.AddListener(Back);
        Refresh();
        panel.HideImmediately();
    }

    public bool Open(PlayerInput player, HubPlaySign playSign)
    {
        if (IsOpen || PauseMenu.IsOpen || DuckShop.BlocksGameplay || player == null || !player.inputIsActive || player.hasMissingRequiredDevices ||
            FadeHandler.IsTransitioning || LocalMultiplayer.IsChoosingCharacter) return false;
        var uiMap = player.actions?.FindActionMap("UI");
        if (uiMap == null) return false;

        Settings = GameSession.instance?.MenuSettings?.Copy() ?? Settings;
        owner = player;
        sign = playSign;
        previousMap = owner.currentActionMap?.name;
        previouslyEnabled.Clear();
        foreach (var action in owner.actions)
            if (action.enabled) previouslyEnabled.Add(action);
        previousUIActions = uiInput.actionsAsset;
        previousUIMove = uiInput.move;
        previousDeselect = uiInput.deselectOnBackgroundClick;
        previousSendNavigationEvents = eventSystem.sendNavigationEvents;
        previousSelection = eventSystem.currentSelectedGameObject;
        activeMenu = this;
        acceptingInput = false;
        openedFrame = Time.frameCount;
        owner.SwitchCurrentActionMap(uiMap.name);
        // Use the opening player's private actions and paired devices, including their UI bindings.
        uiInput.actionsAsset = owner.actions;
        // The UI module caches only the latest PassThrough event. Aggregate this
        // player's bound navigation sources ourselves so a neutral stick event
        // cannot erase a held D-pad. Keep pointer handling on the module, and
        // route navigation/submit here so it cannot dispatch duplicate events.
        eventSystem.sendNavigationEvents = false;
        navigationInput.Bind(owner.actions.FindAction("UI/Navigate", true));
        uiInput.deselectOnBackgroundClick = false;
        submit = owner.actions.FindAction("UI/Submit", true);
        cancel = owner.actions.FindAction("UI/Cancel", true);
        Refresh();
        panel.Show();
        eventSystem.SetSelectedGameObject(null);
        return true;
    }

    private void Update()
    {
        if (DeveloperConsole.BlocksInput) return;
        if (activeMenu != this) return;
        if (owner == null || !owner.isActiveAndEnabled || !owner.inputIsActive ||
            owner.hasMissingRequiredDevices || sign == null || FadeHandler.IsTransitioning)
        {
            Close();
            return;
        }
        // An Interact binding may also be Submit/Cancel. Require release after opening.
        if (!acceptingInput)
        {
            acceptingInput = Time.frameCount > openedFrame && !submit.IsPressed() && !cancel.IsPressed();
            return;
        }
        if (confirmation != null) return;
        if (cancel.WasPressedThisFrame()) Close();
    }

    private void LateUpdate()
    {
        if (!AcceptingInput || !panelGroup.interactable) return;
        var selected = eventSystem.currentSelectedGameObject;
        if (selected == null || !selected.transform.IsChildOf(panel.transform))
            eventSystem.SetSelectedGameObject(navigation[0].gameObject);
        bool usedMove = navigationInput.Process(eventSystem, uiInput);
        if (!usedMove && submit.WasPerformedThisFrame())
        {
            submitEvent ??= new BaseEventData(eventSystem);
            submitEvent.Reset();
            ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, submitEvent, ExecuteEvents.submitHandler);
        }
    }

    public void Adjust(GameMenuOption option, int direction)
    {
        if (!AcceptingInput || direction == 0) return;
        direction = direction > 0 ? 1 : -1;
        switch (option)
        {
            case GameMenuOption.Time: Settings.durationSeconds += direction * GameSettings.TimerStep; break;
            case GameMenuOption.MapSize: Settings.mapSize = (LevelSize)((int)Settings.mapSize + direction); break;
            case GameMenuOption.Preset: Settings.preset = (LevelPreset)((int)Settings.preset + direction); break;
            case GameMenuOption.FrogBonus: Settings.secondsPerFrog += direction; break;
            case GameMenuOption.TacklePenalty: Settings.tackleTimePenalty += direction; break;
            case GameMenuOption.Quota: Settings.quotaPercent += direction * GameSettings.QuotaPercentStep; break;
            case GameMenuOption.Music:
                int choices = GameSettings.MusicTrackCount + 1;
                Settings.musicTrack = (Settings.musicTrack + direction + choices) % choices;
                break;
        }
        Settings.Validate();
        RememberSettings();
        Refresh();
    }

    public void ResetToDefaults()
    {
        if (!AcceptingInput) return;
        Settings = defaults.Copy();
        RememberSettings();
        Refresh();
    }

    public void StartGame()
    {
        if (!AcceptingInput || LocalMultiplayer.IsChoosingCharacter || sign == null) return;
        confirmation = StartCoroutine(ConfirmButton(true));
    }

    private void Back()
    {
        if (AcceptingInput) confirmation = StartCoroutine(ConfirmButton(false));
    }

    private IEnumerator ConfirmButton(bool startLevel)
    {
        yield return new WaitForSecondsRealtime(buttonConfirmationDelay);
        confirmation = null;
        var playSign = sign;
        var selectedSettings = Settings.Copy();
        Close();
        if (startLevel && playSign != null) playSign.StartLevel(selectedSettings);
    }

    public void Close()
    {
        if (activeMenu != this) return;
        if (confirmation != null) StopCoroutine(confirmation);
        confirmation = null;
        RememberSettings();
        activeMenu = null;
        closedFrame = Time.frameCount;
        acceptingInput = false;
        navigationInput.Unbind();
        if (uiInput != null)
        {
            uiInput.actionsAsset = previousUIActions;
            uiInput.move = previousUIMove;
            uiInput.deselectOnBackgroundClick = previousDeselect;
        }
        if (owner != null && owner.actions != null)
        {
            if (previousMap != null) owner.SwitchCurrentActionMap(previousMap);
            // Restore the exact enabled actions, including any maps the player had enabled separately.
            foreach (var action in owner.actions)
                if (previouslyEnabled.Contains(action)) action.Enable();
                else action.Disable();
        }
        if (eventSystem != null)
        {
            eventSystem.sendNavigationEvents = previousSendNavigationEvents;
            eventSystem.SetSelectedGameObject(previousSelection);
        }
        owner = null;
        sign = null;
        if (panel != null) panel.Hide();
    }

    private void RememberSettings() => GameSession.instance?.RememberMenuSettings(Settings);
    private void Refresh()
    {
        foreach (var row in settingsRows) row.Refresh(Settings);
    }
    private void OnDisable()
    {
        Close();
        if (panel != null) panel.HideImmediately();
    }
    private void OnValidate() => defaults?.Validate();
}

internal sealed class MenuNavigationInput
{
    private InputAction navigate;
    private readonly Dictionary<(int Binding, InputDevice Device), Vector2> navigationValues = new();
    private AxisEventData navigationEvent;
    private MoveDirection lastMoveDirection;
    private float nextMoveTime;
    private bool moveRepeated;

    internal void Bind(InputAction action)
    {
        navigate = action;
        navigationValues.Clear();
        lastMoveDirection = MoveDirection.None;
        moveRepeated = false;
        navigate.performed += OnNavigate;
        navigate.canceled += OnNavigate;
        navigate.Enable();
    }

    internal void Unbind()
    {
        if (navigate != null)
        {
            navigate.performed -= OnNavigate;
            navigate.canceled -= OnNavigate;
            navigate = null;
        }
        navigationValues.Clear();
    }

    private void OnNavigate(InputAction.CallbackContext context)
    {
        if (context.canceled)
        {
            navigationValues.Clear();
            return;
        }
        int binding = navigate.GetBindingIndexForControl(context.control);
        if (binding < 0) return;
        // All directions belonging to one composite must share a value, so
        // releasing one direction updates the whole keyboard/stick vector.
        while (binding > 0 && navigate.bindings[binding].isPartOfComposite) binding--;
        if (navigate.type != InputActionType.PassThrough) navigationValues.Clear();
        navigationValues[(binding, context.control.device)] = context.ReadValue<Vector2>();
    }

    internal bool Process(EventSystem eventSystem, InputSystemUIInputModule uiInput)
    {
        if (navigate == null || !navigate.enabled) return false;
        Vector2 value = Vector2.zero;
        foreach (var source in navigationValues.Values)
            if (source.sqrMagnitude > value.sqrMagnitude) value = source;
        MoveDirection direction = value.sqrMagnitude < 0.01f ? MoveDirection.None :
            Mathf.Abs(value.x) > Mathf.Abs(value.y)
                ? (value.x > 0f ? MoveDirection.Right : MoveDirection.Left)
                : (value.y > 0f ? MoveDirection.Up : MoveDirection.Down);
        if (direction == MoveDirection.None)
        {
            lastMoveDirection = MoveDirection.None;
            moveRepeated = false;
            return false;
        }
        if (direction != lastMoveDirection)
        {
            lastMoveDirection = direction;
            moveRepeated = false;
            nextMoveTime = 0f;
        }
        if (Time.unscaledTime < nextMoveTime) return false;
        navigationEvent ??= new AxisEventData(eventSystem);
        navigationEvent.Reset();
        navigationEvent.moveVector = value;
        navigationEvent.moveDir = direction;
        ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, navigationEvent, ExecuteEvents.moveHandler);
        nextMoveTime = Time.unscaledTime + (moveRepeated ? uiInput.moveRepeatRate : uiInput.moveRepeatDelay);
        moveRepeated = true;
        return navigationEvent.used;
    }
}
