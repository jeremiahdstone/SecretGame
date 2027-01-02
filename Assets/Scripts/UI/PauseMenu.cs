using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DefaultExecutionOrder(-100), DisallowMultipleComponent]
public sealed class PauseMenu : MonoBehaviour
{
    [SerializeField] private bool extractionOnly;
    public bool IsExtractionMenu => extractionOnly;
    [SerializeField] private UITween panel;
    [SerializeField] private InputSystemUIInputModule uiInput;
    [SerializeField] private PauseMenuItem[] rows;
    [SerializeField] private TMPro.TMP_Text title;
    [SerializeField] private GameAudioSettings audioSettings;
    [SerializeField, Min(0f), Tooltip("Let buttons finish their press feedback before closing.")]
    private float buttonConfirmationDelay = 0.14f;

    private static PauseMenu activeMenu;
    private static int closedFrame = -1;
    public static bool IsOpen => activeMenu != null;
    internal static bool IsPauseMenuOpen => IsOpen && !activeMenu.IsExtractionMenu;
    internal static bool BlocksGameplay => IsOpen || closedFrame == Time.frameCount;
    public bool IsConfirmingEndRun { get; private set; }
    public bool IsConfirmingExtraction { get; private set; }
    private ManholeExit extractionExit;
    private float previousTimeScale;
    internal bool AcceptingInput => activeMenu == this && acceptingInput && confirmation == null &&
        !FadeHandler.IsTransitioning && !DeveloperConsole.BlocksInput;

    private PlayerInput owner;
    private PlayerInputManager playerManager;
    private bool joiningWasEnabled;
    private EventSystem eventSystem;
    private InputActionAsset previousUIActions;
    private InputActionReference previousUIMove;
    private GameObject previousSelection;
    private string previousMap;
    private bool previousDeselect;
    private bool previousSendNavigationEvents;
    private InputAction submit, cancel, navigate;
    private readonly Dictionary<(int Binding, InputDevice Device), Vector2> navigationValues = new();
    private AxisEventData navigationEvent;
    private BaseEventData submitEvent;
    private MoveDirection lastMoveDirection;
    private float nextMoveTime;
    private bool moveRepeated;
    private readonly HashSet<InputAction> previouslyEnabled = new HashSet<InputAction>();
    private CanvasGroup panelGroup;
    private int openedFrame;
    private bool acceptingInput;
    private Coroutine confirmation;
    private bool savedInHub;

