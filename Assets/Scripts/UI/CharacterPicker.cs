using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CharacterPicker : MonoBehaviour
{
    private const float RosterSlideDuration = 0.2f;

    [SerializeField] private UITween panel;
    [SerializeField] private Button nina;
    [SerializeField] private Button jeremiah;
    [SerializeField] private Button addPlayer;
    [SerializeField] private ScrollRect roster;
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
    private Material ninaPreviewMaterial;
    private Material jeremiahPreviewMaterial;
    private CharacterData first, second;
    private GameObject lastSelection;
    private float lastViewportWidth;
    private Tween rosterSlide;
    private readonly List<(Button button, Material palette)> profiles = new();
    private bool choosingBase;
    private readonly List<Button> rosterButtons = new();
    private readonly List<Button> navigation = new();

    internal bool IsChoosing => devices != null;

    internal void Listen(LocalMultiplayer local, PlayerInputManager playerManager)
    {
        if (join != null) return;
        multiplayer = local;
        manager = playerManager;
        playerActions = manager.playerPrefab.GetComponent<PlayerInput>().actions;
        RefreshRoster();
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
        addPlayer.onClick.AddListener(BeginCreation);
        PlayerCharacter.OutfitCollectionOverridden += RefreshOutfits;
        panel.HideImmediately();
    }

    internal void StopListening()
    {
        if (join == null) return;
        PlayerCharacter.OutfitCollectionOverridden -= RefreshOutfits;
        rosterSlide?.Kill();
        if (confirmation != null) StopCoroutine(confirmation);
        confirmation = null;
        join.Dispose();
        join = null;
        cancel.performed -= OnCancel;
        if (nina != null) nina.onClick.RemoveListener(ChooseNina);
        if (jeremiah != null) jeremiah.onClick.RemoveListener(ChooseJeremiah);
        addPlayer.onClick.RemoveListener(BeginCreation);
        if (uiInput != null) uiInput.actionsAsset = originalUIActions;
        if (uiInput != null) uiInput.deselectOnBackgroundClick = deselectOnBackgroundClick;
        if (panel != null) panel.HideImmediately();
        Destroy(pickerActions);
        waiting.Clear();
        devices = null;
    }

    private void OnJoin(InputAction.CallbackContext context)
    {
        if (!DeveloperConsole.BlocksInput && !FadeHandler.IsTransitioning) RequestJoin(context.control.device);
    }

    // Scene entry may queue the initiating device while the fade is still covering the Hub.
    internal void RequestJoin(InputDevice device)
    {
        if (join == null || device == null || !device.added || GameMenu.BlocksGameplay || manager.playerCount >= manager.maxPlayerCount ||
            PlayerInput.FindFirstPairedToDevice(device) != null || waiting.Contains(device) ||
            (devices != null && System.Array.IndexOf(devices, device) >= 0))
            return;

        waiting.Enqueue(device);
        OpenNext();
    }

    private void OpenNext()
    {
        if (DeveloperConsole.BlocksInput || GameMenu.BlocksGameplay || FadeHandler.IsTransitioning) return;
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
            choosingBase = false;
            RefreshRoster();
            transform.SetAsLastSibling();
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

    private void BeginCreation()
    {
        if (!IsChoosing || confirmation != null) return;
        choosingBase = true;
        RefreshRoster();
        eventSystem.SetSelectedGameObject(nina.gameObject);
    }

    private void BackToRoster()
    {
        choosingBase = false;
        RefreshRoster();
        eventSystem.SetSelectedGameObject(addPlayer.gameObject);
    }

    private void RefreshRoster()
    {
        if (!manager.playerPrefab.TryGetComponent<PlayerCharacter>(out var character)) return;
        rosterSlide?.Kill();
        foreach (var entry in profiles)
        {
            entry.button.gameObject.SetActive(false);
            Destroy(entry.button.gameObject);
            Destroy(entry.palette);
        }
        profiles.Clear();
        first = choosingBase ? CharacterData.NewProfile(CharacterId.Nina) : CharacterData.Load(CharacterId.Nina);
        second = choosingBase ? CharacterData.NewProfile(CharacterId.Jeremiah) : CharacterData.Load(CharacterId.Jeremiah);
        SetPreview(nina, character, first, ref ninaPreviewMaterial);
        SetPreview(jeremiah, character, second, ref jeremiahPreviewMaterial);
        addPlayer.gameObject.SetActive(!choosingBase);
        playerLabel.text = choosingBase ? "Choose a starting look" : $"PLAYER {manager.playerCount + 1}";

        rosterButtons.Clear();
        AddRosterButton(nina);
        AddRosterButton(jeremiah);
        if (!choosingBase)
        {
            for (int number = 1; number <= CharacterData.CustomCount; number++)
            {
                var data = CharacterData.LoadCustom(number);
                var button = Instantiate(nina, roster.content);
                Material palette = null;
                SetPreview(button, character, data, ref palette);
                button.onClick.AddListener(() => Choose(data));
                profiles.Add((button, palette));
                AddRosterButton(button);
            }
            addPlayer.transform.SetAsLastSibling();
            AddRosterButton(addPlayer);
        }

        navigation.Clear();
        foreach (var button in rosterButtons)
            if (button.interactable) navigation.Add(button);

        for (int i = 0; i < navigation.Count; i++)
            SetNavigation(navigation[i], i > 0 ? navigation[i - 1] : null,
                i + 1 < navigation.Count ? navigation[i + 1] : null);
        roster.StopMovement();
        roster.content.anchoredPosition = Vector2.zero;
        lastSelection = null;
    }

    private void RefreshOutfits()
    {
        if (IsChoosing && confirmation == null) RefreshRoster();
    }

    private void AddRosterButton(Button button)
    {
        if (button.gameObject.activeSelf) rosterButtons.Add(button);
    }

    private void SetPreview(Button button, PlayerCharacter character, CharacterData data, ref Material previewMaterial)
    {
        button.gameObject.SetActive(data != null);
        if (data == null) return;
        var id = data.characterId;
        button.interactable = choosingBase || !multiplayer.IsTaken(id, data.profileNumber);
        var image = button.image;
        var sprite = character.ProfilePreview(data);
        if (image == null || sprite == null) return;
        image.sprite = sprite;

        var palette = character.CreateUiPalette(id, data.hairColor, data.skinColor);
        if (palette == null) return;
        Destroy(previewMaterial);
        previewMaterial = palette;
        image.material = palette;
    }

    private void OnDestroy()
    {
        rosterSlide?.Kill();
        Destroy(ninaPreviewMaterial);
        Destroy(jeremiahPreviewMaterial);
        foreach (var entry in profiles) Destroy(entry.palette);
    }

    private void LateUpdate()
    {
        if (DeveloperConsole.BlocksInput || !IsChoosing || confirmation != null || navigation.Count == 0) return;
        // Let the pointer take over the row for clicks, drags, and wheel scrolling.
        if (uiInput.leftClick?.action?.IsPressed() == true ||
            uiInput.scrollWheel?.action?.ReadValue<Vector2>().sqrMagnitude > 0f)
        {
            rosterSlide?.Kill();
            return;
        }

        var selected = eventSystem.currentSelectedGameObject;
        Button focused = null;
        foreach (var button in navigation)
            if (selected == button.gameObject)
            {
                focused = button;
                break;
            }
        if (focused == null)
        {
            focused = navigation[0];
            if (focused.IsInteractable()) eventSystem.SetSelectedGameObject(focused.gameObject);
        }

        float viewportWidth = roster.viewport.rect.width;
        bool layoutChanged = lastSelection == null || !Mathf.Approximately(lastViewportWidth, viewportWidth);
        bool selectionChanged = focused.gameObject != lastSelection;
        if (!layoutChanged && !selectionChanged) return;

        if (layoutChanged) UpdateRosterLayout(viewportWidth);
        CenterRoster(focused, lastSelection != null && selectionChanged);
        lastSelection = focused.gameObject;
        lastViewportWidth = viewportWidth;
    }

    private void UpdateRosterLayout(float width)
    {
        // Give the clamped ScrollRect enough space to center even the first or last card.
        var layout = roster.content.GetComponent<HorizontalLayoutGroup>();
        var first = (RectTransform)rosterButtons[0].transform;
        var last = (RectTransform)rosterButtons[rosterButtons.Count - 1].transform;
        int left = Mathf.Max(0, Mathf.CeilToInt((width - first.rect.width) * 0.5f));
        int right = Mathf.Max(0, Mathf.CeilToInt((width - last.rect.width) * 0.5f));
        layout.padding = new RectOffset(left, right, layout.padding.top, layout.padding.bottom);
        LayoutRebuilder.ForceRebuildLayoutImmediate(roster.content);
    }

    private void CenterRoster(Button focused, bool animate)
    {
        rosterSlide?.Kill();
        roster.StopMovement();
        var content = roster.content;
        var card = (RectTransform)focused.transform;
        float center = roster.viewport.InverseTransformPoint(card.TransformPoint(card.rect.center)).x;
        Vector2 target = content.anchoredPosition + Vector2.right * (roster.viewport.rect.center.x - center);
        if (!animate)
        {
            content.anchoredPosition = target;
            return;
        }

        rosterSlide = DOTween.To(() => content.anchoredPosition, position => content.anchoredPosition = position,
                target, RosterSlideDuration)
            .SetEase(Ease.OutCubic)
            .SetUpdate(true)
            .SetRecyclable(false);
    }

    private void Update()
    {
        if (!IsChoosing)
        {
            if (waiting.Count > 0) OpenNext();
            return;
        }
        foreach (var device in devices)
        {
            if (device.added) continue;
            if (confirmation != null) StopCoroutine(confirmation);
            confirmation = null;
            Close();
            break;
        }
    }

    private void ChooseNina() => Choose(first);
    private void ChooseJeremiah() => Choose(second);

    private void Choose(CharacterData data)
    {
        if (IsChoosing && confirmation == null && data != null && !multiplayer.IsTaken(data.characterId, data.profileNumber))
            confirmation = StartCoroutine(Confirm(data));
    }

    private IEnumerator Confirm(CharacterData data)
    {
        yield return new WaitForSecondsRealtime(0.13f);
        confirmation = null;
        var player = multiplayer.JoinProfile(data, scheme, devices);
        bool customize = choosingBase && player != null;
        if (customize) data.RegisterProfile();
        Close();
        if (customize) CustomizeMenu.OpenForNewPlayer(player);
    }

    private void OnCancel(InputAction.CallbackContext context)
    {
        if (!DeveloperConsole.BlocksInput && IsChoosing && confirmation == null)
        {
            if (!choosingBase) Close();
            else BackToRoster();
        }
    }

    private void Close()
    {
        rosterSlide?.Kill();
        devices = null;
        pickerActions.devices = null;
        uiInput.deselectOnBackgroundClick = deselectOnBackgroundClick;
        eventSystem.SetSelectedGameObject(null);
        panel.Hide();
    }
}
