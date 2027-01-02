using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UI;

public sealed class DuckShop : MonoBehaviour
{
    [SerializeField] private Canvas canvas;
    [SerializeField] private GraphicRaycaster raycaster;
    [SerializeField] private GameObject panel;
    [SerializeField] private ScrollRect scroll;
    [SerializeField] private GridLayoutGroup grid;
    [SerializeField] private DuckShopItem template;
    [SerializeField] private DuckCatalog catalog;
    [SerializeField] private Image preview, glyph;
    [SerializeField] private TMP_Text duckName, description, price, moneyText;
    [SerializeField] private Button purchase;
    [SerializeField] private Material palette;
    [Header("Animation")]
    [SerializeField] private RectTransform purchaseVisual;
    [SerializeField] private CanvasGroup panelGroup;
    [SerializeField, Min(.01f)] private float openDuration = .34f;
    [SerializeField, Min(.01f)] private float closeDuration = .23f;
    [SerializeField, Min(0f)] private float panelTravel = 100f;
    [SerializeField, Range(0f, .5f)] private float panelStretch = .16f;
    [SerializeField, Min(.01f)] private float selectionDuration = .18f;
    [SerializeField, Range(0f, .5f)] private float selectionStretch = .09f;
    [SerializeField, Min(.01f)] private float confirmationDuration = .23f;
    [SerializeField, Range(0f, .5f)] private float confirmationStretch = .13f;
    [SerializeField, Min(.01f)] private float moneyDuration = .48f;
    [SerializeField, Min(.01f)] private float previewWalkSpeed = .5f;