    private bool InHub => !extractionOnly && gameObject.scene.path == GameSession.DefaultHubScene &&
        GameSession.instance != null && GameSession.instance.CurrentRun == null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        activeMenu = null;
        closedFrame = -1;
    }

    private void Awake()
    {
        if (uiInput == null) uiInput = FindFirstObjectByType<InputSystemUIInputModule>();
        panelGroup = panel.GetComponent<CanvasGroup>();
        panel.UsePauseSounds = !extractionOnly;
        eventSystem = uiInput.GetComponent<EventSystem>();
        Refresh();
        panel.HideImmediately();
    }

    public void Open(PlayerInput player)
    {
        if (IsOpen || GameMenu.IsOpen || player == null || !player.inputIsActive || player.hasMissingRequiredDevices ||
            FadeHandler.IsTransitioning || LocalMultiplayer.IsChoosingCharacter) return;
        var uiMap = player.actions?.FindActionMap("UI");
        if (uiMap == null) return;


        owner = player;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        playerManager = PlayerInputManager.instance;
        joiningWasEnabled = playerManager != null && playerManager.joiningEnabled;
        if (joiningWasEnabled) playerManager.DisableJoining();
        IsConfirmingEndRun = false;
        savedInHub = false;
        IsConfirmingExtraction = false;
        extractionExit = null;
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
        navigate = owner.actions.FindAction("UI/Navigate", true);
        navigationValues.Clear();
        lastMoveDirection = MoveDirection.None;
        moveRepeated = false;
        navigate.performed += OnNavigate;
        navigate.canceled += OnNavigate;
        navigate.Enable();
        uiInput.deselectOnBackgroundClick = false;
        submit = owner.actions.FindAction("UI/Submit", true);
        cancel = owner.actions.FindAction("UI/Cancel", true);
        owner.actions.FindAction("Player/Pause", true).Enable();
        Refresh();
        panel.Show();
        eventSystem.SetSelectedGameObject(null);
    }

    internal bool OpenExtraction(PlayerInput player, ManholeExit exit)
    {
        if (!extractionOnly || IsOpen || exit == null || !exit.isActiveAndEnabled) return false;
        Open(player);
        if (activeMenu != this) return false;
        IsConfirmingExtraction = true;
        extractionExit = exit;
        Refresh();
        eventSystem.SetSelectedGameObject(RowObject(PauseMenuOption.Resume));
        return true;
    }

    private void Update()
    {
        if (DeveloperConsole.BlocksInput) return;
        if (!extractionOnly && !IsOpen)
        {
            foreach (var player in PlayerInput.all)
                if (player.gameObject.scene == gameObject.scene && player.inputIsActive && !player.hasMissingRequiredDevices &&
                    !GameMenu.BlocksGameplay && !PlayerMapOverlay.BlocksGameplay(player) && !OutfitPodium.BlocksGameplay(player) &&
                    player.actions?.FindAction("Player/Pause")?.WasPressedThisFrame() == true)
                { Open(player); break; }
        }
        if (activeMenu != this) return;
        if (owner == null || !owner.isActiveAndEnabled || !owner.inputIsActive ||
            owner.hasMissingRequiredDevices || FadeHandler.IsTransitioning ||
            (IsConfirmingExtraction && (extractionExit == null || !extractionExit.isActiveAndEnabled)))
        {
            Close();
            return;
        }
        // Escape can be both Pause and Cancel. Require release after opening.
        if (!acceptingInput)
        {
            acceptingInput = Time.frameCount > openedFrame && !submit.IsPressed() && !cancel.IsPressed() &&
                !owner.actions.FindAction("Player/Pause", true).IsPressed();
            return;
        }
        if (confirmation != null) return;
        if (cancel.WasPressedThisFrame())
        {
            if (IsConfirmingEndRun) CloseEndRunConfirmation();
            else Close();
        }
        else if (owner.actions.FindAction("Player/Pause", true).WasPressedThisFrame()) Close();
    }

    private void LateUpdate()
    {
        if (!AcceptingInput || !panelGroup.interactable) return;
        var selected = eventSystem.currentSelectedGameObject;
        if (selected == null || !selected.activeInHierarchy || !selected.transform.IsChildOf(panel.transform) || !selected.GetComponent<Selectable>().IsInteractable())
            eventSystem.SetSelectedGameObject(IsConfirmingEndRun || IsConfirmingExtraction ? RowObject(PauseMenuOption.Resume) : rows[0].gameObject);
        bool usedMove = ProcessNavigation();
        if (!usedMove && submit.WasPerformedThisFrame())
        {
            submitEvent ??= new BaseEventData(eventSystem);
            submitEvent.Reset();
            ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, submitEvent, ExecuteEvents.submitHandler);
        }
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

    private bool ProcessNavigation()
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

    public void Activate(PauseMenuOption option, int direction = 1)
    {
        if (!AcceptingInput) return;
        if (IsConfirmingExtraction)
        {
            if (option == PauseMenuOption.EndRun || option == PauseMenuOption.Resume)
                confirmation = StartCoroutine(ConfirmButton(option));
            return;
        }
        if (option == PauseMenuOption.Music || option == PauseMenuOption.Sound)
        {
            if (!IsConfirmingEndRun) audioSettings.Adjust(option == PauseMenuOption.Music, direction);
            Refresh();
            return;
        }
        if (option == PauseMenuOption.EndRun && !IsConfirmingEndRun)
        {
            if (GameSession.instance?.CurrentRun == null) return;
            IsConfirmingEndRun = true;
            UIAudio.PlayMenu(true);
            Refresh();
            eventSystem.SetSelectedGameObject(RowObject(PauseMenuOption.Resume));
            acceptingInput = false;
            openedFrame = Time.frameCount;
            return;
        }
        if (option == PauseMenuOption.Resume && IsConfirmingEndRun)
        {
            CloseEndRunConfirmation();
            return;
        }
        if (option == PauseMenuOption.DropOut && ScenePlayerCount() < 2) return;
        if ((option == PauseMenuOption.SaveGame || option == PauseMenuOption.MainMenu) && !InHub) return;
        confirmation = StartCoroutine(ConfirmButton(option));
    }

    private void CloseEndRunConfirmation()
    {
        IsConfirmingEndRun = false;
        UIAudio.PlayMenu(false);
        Refresh();
        eventSystem.SetSelectedGameObject(RowObject(PauseMenuOption.EndRun));
    }

    private IEnumerator ConfirmButton(PauseMenuOption option)
    {
        yield return new WaitForSecondsRealtime(buttonConfirmationDelay);
        confirmation = null;
        var player = owner;
        var exit = IsConfirmingExtraction && option == PauseMenuOption.EndRun ? extractionExit : null;
        if (option == PauseMenuOption.SaveGame)
        {
            if (InHub)
            {
                SaveSlots.Checkpoint();
                savedInHub = true;
                Refresh();
            }
            yield break;
        }
        if (option == PauseMenuOption.MainMenu && (!InHub || !GameSession.instance.TryGoToMainMenu())) yield break;
        if (option == PauseMenuOption.EndRun && !IsConfirmingExtraction)
        {
            if (GameSession.instance == null || !GameSession.instance.TryAbandonRun()) yield break;
        }
        Close();
        if (exit != null && player != null) exit.ConfirmExtraction(player);
        if (option == PauseMenuOption.DropOut && player != null && ScenePlayerCount() > 1)
        {
            player.gameObject.SetActive(false);
            Destroy(player.gameObject);
        }
    }

    private int ScenePlayerCount()
    {
        int count = 0;
        foreach (var player in PlayerInput.all)
            if (player.gameObject.scene == gameObject.scene) count++;
        return count;
    }

    public void Close()
    {
        if (activeMenu != this) return;
        if (confirmation != null) StopCoroutine(confirmation);
        confirmation = null;
        Time.timeScale = previousTimeScale;
        if (joiningWasEnabled && playerManager != null) playerManager.EnableJoining();
        playerManager = null;
        activeMenu = null;
        closedFrame = Time.frameCount;
        acceptingInput = false;
        if (navigate != null)
        {
            navigate.performed -= OnNavigate;
            navigate.canceled -= OnNavigate;
            navigate = null;
        }
        navigationValues.Clear();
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
        IsConfirmingExtraction = false;
        extractionExit = null;

        if (panel != null) panel.Hide();
    }

    private GameObject RowObject(PauseMenuOption option) => System.Array.Find(rows, row => row.Option == option).gameObject;

    private void Refresh()
    {
        bool extracting = extractionOnly || IsConfirmingExtraction;
        bool inHub = InHub;
        title.text = extracting ? "Extract?" : IsConfirmingEndRun ? "Are you sure?" : savedInHub ? "Game Saved" : "Paused";
        foreach (var row in rows)
        {
            bool action = row.Option == PauseMenuOption.EndRun || row.Option == PauseMenuOption.Resume;
            bool hubAction = row.Option == PauseMenuOption.SaveGame || row.Option == PauseMenuOption.MainMenu;
            row.gameObject.SetActive((!(IsConfirmingEndRun || extracting) || action) &&
                (!hubAction || inHub) && (row.Option != PauseMenuOption.EndRun || !inHub));
            row.interactable = row.Option switch
            {
                PauseMenuOption.DropOut => ScenePlayerCount() > 1,
                PauseMenuOption.EndRun => IsConfirmingExtraction || GameSession.instance?.CurrentRun != null,
                _ => true
            };
            row.Refresh(audioSettings, IsConfirmingEndRun, extracting);
        }
        var available = new List<PauseMenuItem>();
        foreach (var row in rows)
            if (row.gameObject.activeSelf && row.interactable) available.Add(row);
        for (int i = 0; i < available.Count; i++)
            available[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = available[(i + available.Count - 1) % available.Count],
                selectOnDown = available[(i + 1) % available.Count]
            };
    }

    private void OnDisable()
    {
        Close();
        if (panel != null) panel.HideImmediately();
    }
}
