using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CharacterPicker : MonoBehaviour
{
    [SerializeField] private UITween panel;
    [SerializeField] private Button nina;
    [SerializeField] private Button jeremiah;
    [SerializeField] private TMP_Text playerLabel;
    [SerializeField] private InputSystemUIInputModule uiInput;

    private readonly Queue<InputDevice> waiting = new Queue<InputDevice>();
    private readonly List<InputDevice> available = new List<InputDevice>();
    private LocalMultiplayer multiplayer;
    private PlayerInputManager manager;
    private InputAction join;
    private InputAction cancel;
    private InputActionAsset originalUIActions;
    private InputActionAsset pickerActions;
    private InputActionAsset playerActions;
    private EventSystem eventSystem;
    private bool deselectOnBackgroundClick;
    private InputDevice[] devices;
    private string scheme;
    private Coroutine confirmation;

    internal bool IsChoosing => devices != null;

    internal void Listen(LocalMultiplayer local, PlayerInputManager playerManager)
    {
        if (join != null) return;
        multiplayer = local;
        manager = playerManager;
        playerActions = manager.playerPrefab.GetComponent<PlayerInput>().actions;
        if (manager.playerPrefab.TryGetComponent<PlayerCharacter>(out var character))
        {
            SetPreview(nina, character.DefaultOutfitPreview(CharacterId.Nina));
            SetPreview(jeremiah, character.DefaultOutfitPreview(CharacterId.Jeremiah));
        }
        eventSystem = uiInput.GetComponent<EventSystem>();
        deselectOnBackgroundClick = uiInput.deselectOnBackgroundClick;
        originalUIActions = uiInput.actionsAsset;
        pickerActions = Instantiate(playerActions);
        uiInput.actionsAsset = pickerActions;
        cancel = uiInput.cancel.action;
        cancel.performed += OnCancel;
        join = playerActions.FindAction("Player/Join", true).Clone();
        join.performed += OnJoin;
        join.Enable();
        nina.onClick.AddListener(ChooseNina);
        jeremiah.onClick.AddListener(ChooseJeremiah);
        panel.HideImmediately();
    }

    internal void StopListening()
    {
        if (join == null) return;
        if (confirmation != null) StopCoroutine(confirmation);
        confirmation = null;
        join.Dispose();
        join = null;
        cancel.performed -= OnCancel;
        if (nina != null) nina.onClick.RemoveListener(ChooseNina);
        if (jeremiah != null) jeremiah.onClick.RemoveListener(ChooseJeremiah);
        if (uiInput != null) uiInput.actionsAsset = originalUIActions;
        if (uiInput != null) uiInput.deselectOnBackgroundClick = deselectOnBackgroundClick;
        if (panel != null) panel.HideImmediately();
        Destroy(pickerActions);
        waiting.Clear();
        devices = null;
    }

    private void OnJoin(InputAction.CallbackContext context)
    {
        var device = context.control.device;
        if (FadeHandler.IsTransitioning || GameMenu.BlocksGameplay || manager.playerCount >= manager.maxPlayerCount ||
            PlayerInput.FindFirstPairedToDevice(device) != null || waiting.Contains(device) ||
            (devices != null && System.Array.IndexOf(devices, device) >= 0))
            return;

        waiting.Enqueue(device);
        OpenNext();
    }

    private void OpenNext()
    {
        while (!IsChoosing && manager.playerCount < manager.maxPlayerCount && waiting.Count > 0)
        {
            var initiator = waiting.Dequeue();
            if (!initiator.added || PlayerInput.FindFirstPairedToDevice(initiator) != null) continue;
            available.Clear();
            foreach (var device in InputSystem.devices)
                if (PlayerInput.FindFirstPairedToDevice(device) == null) available.Add(device);
            if (!InputControlScheme.FindControlSchemeForDevices(available, playerActions.controlSchemes,
                    out var match, out var result, initiator))
                continue;

            using (result)
            {
                devices = new InputDevice[result.devices.Count];
                for (int i = 0; i < devices.Length; i++)
                    devices[i] = result.devices[i];
            }
            scheme = match.name;
            pickerActions.devices = devices;
            uiInput.deselectOnBackgroundClick = false;
            nina.interactable = !multiplayer.IsTaken(CharacterId.Nina);
            jeremiah.interactable = !multiplayer.IsTaken(CharacterId.Jeremiah);
            SetNavigation(nina, null, jeremiah.interactable ? jeremiah : null);
            SetNavigation(jeremiah, nina.interactable ? nina : null, null);
            playerLabel.text = $"PLAYER {manager.playerCount + 1}";
            panel.Show();
        }
        if (manager.playerCount >= manager.maxPlayerCount) waiting.Clear();
    }

    private static void SetNavigation(Button button, Button left, Button right)
    {
        var navigation = button.navigation;
        navigation.mode = Navigation.Mode.Explicit;
        navigation.selectOnLeft = left;
        navigation.selectOnRight = right;
        button.navigation = navigation;
    }

    private static void SetPreview(Button button, Sprite sprite)
    {
        if (sprite != null && button.image != null)
            button.image.sprite = sprite;
    }

    private void LateUpdate()
    {
        if (!IsChoosing || confirmation != null) return;
        var selected = eventSystem.currentSelectedGameObject;
        if ((selected == nina.gameObject && nina.IsInteractable()) ||
            (selected == jeremiah.gameObject && jeremiah.IsInteractable()))
            return;

        // UITween opens the CanvasGroup to input once it reaches its visible position.
        if (nina.IsInteractable()) eventSystem.SetSelectedGameObject(nina.gameObject);
        else if (jeremiah.IsInteractable()) eventSystem.SetSelectedGameObject(jeremiah.gameObject);
    }

    private void Update()
    {
        if (!IsChoosing) return;
        foreach (var device in devices)
        {
            if (device.added) continue;
            if (confirmation != null) StopCoroutine(confirmation);
            confirmation = null;
            Close();
            break;
        }
    }

    private void ChooseNina() => Choose(CharacterId.Nina);
    private void ChooseJeremiah() => Choose(CharacterId.Jeremiah);

    private void Choose(CharacterId id)
    {
        if (IsChoosing && confirmation == null && !multiplayer.IsTaken(id))
            confirmation = StartCoroutine(Confirm(id));
    }

    private IEnumerator Confirm(CharacterId id)
    {
        yield return new WaitForSecondsRealtime(0.13f);
        confirmation = null;
        multiplayer.JoinAs(id, scheme, devices);
        Close();
    }

    private void OnCancel(InputAction.CallbackContext context)
    {
        if (IsChoosing && confirmation == null)
            Close();
    }

    private void Close()
    {
        devices = null;
        pickerActions.devices = null;
        uiInput.deselectOnBackgroundClick = deselectOnBackgroundClick;
        eventSystem.SetSelectedGameObject(null);
        panel.Hide();
        OpenNext();
    }
}