    private static DuckShop active;
    private static int closedFrame = -1;
    internal static bool BlocksGameplay => active != null || closedFrame == Time.frameCount;
    internal static bool IsOpen => active != null;
    internal static event System.Action<DuckShop> Closed;
    private static readonly Color32 Silhouette = new(0x0e, 0x07, 0x1b, 255);
    private static readonly string[] Replacements = { "Red", "Green", "Blue", "Yellow", "White", "Black", "Purple" };
    private readonly List<DuckShopItem> items = new();
    private readonly HashSet<InputAction> enabledActions = new();
    private readonly MenuNavigationInput navigation = new();
    private PlayerInput owner;
    private EventSystem events;
    private InputSystemUIInputModule module;
    private InputActionAsset previousActions;
    private InputAction submit, cancel, jump;
    private string previousMap;
    private bool previousNavigation, previousDeselect, accepting;
    private GameObject previousSelection;
    private float previousScale, previewStarted;
    private int openedFrame, columns, activationFrame = -1;
    private DuckShopItem selected;
    private Material previewPalette;
    private Tween panelTween, confirmationTween, selectionTween;
    private RectTransform panelRect, selectionVisual;
    private Vector2 panelPosition;
    private Vector3 panelScale, purchaseScale, selectionScale;
    private Quaternion purchaseRotation;
    private bool closing;
    private InputControl openingControl;
    private Tween moneyTween;
    private int displayedMoney;
    private DuckVisual selectedAppearance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        active = null;
        closedFrame = -1;
        Closed = null;
    }

    private void Awake()
    {
        panelRect = (RectTransform)panel.transform;
        panelPosition = panelRect.anchoredPosition;
        panelScale = panelRect.localScale;
        purchaseScale = purchaseVisual.localScale;
        purchaseRotation = purchaseVisual.localRotation;
        previewPalette = new Material(palette);
        preview.material = previewPalette;
        purchase.onClick.AddListener(Activate);
        template.gameObject.SetActive(false);
        SetVisible(false);
    }

    internal bool Open(PlayerInput player)
    {
        if (GameMenu.BlocksGameplay || player == null || !player.inputIsActive || player.hasMissingRequiredDevices ||
            FadeHandler.IsTransitioning || LocalMultiplayer.IsChoosingCharacter) return false;
        events = EventSystem.current;
        module = events != null ? events.currentInputModule as InputSystemUIInputModule : null;
        if (module == null || player.actions?.FindActionMap("UI") == null) return false;
        owner = player;
        active = this;
        previousScale = Time.timeScale;
        Time.timeScale = 0f;
        previousMap = owner.currentActionMap?.name;
        enabledActions.Clear();
        foreach (var action in owner.actions)
            if (action.enabled) enabledActions.Add(action);
        previousActions = module.actionsAsset;
        previousNavigation = events.sendNavigationEvents;
        previousDeselect = module.deselectOnBackgroundClick;
        previousSelection = events.currentSelectedGameObject;
        owner.SwitchCurrentActionMap("UI");
        module.actionsAsset = owner.actions;
        events.sendNavigationEvents = false;
        module.deselectOnBackgroundClick = false;
        navigation.Bind(owner.actions.FindAction("UI/Navigate", true));
        submit = owner.actions.FindAction("UI/Submit", true);
        cancel = owner.actions.FindAction("UI/Cancel", true);
        jump = owner.actions.FindAction("Player/Jump", true);
        jump.Enable();
        var prompts = owner.GetComponent<PlayerInteractionPrompts>();
        glyph.sprite = prompts != null ? prompts.IconFor(jump) ?? prompts.IconFor(submit) : null;
        glyph.enabled = glyph.sprite != null;
        openedFrame = Time.frameCount;
        accepting = false;
        SetVisible(true);
        DisplayMoney(GameSession.BankedMoney);
        Populate();
        RefreshItems();
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1f;
        if (items.Count > 0) Select(items[0], viewed: false);
        GameSession.instance?.EnterDuckShopMusic();
        AnimatePanel(true);
        return true;
    }

    private void Populate()
    {
        if (items.Count == 0)
            foreach (var duck in catalog.Ducks)
            {
                if (duck == null) continue;
                var item = Instantiate(template, scroll.content);
                item.Bind(this, duck, palette);
                item.gameObject.SetActive(true);
                items.Add(item);
            }
        float stride = grid.cellSize.x + grid.spacing.x;
        columns = Mathf.Max(1, Mathf.FloorToInt((scroll.viewport.rect.width - grid.padding.horizontal + grid.spacing.x) / stride));
        int rows = Mathf.CeilToInt(items.Count / (float)columns);
        float height = grid.padding.vertical + rows * grid.cellSize.y + Mathf.Max(0, rows - 1) * grid.spacing.y;
        scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(scroll.viewport.rect.height, height));
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
    }

    private void LateUpdate()
    {
        if (active != this) return;
        if (closing) return;
        if (owner == null || !owner.inputIsActive || owner.hasMissingRequiredDevices || FadeHandler.IsTransitioning)
        {
            if (panelTween == null) BeginClose();
            return;
        }
        AnimatePreview();
        if (panelTween != null || DeveloperConsole.BlocksInput) return;
        if (!accepting)
        {
            accepting = Time.frameCount > openedFrame && !submit.IsPressed() && !jump.IsPressed() &&
                !cancel.IsPressed() && !OpeningControlPressed();
            return;
        }
        if (cancel.WasPressedThisFrame()) { BeginClose(); return; }
        if (selected != null && events.currentSelectedGameObject != selected.gameObject)
            events.SetSelectedGameObject(selected.gameObject);
        bool moved = navigation.Process(events, module);
        if (!moved && (submit.WasPressedThisFrame() || jump.WasPressedThisFrame())) Activate();
    }

    private bool OpeningControlPressed() => openingControl is UnityEngine.InputSystem.Controls.ButtonControl button && button.isPressed;
    internal void SetOpeningControl(InputControl control) => openingControl = control;

    internal void Move(DuckShopItem item, AxisEventData movement)
    {
        int index = items.IndexOf(item);
        int target = movement.moveDir switch
        {
            MoveDirection.Left when index % columns != 0 => index - 1,
            MoveDirection.Right when index % columns != columns - 1 => index + 1,
            MoveDirection.Up => index - columns,
            MoveDirection.Down => index + columns,
            _ => index
        };
        if (target != index && target >= 0 && target < items.Count) Select(items[target]);
        movement.Use();
    }

    internal bool OwnsPointer(PointerEventData pointer) => active == this && accepting &&
        !DeveloperConsole.BlocksInput &&
        pointer is ExtendedPointerEventData extended && owner.devices.ContainsReference(extended.device);

    internal void Select(DuckShopItem item, bool viewed = true)
    {
        if (active != this) return;
        if (viewed && item.Duck.DiscoveryUnviewed)
        {
            DuckCatalog.MarkViewed(item.Duck);
            item.Refresh();
        }
        if (item == selected) return;
        selected?.SetSelected(false);
        selected = item;
        selectedAppearance = item.Duck.Visual;
        selected.SetSelected(true);
        events.SetSelectedGameObject(item.gameObject);
        previewStarted = Time.unscaledTime;
        RefreshSelection();
        Reveal((RectTransform)item.transform);
        if (accepting)
        {
            UIAudio.PlayPress();
            ResetSelectionTween();
            selectionVisual = item.Visual;
            selectionScale = selectionVisual.localScale;
            selectionTween = Bounce(selectionVisual, selectionScale, selectionDuration, selectionStretch);
        }
    }

    private void Reveal(RectTransform item)
    {
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, item);
        var viewport = scroll.viewport.rect;
        float overflow = scroll.content.rect.height - viewport.height;
        if (overflow <= 0f) return;
        float shift = bounds.min.y < viewport.yMin ? viewport.yMin - bounds.min.y :
            bounds.max.y > viewport.yMax ? viewport.yMax - bounds.max.y : 0f;
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition - shift / overflow);
    }

    private void AnimatePreview()
    {
        if (selected == null) return;
        var frame = selectedAppearance.WalkFrame((Time.unscaledTime - previewStarted) * previewWalkSpeed);
        if (preview.sprite != frame) preview.sprite = frame;
    }

    private void RefreshItems()
    {
        foreach (var item in items) item.Refresh();
    }

    private void RefreshSelection()
    {
        var duck = selected.Duck;
        bool discovered = duck.Discovered;
        duckName.text = discovered ? duck.DisplayName : "???";
        description.text = discovered ? duck.Description : "???";
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)description.transform.parent);
        purchase.interactable = discovered;
        price.text = !discovered ? "???" : duck.Purchased ? (duck.Enabled ? "Unequip" : "Equip") : $"${duck.Price}";
        price.color = !discovered || duck.Purchased ? Color.white :
            GameSession.BankedMoney >= duck.Price ? new Color32(0xfb, 0xb9, 0x54, 255) : new Color32(0xe8, 0x3b, 0x3b, 255);
        ApplyPalette(duck, previewPalette);
        AnimatePreview();
    }

    internal static void ApplyPalette(Duck duck, Material target)
    {
        bool discovered = duck.Discovered;
        target.SetFloat("_UseSilhouette", discovered ? 0f : 1f);
        if (discovered) duck.ApplyIconPalette(target);
        else
            foreach (var marker in Replacements) target.SetColor($"_{marker}Replacement", Silhouette);
    }

    private void Activate()
    {
        if (active != this || !accepting || DeveloperConsole.BlocksInput || selected == null || activationFrame == Time.frameCount ||
            (confirmationTween != null && confirmationTween.IsActive())) return;
        activationFrame = Time.frameCount;
        var duck = selected.Duck;
        if (!duck.Discovered) return;
        if (duck.DiscoveryUnviewed)
        {
            DuckCatalog.MarkViewed(duck);
            selected.Refresh();
        }
        bool purchasing = !duck.Purchased;
        bool changed = purchasing ? catalog.TryPurchase(duck.Id) : catalog.TrySetEnabled(duck.Id, !duck.Enabled);
        ResetConfirmationTween();
        if (!changed)
        {
            UIAudio.PlayCancel();
            confirmationTween = purchaseVisual.DOPunchRotation(new Vector3(0f, 0f, 7f), confirmationDuration, 5)
                .SetUpdate(true).SetRecyclable(false);
            return;
        }
        if (purchasing)
        {
            UIAudio.PlayPurchase();
            moneyTween?.Kill();
            moneyTween = DOTween.To(() => displayedMoney, DisplayMoney, GameSession.BankedMoney, moneyDuration)
                .SetEase(Ease.OutCubic).SetUpdate(true).SetRecyclable(false);
        }
        else UIAudio.PlayBigPress();
        confirmationTween = Bounce(purchaseVisual, purchaseScale, confirmationDuration, confirmationStretch);
        RefreshItems();
        RefreshSelection();
    }

    private void DisplayMoney(int amount)
    {
        displayedMoney = amount;
        moneyText.text = $"${amount}";
    }

    private static Vector3 Squash(Vector3 scale, float strength) =>
        Vector3.Scale(scale, new Vector3(1f + strength, 1f - strength, 1f));

    private static Tween Bounce(Transform visual, Vector3 scale, float duration, float strength) =>
        DOTween.Sequence().SetUpdate(true).SetRecyclable(false)
            .Append(visual.DOScale(Squash(scale, strength), duration * .25f).SetEase(Ease.OutQuad))
            .Append(visual.DOScale(Squash(scale, -strength * .6f), duration * .3f).SetEase(Ease.OutQuad))
            .Append(visual.DOScale(scale, duration * .45f).SetEase(Ease.OutCubic));

    private void ResetSelectionTween()
    {
        selectionTween?.Kill();
        if (selectionVisual != null) selectionVisual.localScale = selectionScale;
        selectionVisual = null;
    }

    private void ResetConfirmationTween()
    {
        confirmationTween?.Kill();
        purchaseVisual.localScale = purchaseScale;
        purchaseVisual.localRotation = purchaseRotation;
    }

    private void AnimatePanel(bool opening)
    {
        float duration = opening ? openDuration : closeDuration;
        Vector2 hiddenPosition = panelPosition - Vector2.up * panelTravel;
        Vector3 hiddenScale = Squash(panelScale * .88f, panelStretch);
        panelGroup.blocksRaycasts = false;
        if (opening)
        {
            panelGroup.alpha = 0f;
            panelRect.anchoredPosition = hiddenPosition;
            panelRect.localScale = hiddenScale;
        }
        UIAudio.PlayMenu(opening);
        panelTween = DOTween.Sequence().SetUpdate(true).SetRecyclable(false)
            .Append(DOTween.To(() => panelRect.anchoredPosition, value => panelRect.anchoredPosition = value,
                    opening ? panelPosition : hiddenPosition, duration)
                .SetEase(opening ? Ease.OutCubic : Ease.InCubic))
            .Join(DOTween.To(() => panelGroup.alpha, value => panelGroup.alpha = value, opening ? 1f : 0f, duration))
            .Insert(0f, panelRect.DOScale(Squash(panelScale, -panelStretch * .65f), duration * .45f).SetEase(Ease.OutQuad))
            .Insert(duration * .45f, panelRect.DOScale(opening ? panelScale : hiddenScale, duration * .55f).SetEase(Ease.OutQuad))
            .OnComplete(() =>
            {
                panelTween = null;
                if (opening) panelGroup.blocksRaycasts = true;
                else FinishClose();
            });
    }

    private void SetVisible(bool visible)
    {
        panel.SetActive(visible);
        canvas.enabled = raycaster.enabled = visible;
    }

    private void OnEnable()
    {
        GameSession.WalletChanged += RefreshOverriddenProgress;
        DuckCatalog.ProgressOverridden += RefreshOverriddenProgress;
    }

    private void RefreshOverriddenProgress()
    {
        if (active != this) return;
        moneyTween?.Kill();
        DisplayMoney(GameSession.BankedMoney);
        RefreshItems();
        if (selected != null) RefreshSelection();
    }

    private void BeginClose()
    {
        if (closing || panelTween != null) return;
        closing = true;
        accepting = false;
        scroll.StopMovement();
        ResetSelectionTween();
        ResetConfirmationTween();
        AnimatePanel(false);
    }

    private void FinishClose()
    {
        if (active != this) return;
        active = null;
        closing = false;
        closedFrame = Time.frameCount;
        Time.timeScale = previousScale;
        navigation.Unbind();
        if (module != null)
        {
            module.actionsAsset = previousActions;
            module.deselectOnBackgroundClick = previousDeselect;
        }
        if (owner != null && owner.isActiveAndEnabled)
        {
            if (previousMap != null) owner.SwitchCurrentActionMap(previousMap);
            foreach (var action in owner.actions)
                if (enabledActions.Contains(action)) action.Enable(); else action.Disable();
        }
        if (events != null)
        {
            events.sendNavigationEvents = previousNavigation;
            events.SetSelectedGameObject(previousSelection);
        }
        selected?.SetSelected(false);
        selected = null;
        owner = null;
        openingControl = null;
        ResetSelectionTween();
        ResetConfirmationTween();
        moneyTween?.Kill();
        SetVisible(false);
        GameSession.instance?.ExitDuckShopMusic();
        Closed?.Invoke(this);
    }

    private void OnDisable()
    {
        GameSession.WalletChanged -= RefreshOverriddenProgress;
        DuckCatalog.ProgressOverridden -= RefreshOverriddenProgress;
        panelTween?.Kill();
        panelTween = null;
        FinishClose();
    }
    private void OnDestroy() { if (previewPalette != null) Destroy(previewPalette); }
}
