using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MainMenu : MonoBehaviour
{
    [SerializeField] private UITween homePanel, optionsPanel, loadPanel, deletePanel;
    [SerializeField] private TMP_Text loadTitle, deleteTitle;
    [SerializeField] private GameAudioSettings audioSettings;
    [SerializeField] private MusicSettings musicSettings;
    [SerializeField] private InputSystemUIInputModule uiInput;
    [SerializeField] private InputActionAsset actions;
    [SerializeField] private ProgressCatalog progressCatalog;
    [SerializeField, Min(0f)] private float buttonConfirmationDelay = 0.14f;

    private readonly List<InputActionReference> inputReferences = new();
    private readonly List<MainMenuItem> available = new();
    private InputAction slotOptions;
    private InputAction submit;
    private InputDevice submitDevice;
    private EventSystem events;
    private UITween currentPanel;
    private CanvasGroup currentGroup;
    private MainMenuItem pendingDelete;
    private Coroutine confirmation;
    private bool leaving;

    private void Awake()
    {
        events = uiInput.GetComponent<EventSystem>();
        uiInput.deselectOnBackgroundClick = false;
        uiInput.actionsAsset = actions;
        uiInput.move = Bind("Navigate");
        uiInput.submit = Bind("Submit");
        submit = uiInput.submit.action;
        uiInput.cancel = Bind("Cancel");
        uiInput.point = Bind("Point");
        uiInput.leftClick = Bind("Click");
        uiInput.rightClick = Bind("RightClick");
        slotOptions = actions.FindAction("Player/Pause", true).Clone();
        homePanel.HideImmediately();
        loadPanel.HideImmediately();
        optionsPanel.HideImmediately();
        deletePanel.HideImmediately();
    }

    private void OnEnable()
    {
        submit.performed += OnSubmitPerformed;
        slotOptions.Enable();
    }

    private void OnDisable()
    {
        submit.performed -= OnSubmitPerformed;
        submitDevice = null;
        slotOptions?.Disable();
        if (confirmation != null) StopCoroutine(confirmation);
        confirmation = null;
    }

    private void OnSubmitPerformed(InputAction.CallbackContext context)
    {
        if (!DeveloperConsole.BlocksInput) submitDevice = context.control.device;
    }

    private void OnDestroy()
    {
        slotOptions?.Dispose();
        foreach (var reference in inputReferences) Destroy(reference);
    }

    private InputActionReference Bind(string name)
    {
        var reference = InputActionReference.Create(actions.FindAction("UI/" + name, true));
        inputReferences.Add(reference);
        return reference;
    }

    private void Start()
    {
        FadeHandler.Instance.RevealOnStart();
        if (musicSettings != null)
            new RunMusic(gameObject, musicSettings).EnterMainMenu();
        if (progressCatalog != null)
            SaveSlots.ImportLegacy(progressCatalog.Frogs, progressCatalog.PlayerTemplate);
        // The screen fade reveals the title panel and backdrop together.
        Show(homePanel, immediately: true);
    }

    private bool CanAct => currentGroup != null && currentGroup.interactable && confirmation == null &&
        !leaving && !FadeHandler.IsTransitioning && !DeveloperConsole.BlocksInput;

    internal bool Accepts(MainMenuItem item) => CanAct && item.isActiveAndEnabled &&
        item.IsInteractable() && item.transform.IsChildOf(currentPanel.transform);

    private void LateUpdate()
    {
        if (!CanAct) return;
        var selected = events.currentSelectedGameObject;
        var item = selected != null ? selected.GetComponent<MainMenuItem>() : null;
        if (item == null || !Accepts(item))
        {
            Select(available.Count > 0 ? available[0] : null);
            return;
        }
        if (currentPanel != homePanel && uiInput.cancel.action.WasPressedThisFrame()) Back();
        else if (slotOptions.WasPressedThisFrame()) OpenSaveOptions(item);
    }

    internal void Submit(MainMenuItem item) => Activate(item, 1, submitDevice);

    internal void Activate(MainMenuItem item, int direction, InputDevice device = null)
    {
        if (!Accepts(item)) return;
        if (item.Action == MainMenuAction.Music || item.Action == MainMenuAction.Sound)
        {
            audioSettings.Adjust(item.Action == MainMenuAction.Music, direction);
            Refresh(item);
            return;
        }
        confirmation = StartCoroutine(Confirm(item, device));
    }

    private IEnumerator Confirm(MainMenuItem item, InputDevice device)
    {
        yield return new WaitForSecondsRealtime(buttonConfirmationDelay);
        confirmation = null;
        switch (item.Action)
        {
            case MainMenuAction.Continue:
                var recent = SaveSlots.MostRecent();
                if (recent != null) StartGame(recent.number, device);
                break;
            case MainMenuAction.NewGame:
                int free = SaveSlots.FirstFree();
                if (free > 0) StartGame(free, device);
                else
                {
                    loadTitle.text = "Save Slots Full";
                    Show(loadPanel);
                }
                break;
            case MainMenuAction.Load:
                loadTitle.text = "Load Game";
                Show(loadPanel);
                break;
            case MainMenuAction.Options:
                Show(optionsPanel);
                break;
            case MainMenuAction.Slot:
                StartGame(item.SlotNumber, device);
                break;
            case MainMenuAction.Back:
            case MainMenuAction.KeepSave:
                Back();
                break;
            case MainMenuAction.DeleteSave:
                SaveSlots.Delete(pendingDelete.SlotNumber);
                Back();
                break;
            case MainMenuAction.Quit:
                Application.Quit();
                break;
        }
    }

    internal void OpenSaveOptions(MainMenuItem item)
    {
        if (!Accepts(item) || item.Action != MainMenuAction.Slot || SaveSlots.Get(item.SlotNumber) == null) return;
        pendingDelete = item;
        deleteTitle.text = $"Delete Save {item.SlotNumber}?";
        Show(deletePanel);
    }

    private void Back()
    {
        if (currentPanel == deletePanel)
        {
            Show(loadPanel, pendingDelete);
            pendingDelete = null;
        }
        else Show(homePanel);
    }

    private void StartGame(int number, InputDevice device)
    {
        // The Hub reads the selected slot when its scene objects initialize.
        if (!FadeHandler.Instance.TryLoadScene(GameSession.DefaultHubScene,
            scene => LocalMultiplayer.RequestCharacterSelection(scene, device))) return;
        SaveSlots.Open(number);
        leaving = true;
        currentPanel.Hide();
    }

    private void Show(UITween panel, MainMenuItem preferred = null, bool immediately = false)
    {
        currentPanel?.Hide();
        currentPanel = panel;
        currentGroup = panel.GetComponent<CanvasGroup>();
        available.Clear();
        foreach (var item in panel.GetComponentsInChildren<MainMenuItem>(true))
        {
            Refresh(item);
            if (item.gameObject.activeSelf) available.Add(item);
        }
        for (int i = 0; i < available.Count; i++)
            available[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = available[(i + available.Count - 1) % available.Count],
                selectOnDown = available[(i + 1) % available.Count]
            };
        if (immediately) panel.ShowImmediately();
        else panel.Show();
        Select(preferred != null ? preferred : available.Count > 0 ? available[0] : null);
    }

    private void Select(MainMenuItem item) => events.SetSelectedGameObject(item != null ? item.gameObject : null);

    private void Refresh(MainMenuItem item)
    {
        switch (item.Action)
        {
            case MainMenuAction.Continue:
                item.gameObject.SetActive(SaveSlots.MostRecent() != null);
                break;
            case MainMenuAction.Slot:
                var slot = SaveSlots.Get(item.SlotNumber);
                if (slot == null)
                {
                    item.Label = "Empty Slot";
                    break;
                }
                var lastUsed = new DateTime(slot.LastUsedUtc, DateTimeKind.Utc).ToLocalTime();
                item.Label = $"Save {slot.number} ({lastUsed.ToString("M/d/yyyy", CultureInfo.InvariantCulture)})";
                break;
            case MainMenuAction.Music:
                item.Label = $"Music Volume: < {audioSettings.MusicPercent}% >";
                break;
            case MainMenuAction.Sound:
                item.Label = $"Sound Volume: < {audioSettings.SoundPercent}% >";
                break;
        }
    }
}
