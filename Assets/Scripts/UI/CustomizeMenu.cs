using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CustomizeMenu : MonoBehaviour
{
    private enum Tab { Outfits, Hair, Skin }
    private static readonly Color InactiveTabText =  new Color32(105, 79, 98, 255);

    [SerializeField] private UITween panel;
    [SerializeField] private InputSystemUIInputModule uiInput;
    [SerializeField] private Collider2D wardrobe;
    [SerializeField] private TMP_Text heading;
    [SerializeField] private Image preview;
    [SerializeField] private GridLayoutGroup grid;
    [SerializeField] private Sprite activeTabSprite, inactiveTabSprite;
    [SerializeField] private Button[] tabs;
    [SerializeField] private Button backButton, rotateLeftButton, rotateRightButton;
    [SerializeField] private RectTransform previewWindow;
    [SerializeField] private ScrollRect scroll;
    [SerializeField] private CustomizeChoice choicePrefab;
    [SerializeField] private Image previousTabGlyph, nextTabGlyph, rotateLeftGlyph, rotateRightGlyph;
    [SerializeField] private CanvasGroup choicesGroup;
    [SerializeField] private TMP_Text outfitName;
    [SerializeField] private TMP_Text outfitDescription;
    [SerializeField, Min(0f)] private float interactionRange = 0.9f;

    private static CustomizeMenu hubMenu;
    private static readonly Dictionary<PlayerInput, CustomizeMenu> playerMenus = new();
    private bool playerMenu;
    private GameObject inputRoot;
    private int closedFrame = -1;
    internal static bool BlocksGameplay(PlayerInput player) => player != null && playerMenus.TryGetValue(player, out var menu) &&
        menu != null && (menu.owner != null || menu.closedFrame == Time.frameCount);
    internal Transform InteractionTarget => wardrobe.transform;

    private readonly List<InputAction> previouslyEnabled = new();
    private readonly List<OutfitData> outfits = new();
    private readonly List<Button> choices = new();
    private readonly List<Image> portraits = new(), selectionFrames = new(), equippedFrames = new();
    private readonly List<Material> choiceMaterials = new();
    private readonly List<CustomizeChoice> choicePool = new();
    private PlayerInput owner;
    private PlayerCharacter character;
    private readonly MenuNavigationInput navigationInput = new();
    private BaseEventData submitEvent;
    private string previousMap;
    private EventSystem events;
    private CanvasGroup panelGroup;
    private InputAction submit, cancel, previousTab, nextTab, rotateLeft, rotateRight;
    private RectTransform gridContent;
    private Canvas canvas;
    private LevelCameraRig cameras;
    private Rect lastViewport;
    private float lastCanvasScale;
    private int columns = 4;
    private Material previewMaterial;
    private GameObject lastSelection;
    private Tab tab;
    private int facing, openedFrame;
    private bool acceptingInput, outfitRefreshPending;
    private static bool InputBlocked => GameMenu.BlocksGameplay || LocalMultiplayer.IsChoosingCharacter ||
        DeveloperConsole.BlocksInput;
    private bool AcceptingInput => acceptingInput && !InputBlocked;
    private Vector3 wardrobeRestScale;
    private Sequence wardrobeBounce;
    private Tween choicesFade, previewTween, scrollTween;
    private PlayerInteractionPrompts prompts;
    private Vector2 authoredPanelSize;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        hubMenu = null;
        playerMenus.Clear();
    }

    private void Awake()
    {
        canvas = GetComponentInParent<Canvas>().rootCanvas;
        cameras = FindFirstObjectByType<LevelCameraRig>();
        panelGroup = panel.GetComponent<CanvasGroup>();
        wardrobeRestScale = wardrobe.transform.localScale;
        gridContent = (RectTransform)grid.transform;
        authoredPanelSize = ((RectTransform)panel.transform).sizeDelta;
        foreach (var choice in grid.GetComponentsInChildren<CustomizeChoice>(true))
            RegisterChoice(choice);
        backButton.gameObject.SetActive(false);
        HideOutfitDescription();
        for (int i = 0; i < tabs.Length; i++)
        {
            var next = (Tab)i;
            tabs[i].onClick.AddListener(() => { if (AcceptingInput) ShowTab(next); });
        }
        rotateLeftButton.onClick.AddListener(() => Rotate(-1, false));
        rotateRightButton.onClick.AddListener(() => Rotate(1, false));
        panel.HideImmediately();
    }

    private void CreateInput()
    {
        var sourceInput = uiInput;
        inputRoot = new GameObject("Customization Input");
        inputRoot.SetActive(false);
        inputRoot.transform.SetParent(transform, false);
        var playerEvents = inputRoot.AddComponent<MultiplayerEventSystem>();
        playerEvents.sendNavigationEvents = false;
        playerEvents.playerRoot = gameObject;
        events = playerEvents;
        uiInput = inputRoot.AddComponent<InputSystemUIInputModule>();
        uiInput.move = sourceInput.move;
        uiInput.submit = sourceInput.submit;
        uiInput.cancel = sourceInput.cancel;
        uiInput.point = sourceInput.point;
        uiInput.leftClick = sourceInput.leftClick;
        uiInput.rightClick = sourceInput.rightClick;
        uiInput.scrollWheel = sourceInput.scrollWheel;
        uiInput.deselectOnBackgroundClick = false;
        submitEvent = new BaseEventData(events);
    }

    private void OnEnable()
    {
        if (hubMenu == null) hubMenu = this;
        PlayerCharacter.OutfitCollectionOverridden += QueueOutfitRefresh;
    }

    private void QueueOutfitRefresh() => outfitRefreshPending = owner != null;

    internal static CustomizeMenu FindTarget(PlayerInput player, Vector2 origin)
    {
        var menu = hubMenu;
        if (menu == null || menu.wardrobe == null || !menu.wardrobe.isActiveAndEnabled ||
            menu.gameObject.scene != player.gameObject.scene || GameMenu.BlocksGameplay ||
            FadeHandler.IsTransitioning || LocalMultiplayer.IsChoosingCharacter) return null;
        Vector2 target = menu.wardrobe.ClosestPoint(origin);
        if ((target - origin).sqrMagnitude > menu.interactionRange * menu.interactionRange ||
            !CarryPlacement.CanReach(origin, target, Physics2D.DefaultRaycastLayers, menu.wardrobe)) return null;
        return menu;
    }

    internal void Open(PlayerInput player)
    {
        Open(player, true);
    }

    internal static void OpenForNewPlayer(PlayerInput player) => hubMenu.Open(player, false);

    private void Open(PlayerInput player, bool fromWardrobe)
    {
        if (!playerMenu)
        {
            if (!playerMenus.TryGetValue(player, out var menu) || menu == null)
            {
                menu = Instantiate(this, transform.parent);
                // Shared Hub menus draw above every player's wardrobe, regardless of join order.
                menu.transform.SetAsFirstSibling();
                menu.panel.CopyPresentationFrom(panel);
                menu.playerMenu = true;
                playerMenus[player] = menu;
            }
            menu.Open(player, fromWardrobe);
            return;
        }
        if (owner != null) return;
        if (GameMenu.BlocksGameplay || FadeHandler.IsTransitioning || LocalMultiplayer.IsChoosingCharacter ||
            !player.inputIsActive || player.hasMissingRequiredDevices) return;
        var playerCharacter = player.GetComponent<PlayerCharacter>();
        var ui = player.actions?.FindActionMap("UI");
        if (playerCharacter == null || playerCharacter.Data == null || ui == null) return;

        owner = player;
        prompts = player.GetComponent<PlayerInteractionPrompts>();
        character = playerCharacter;
        previousMap = player.currentActionMap?.name;
        previouslyEnabled.Clear();
        foreach (var action in player.actions)
            if (action.enabled) previouslyEnabled.Add(action);
        if (inputRoot == null) CreateInput();
        owner.SwitchCurrentActionMap(ui.name);
        uiInput.actionsAsset = owner.actions;
        inputRoot.SetActive(true);
        navigationInput.Bind(ui.FindAction("Navigate", true));
        submit = ui.FindAction("Submit");
        cancel = ui.FindAction("Cancel");
        previousTab = ui.FindAction("CustomizePreviousTab");
        nextTab = ui.FindAction("CustomizeNextTab");
        rotateLeft = ui.FindAction("CustomizeRotateLeft");
        rotateRight = ui.FindAction("CustomizeRotateRight");
        RefreshGlyphs();
        openedFrame = Time.frameCount;
        acceptingInput = false;
        facing = 0;
        events.SetSelectedGameObject(null);
        panel.Show();
        LayoutForViewport(true);
        ShowTab(Tab.Outfits);
        UpdatePreviewPalette();
        GameSession.instance?.SetHubMusicArea(HubMusicArea.Customization);
        if (!fromWardrobe) return;
        UIAudio.PlayBigPress();
        wardrobeBounce?.Kill();
        var dresser = wardrobe.transform;
        dresser.localScale = wardrobeRestScale;
        wardrobeBounce = DOTween.Sequence().SetUpdate(true).SetRecyclable(false)
            .Append(dresser.DOScale(Vector3.Scale(wardrobeRestScale, new Vector3(1.12f, 0.87f, 1f)), 0.06f))
            .Append(dresser.DOScale(Vector3.Scale(wardrobeRestScale, new Vector3(0.96f, 1.08f, 1f)), 0.08f))
            .Append(dresser.DOScale(wardrobeRestScale, 0.09f).SetEase(Ease.OutCubic))
            .OnKill(() => wardrobeBounce = null);
    }

    private void Update()
    {
        if (ReferenceEquals(owner, null)) return;
        if (owner == null || !owner.isActiveAndEnabled || !owner.inputIsActive || owner.hasMissingRequiredDevices ||
            FadeHandler.IsTransitioning)
        {
            Close();
            return;
        }
        RefreshGlyphs();
        // Each wardrobe has its own event system, which otherwise keeps processing
        // pointer input while a shared menu or the character picker is open.
        events.enabled = !InputBlocked;
        if (InputBlocked)
        {
            acceptingInput = false;
            return;
        }
        if (outfitRefreshPending)
        {
            outfitRefreshPending = false;
            ShowTab(tab);
        }
        if (!acceptingInput)
        {
            acceptingInput = panelGroup.interactable && Time.frameCount > openedFrame && !submit.IsPressed() &&
                !cancel.IsPressed() && previousTab?.IsPressed() != true && nextTab?.IsPressed() != true &&
                rotateLeft?.IsPressed() != true && rotateRight?.IsPressed() != true;
            if (acceptingInput && events.currentSelectedGameObject == null) SelectEquippedChoice();
            return;
        }
        if (cancel.WasPressedThisFrame()) Close();
        else if (previousTab?.WasPressedThisFrame() == true) CycleTab(-1);
        else if (nextTab?.WasPressedThisFrame() == true) CycleTab(1);
        else if (rotateLeft?.WasPressedThisFrame() == true) Rotate(-1, true);
        else if (rotateRight?.WasPressedThisFrame() == true) Rotate(1, true);
    }

    private void RefreshGlyphs()
    {
        SetGlyph(previousTabGlyph, previousTab);
        SetGlyph(nextTabGlyph, nextTab);
        SetGlyph(rotateLeftGlyph, rotateLeft);
        SetGlyph(rotateRightGlyph, rotateRight);
    }

    private void SetGlyph(Image image, InputAction action)
    {
        var sprite = prompts != null ? prompts.IconFor(action) : null;
        image.sprite = sprite;
        image.enabled = sprite != null;
    }

    private void LateUpdate()
    {
        if (owner != null) LayoutForViewport(false);
        if (panel.gameObject.activeSelf)
        {
            var rect = (RectTransform)panel.transform;
            Vector2 position = rect.anchoredPosition * canvas.scaleFactor;
            rect.anchoredPosition = new Vector2(Mathf.Round(position.x), Mathf.Round(position.y)) / canvas.scaleFactor;
            gridContent.anchoredPosition = Vector2.up * Mathf.Round(gridContent.anchoredPosition.y);
        }
        if (!AcceptingInput) return;
        UpdateOutfitDescription();
        var selected = events.currentSelectedGameObject;
        if (selected == null || !selected.activeInHierarchy || !selected.transform.IsChildOf(panel.transform))
        {
            SelectEquippedChoice();
            return;
        }
        bool moved = navigationInput.Process(events, uiInput);
        if (!moved && submit.WasPerformedThisFrame())
        {
            submitEvent.Reset();
            ExecuteEvents.Execute(events.currentSelectedGameObject, submitEvent, ExecuteEvents.submitHandler);
        }
        selected = events.currentSelectedGameObject;
        if (selected == null || selected == lastSelection) return;
        lastSelection = selected;
        for (int i = 0; i < choices.Count; i++)
        {
            var frame = selectionFrames[i];
            frame.enabled = choices[i].gameObject == selected;
            if (!frame.enabled) continue;
            frame.canvasRenderer.SetAlpha(0f);
            frame.CrossFadeAlpha(1f, 0.1f, true);
        }
        scrollTween?.Kill();
        if (!selected.transform.IsChildOf(gridContent)) return;
        Canvas.ForceUpdateCanvases();
        var viewport = scroll.viewport;
        var item = (RectTransform)selected.transform;
        float top = viewport.InverseTransformPoint(item.TransformPoint(new Vector3(0f, item.rect.yMax))).y;
        float bottom = viewport.InverseTransformPoint(item.TransformPoint(new Vector3(0f, item.rect.yMin))).y;
        float offset = top > viewport.rect.yMax ? viewport.rect.yMax - top :
            bottom < viewport.rect.yMin ? viewport.rect.yMin - bottom : 0f;
        if (Mathf.Abs(offset) >= 0.5f)
        {
            scroll.StopMovement();
            scrollTween = DOTween.To(() => gridContent.anchoredPosition.y,
                y => gridContent.anchoredPosition = Vector2.up * Mathf.Round(y),
                gridContent.anchoredPosition.y + offset, 0.12f).SetUpdate(true).SetEase(Ease.OutCubic);
        }
    }

    private void CycleTab(int delta)
    {
        int next = ((int)tab + delta + tabs.Length) % tabs.Length;
        ShowTab((Tab)next);
        tabs[next].GetComponent<ButtonTween>().PlayPressFeedback();
    }

    private void ShowTab(Tab next)
    {
        scrollTween?.Kill();
        choicesFade?.Kill();
        choicesGroup.alpha = 0f;
        choicesFade = DOTween.To(() => choicesGroup.alpha, a => choicesGroup.alpha = a, 1f, 0.16f)
            .SetUpdate(true).SetEase(Ease.OutQuad);
        tab = next;
        ClearChoices();
        for (int i = 0; i < tabs.Length; i++)
        {
            bool active = i == (int)tab;
            tabs[i].image.sprite = active ? activeTabSprite : inactiveTabSprite;
            var label = tabs[i].GetComponentInChildren<TMP_Text>();
            label.DOKill();
            DOTween.To(() => label.color, color => label.color = color,
                active ? Color.white : InactiveTabText, 0.12f).SetTarget(label).SetUpdate(true);
        }
        var data = character.Data;
        switch (tab)
        {
            case Tab.Outfits:
                outfits.Clear();
                foreach (var outfit in character.UnlockedOutfits())
                {
                    outfits.Add(outfit);
                    AddChoice(outfit.Facing(0), data.hairColor, data.skinColor);
                }
                break;
            case Tab.Hair:
                for (int i = 0; i < CharacterAppearance.HairColors.Length; i++)
                    AddChoice(character.MapIcon, i, data.skinColor);
                break;
            case Tab.Skin:
                for (int i = 0; i < CharacterAppearance.SkinColors.Length; i++)
                    AddChoice(character.MapIcon, data.hairColor, i);
                break;
        }
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(gridContent);
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1f;
        WireChoiceNavigation();
        UpdateEquippedHighlight();
        if (acceptingInput) SelectEquippedChoice();
    }

    private void AddChoice(Sprite sprite, int hair, int skin)
    {
        int index = choices.Count;
        if (index == choicePool.Count)
        {
            RegisterChoice(Instantiate(choicePrefab, gridContent));
        }
        var choice = choicePool[index];
        var portrait = choice.Portrait;
        portrait.sprite = sprite;
        var material = character.CreateUiPalette(character.Data.characterId, hair, skin);
        portrait.material = material;
        choiceMaterials.Add(material);
        choices.Add(choice.Button);
        portraits.Add(portrait);
        FitItemPortrait(portrait);
        choice.SelectionFrame.enabled = false;
        selectionFrames.Add(choice.SelectionFrame);
        equippedFrames.Add(choice.EquippedFrame);
        choice.gameObject.SetActive(true);
    }

    private void RegisterChoice(CustomizeChoice choice)
    {
        int index = choicePool.Count;
        choice.Button.onClick.AddListener(() => EquipChoice(index));
        choicePool.Add(choice);
        choice.gameObject.SetActive(false);
    }

    private void EquipChoice(int index)
    {
        if (!AcceptingInput) return;
        var data = character.Data;
        switch (tab)
        {
            case Tab.Outfits: character.EquipOutfit(outfits[index].outfitId); break;
            case Tab.Hair: character.EquipColors(index, data.skinColor); break;
            case Tab.Skin: character.EquipColors(data.hairColor, index); break;
        }
        UpdatePreviewPalette();
        AnimatePreview(Vector2.down * 3);
        UpdateEquippedHighlight();
    }

    private int EquippedChoice() => tab switch
    {
        Tab.Outfits => outfits.FindIndex(outfit => outfit.outfitId == character.Data.equippedOutfitId),
        Tab.Hair => character.Data.hairColor,
        _ => character.Data.skinColor
    };

    private void UpdateEquippedHighlight()
    {
        int equipped = EquippedChoice();
        for (int i = 0; i < choices.Count; i++) equippedFrames[i].enabled = i == equipped;
    }

    private void SelectEquippedChoice()
    {
        lastSelection = null;
        events.SetSelectedGameObject(choices.Count > 0
            ? choices[Mathf.Clamp(EquippedChoice(), 0, choices.Count - 1)].gameObject
            : tabs[(int)tab].gameObject);
    }

    private void UpdatePreviewPalette()
    {
        Destroy(previewMaterial);
        var data = character.Data;
        previewMaterial = character.CreateUiPalette(data.characterId, data.hairColor, data.skinColor);
        preview.material = previewMaterial;
        preview.sprite = character.EquippedOutfit?.Facing(facing);
        FitSprite(preview, previewWindow.rect.size, 4);
    }

    private void Rotate(int delta, bool fromShortcut)
    {
        if (!AcceptingInput) return;
        facing = (facing + delta + 4) % 4;
        preview.sprite = character.EquippedOutfit?.Facing(facing);
        FitSprite(preview, previewWindow.rect.size, 4);
        AnimatePreview(Vector2.right * delta * 4);
        if (fromShortcut)
            (delta < 0 ? rotateLeftButton : rotateRightButton).GetComponent<ButtonTween>().PlayPressFeedback();
    }

    private void AnimatePreview(Vector2 offset)
    {
        previewTween?.Kill();
        var rect = preview.rectTransform;
        Vector2 rest = rect.anchoredPosition;
        rect.anchoredPosition = rest + offset;
        previewTween = DOVirtual.Float(1f, 0f, 0.16f,
            t => rect.anchoredPosition = rest + Vector2Int.RoundToInt(offset * t))
            .SetEase(Ease.OutCubic).SetUpdate(true);
    }

    private void WireChoiceNavigation()
    {
        for (int i = 0; i < tabs.Length; i++)
            Link(tabs[i], tabs[(i + tabs.Length - 1) % tabs.Length], tabs[(i + 1) % tabs.Length], rotateLeftButton,
                choices.Count > 0 ? choices[0] : rotateLeftButton);
        for (int i = 0; i < choices.Count; i++)
        {
            int nextRow = (i / columns + 1) * columns;
            Link(choices[i], i % columns != 0 ? choices[i - 1] : rotateRightButton,
                i + 1 < choices.Count && (i + 1) % columns != 0 ? choices[i + 1] : null,
                i >= columns ? choices[i - columns] : tabs[(int)tab],
                nextRow < choices.Count ? choices[Mathf.Min(i + columns, choices.Count - 1)] : rotateLeftButton);
        }
        var first = choices.Count > 0 ? choices[0] : tabs[(int)tab];
        var last = choices.Count > 0 ? choices[choices.Count - 1] : tabs[(int)tab];
        Link(rotateLeftButton, null, rotateRightButton, tabs[(int)tab], last);
        Link(rotateRightButton, rotateLeftButton, first, tabs[(int)tab], last);
    }

    private static void Link(Selectable button, Selectable left, Selectable right, Selectable up, Selectable down) =>
        button.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = left,
            selectOnRight = right, selectOnUp = up, selectOnDown = down };

    private void ClearChoices()
    {
        HideOutfitDescription();
        foreach (var choice in choices)
            choice.gameObject.SetActive(false);
        foreach (var material in choiceMaterials) Destroy(material);
        choices.Clear();
        choiceMaterials.Clear();
        portraits.Clear();
        selectionFrames.Clear();
        equippedFrames.Clear();
    }

    private void UpdateOutfitDescription()
    {
        if (outfitDescription == null || tab != Tab.Outfits) return;
        int focused = -1;
        for (int i = 0; i < outfits.Count; i++)
        {
            var choice = choicePool[i];
            if (choice.PointerOver)
            {
                focused = i;
                break;
            }
            if (choice.NavigationFocus) focused = i;
        }

        var outfit = focused >= 0 ? outfits[focused] : null;
        bool visible = outfit != null && !string.IsNullOrWhiteSpace(outfit.displayName) &&
            !string.IsNullOrWhiteSpace(outfit.description);
        if (visible)
        {
            outfitName.text = outfit.displayName;
            outfitDescription.text = outfit.description;
        }
        outfitDescription.transform.parent.gameObject.SetActive(visible);
    }

    private void HideOutfitDescription()
    {
        if (outfitDescription != null) outfitDescription.transform.parent.gameObject.SetActive(false);
    }

    private void Close()
    {
        if (ReferenceEquals(owner, null)) return;
        acceptingInput = false;
        HideOutfitDescription();
        closedFrame = Time.frameCount;
        if (events != null) events.SetSelectedGameObject(null);
        navigationInput.Unbind();
        if (inputRoot != null) inputRoot.SetActive(false);
        if (owner != null && owner.actions != null)
        {
            if (previousMap != null) owner.SwitchCurrentActionMap(previousMap);
            foreach (var action in owner.actions)
                if (previouslyEnabled.Contains(action)) action.Enable();
                else action.Disable();
        }
        owner = null;
        character = null;
        if (!AnyPlayerCustomizing()) GameSession.instance?.SetHubMusicArea(HubMusicArea.Main);
        if (panel != null) panel.Hide();
    }

    private void OnDisable()
    {
        PlayerCharacter.OutfitCollectionOverridden -= QueueOutfitRefresh;
        choicesFade?.Kill();
        scrollTween?.Kill();
        previewTween?.Kill();
        foreach (var button in tabs) button.GetComponentInChildren<TMP_Text>(true).DOKill();
        wardrobeBounce?.Kill();
        if (wardrobe != null) wardrobe.transform.localScale = wardrobeRestScale;
        Close();
        if (hubMenu == this) hubMenu = null;
        if (panel != null) panel.HideImmediately();
    }

    private void OnDestroy()
    {
        foreach (var material in choiceMaterials) Destroy(material);
        Destroy(previewMaterial);
    }

    private static bool AnyPlayerCustomizing()
    {
        foreach (var menu in playerMenus.Values)
            if (menu != null && menu.owner != null) return true;
        return false;
    }

    private void LayoutForViewport(bool force)
    {
        Rect viewport = canvas.pixelRect;
        if (cameras != null)
            for (int i = 0; i < LevelCameraRig.ViewCount; i++)
                if (cameras.TryGetPlayerView(i, out var camera, out var player) && player == owner)
                {
                    viewport = camera.pixelRect;
                    break;
                }
        float scale = canvas.scaleFactor;
        if (!force && viewport == lastViewport && Mathf.Approximately(scale, lastCanvasScale)) return;
        lastViewport = viewport;
        lastCanvasScale = scale;
        previewTween?.Kill();

        Rect screen = canvas.pixelRect;
        var menu = (RectTransform)transform;
        bool split = viewport.width < screen.width - 1f || viewport.height < screen.height - 1f;
        var card = outfitDescription != null ? (RectTransform)outfitDescription.transform.parent : null;
        // ContentSizeFitter can leave the hidden card at zero height. Reserve its space up front.
        float belowPanel = card != null ? Mathf.Max(32f, LayoutUtility.GetPreferredHeight(card)) - card.anchoredPosition.y : 0f;
        int artScale = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(viewport.width / (authoredPanelSize.x + 4f),
            viewport.height / (authoredPanelSize.y + belowPanel + 6))));
        // Center both panels as a unit so hovering doesn't push the card out of a split viewport.
        Vector2 center = new Vector2(Mathf.Round(viewport.center.x), Mathf.Round(viewport.center.y + belowPanel * artScale * 0.5f));
        menu.anchorMin = menu.anchorMax = new Vector2((center.x - screen.x) / screen.width, (center.y - screen.y) / screen.height);
        menu.anchoredPosition = Vector2.zero;
        int width = Mathf.RoundToInt(Mathf.Min(split ? 320f : authoredPanelSize.x, Mathf.Floor(viewport.width / artScale) - 8)) & ~1;
        int height = Mathf.RoundToInt(Mathf.Min(split ? 190f : authoredPanelSize.y, Mathf.Floor(viewport.height / artScale - belowPanel) - 8)) & ~1;
        var root = (RectTransform)panel.transform;
        root.localScale = Vector3.one * (artScale / scale);
        root.sizeDelta = new Vector2(width, height);

        LayoutCompact(width, height);
        lastSelection = null;
        grid.constraintCount = columns;
        foreach (var portrait in portraits) FitItemPortrait(portrait);
        FitSprite(preview, previewWindow.rect.size, 4);
        if (choices.Count > 0) WireChoiceNavigation();
    }

    private void LayoutCompact(int width, int height)
    {
        int previewWidth = Mathf.Clamp(width / 3, 34, 60);
        int right = previewWidth + 9;
        int available = width - right - 5;
        var headingRect = heading.rectTransform;
        if (headingRect.parent != panel.transform)
        {
            Box(headingRect.parent, 5, 3, width - 10, 14);
            headingRect.anchorMin = Vector2.zero;
            headingRect.anchorMax = Vector2.one;
            headingRect.offsetMin = headingRect.offsetMax = Vector2.zero;
        }
        else Box(headingRect, 5, 3, width - 10, 14);
        Box(previewWindow, 5, 37, previewWidth, height - 59);
        Box(rotateLeftButton.transform, 5, height - 21, 26, 16);
        Box(rotateRightButton.transform, previewWidth - 21, height - 21, 26, 16);
        Box(previousTabGlyph.transform, 5, 18, 16, 16);
        Box(nextTabGlyph.transform, width - 21, 18, 16, 16);
        int tabSpace = width - 48;
        int outfitsWidth = tabSpace * 2 / 5;
        int hairWidth = (tabSpace - outfitsWidth) / 2;
        Box(tabs[(int)Tab.Outfits].transform, 22, 18, outfitsWidth, 16);
        Box(tabs[(int)Tab.Hair].transform, 24 + outfitsWidth, 18, hairWidth, 16);
        Box(tabs[(int)Tab.Skin].transform, 26 + outfitsWidth + hairWidth, 18,
            tabSpace - outfitsWidth - hairWidth, 16);
        int gridHeight = height - 58;
        Box(scroll.viewport, right, 37, available, gridHeight);
        const int itemSide = 34;
        int innerWidth = available - grid.padding.horizontal;
        int cellSize = Mathf.Max(1, Mathf.Min(itemSide, gridHeight - grid.padding.vertical, innerWidth));
        columns = Mathf.Max(1, Mathf.FloorToInt((innerWidth + grid.spacing.x) / (cellSize + grid.spacing.x)));
        grid.cellSize = Vector2.one * cellSize;
    }

    private void FitItemPortrait(Image image)
    {
        if (image.sprite == null) return;
        Vector2 frame = image.sprite.rect.size;
        // The 16x20 wardrobe sprites carry their visible art in the bottom 16 rows.
        float topPadding = frame == new Vector2(16, 20) ? 4f : 0f;
        Vector2 visible = frame - Vector2.up * topPadding;
        Vector2 tile = grid.cellSize;
        float fit = Mathf.Min((tile.x - 2f) / visible.x, (tile.y - 2f) / visible.y);
        float spritePixel = Mathf.Max(1f, Mathf.Floor(fit)) * 0.875f;
        var rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.sizeDelta = frame * spritePixel;
        Vector2 inset = (tile - visible * spritePixel) * 0.5f;
        rect.anchoredPosition = new Vector2(inset.x, -inset.y + topPadding * spritePixel)
            + Vector2.one * spritePixel;
    }

    private static void FitSprite(Image image, Vector2 area, int padding)
    {
        if (image.sprite == null) return;
        Vector2 native = image.sprite.rect.size;
        int scale = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min((area.x - padding * 2) / native.x,
            (area.y - padding * 2) / native.y)));
        Vector2 size = native * scale;
        Box(image.transform, Mathf.FloorToInt((area.x - size.x) / 2), Mathf.FloorToInt((area.y - size.y) / 2),
            (int)size.x, (int)size.y);
    }

    private static void Box(Transform transform, int x, int y, int width, int height)
    {
        var rect = (RectTransform)transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

}
