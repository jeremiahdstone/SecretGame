using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.Utilities;

/// <summary>Per-player, world-space hints for currently available interactions.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInput), typeof(PlayerCarry), typeof(Movement))]
public class PlayerInteractionPrompts : MonoBehaviour
{
    [Serializable]
    private struct GamepadIcon
    {
        public string controlName;
        public Sprite playStation;
        public Sprite xbox;
    }

    [Serializable]
    private struct KeyboardMouseIcon
    {
        public string controlPath;
        public Sprite sprite;
    }

    [SerializeField] private GamepadIcon[] gamepadIcons = Array.Empty<GamepadIcon>();
    [SerializeField] private KeyboardMouseIcon[] keyboardMouseIcons = Array.Empty<KeyboardMouseIcon>();
    [Tooltip("Gap above the frog's head anchor, excluding transparent sprite padding.")]
    [SerializeField, Min(0f)] private float pickupHeightAboveTarget = 0.0625f;
    [SerializeField, Min(0f)] private float heightAboveTarget = 0.0625f;
    [SerializeField, Min(0f)] private float popupDuration = 0.08f;
    [Tooltip("Brief scale overshoot before settling back to the sprite's native scale of 1.")]
    [SerializeField, Range(1f, 1.5f)] private float popupPeakScale = 1.15f;

    private static readonly Vector2 MailboxPromptOffset = new Vector2(1f, -3f) / 16f;

    private PlayerInput input;
    private PlayerCarry carry;
    private Movement movement;
    private Hint pickup;
    private Hint takedown;
    private Hint struggle;
    private int? viewLayer;

    private sealed class Hint
    {
        public SpriteRenderer Renderer;
        public TextMeshPro Label;
        public Transform Target;
        public float Elapsed;
    }

    public Carryable PickupTarget { get; private set; }
    public StealthEnemyAI TakedownTarget { get; private set; }
    internal bool CanInteract { get; private set; }

    private void Awake()
    {
        input = GetComponent<PlayerInput>();
        carry = GetComponent<PlayerCarry>();
        movement = GetComponent<Movement>();
    }

    private void LateUpdate()
    {
        bool available = input.enabled && input.inputIsActive && !input.hasMissingRequiredDevices &&
            carry.CanAct && !BushHideout.IsTransitioning(input);
        var interactControl = available ? GetPromptControl("Player/Interact") : null;
        var attackControl = available && movement.CanStartAttack ? GetPromptControl("Player/Attack") : null;
        bool canInteract = interactControl != null;
        var playSign = canInteract ? carry.FindHubPlayTarget() : null;
        var exit = canInteract && playSign == null ? carry.FindManholeTarget() : null;
        var bush = canInteract && playSign == null && exit == null ? carry.FindBushTarget() : null;
        var customize = canInteract && playSign == null && exit == null && bush == null ? carry.FindCustomizeTarget() : null;
        var podium = canInteract && playSign == null && exit == null && bush == null && customize == null ? carry.FindOutfitPodiumTarget() : null;
        bool canUseScenery = canInteract && playSign == null && exit == null && bush == null && customize == null && podium == null;
        var duckShop = canUseScenery ? carry.FindDuckShopTarget() : null;
        Mailbox mailbox = canUseScenery && duckShop == null ? carry.FindMailboxTarget() : null;
        PickupTarget = canUseScenery && duckShop == null && mailbox == null
            ? carry.FindPickupTarget() : null;
        TakedownTarget = attackControl != null ? movement.FindTakedownTarget() : null;
        Transform interactTarget = playSign != null ? playSign.transform :
            exit != null ? exit.transform : bush != null ? bush.transform : customize != null ? customize.InteractionTarget :
            podium != null ? podium.transform : duckShop != null ? duckShop.transform : mailbox != null ? mailbox.Visual :
            PickupTarget != null ? PickupTarget.transform : null;
        CanInteract = interactTarget != null && interactControl != null;
        UpdateHint(ref pickup, interactTarget, interactControl, "Pickup Prompt",
            pickupHeightAboveTarget, PickupTarget != null ? (Vector3?)PickupTarget.PickupPromptPosition : null,
            mailbox != null ? MailboxPromptOffset : Vector2.zero);
        var enemyAnchor = TakedownTarget != null ? TakedownTarget.transform.Find("anchorPoint") : null;
        UpdateHint(ref takedown, TakedownTarget != null ? TakedownTarget.transform : null, attackControl, "Takedown Prompt",
            heightAboveTarget, enemyAnchor != null ? (Vector3?)enemyAnchor.position : null);
        var struggleControl = carry.CanStruggle ? GetPromptControl("Player/Drop") : null;
        var carrierBush = struggleControl != null ? carry.CarrierBush : null;
        UpdateHint(ref struggle, carrierBush != null ? carrierBush.transform : transform, struggleControl,
            "Struggle Prompt", heightAboveTarget, carrierBush != null ? carrierBush.StrugglePromptPosition : carry.HeadSupportPosition);
    }

    internal bool OwnsRenderer(Renderer renderer) =>
        (pickup != null && renderer.transform.IsChildOf(pickup.Renderer.transform)) ||
        (takedown != null && renderer.transform.IsChildOf(takedown.Renderer.transform)) ||
        (struggle != null && renderer.transform.IsChildOf(struggle.Renderer.transform));

    private InputControl GetPromptControl(string actionName)
    {
        var action = input.actions?.FindAction(actionName);
        if (action?.enabled == true)
            foreach (var control in action.controls)
                if (input.devices.ContainsReference(control.device))
                    return control;
        return null;
    }

    internal Sprite IconFor(InputAction action)
    {
        if (action != null)
            foreach (var control in action.controls)
                if (input.devices.ContainsReference(control.device))
                    return GetControlIcon(control);
        return null;
    }

    internal bool TryGetBindingHint(InputAction action, out Sprite sprite, out string bindingName)
    {
        sprite = null;
        bindingName = null;
        if (action?.enabled != true) return false;

        InputControl first = null;
        foreach (var control in action.controls)
        {
            if (!input.devices.ContainsReference(control.device)) continue;
            first ??= control;
            sprite = GetControlIcon(control);
            if (sprite != null) return true;
        }

        bindingName = first?.shortDisplayName ?? first?.displayName;
        return first != null;
    }

    private Sprite GetControlIcon(InputControl control)
    {
        if (control.device is Keyboard || control.device is Mouse)
            foreach (var icon in keyboardMouseIcons)
                if (InputControlPath.Matches(icon.controlPath, control))
                    return icon.sprite;
        bool playStation = control.device is DualShockGamepad;
        if (control.device is Gamepad)
            foreach (var icon in gamepadIcons)
                if (icon.controlName == control.name)
                    return playStation ? icon.playStation : icon.xbox;
        return null;
    }

    internal void SetViewLayer(int layer)
    {
        if (viewLayer == layer) return;
        viewLayer = layer;
        SetHintLayer(pickup, layer);
        SetHintLayer(takedown, layer);
        SetHintLayer(struggle, layer);
    }

    private static void SetHintLayer(Hint hint, int layer)
    {
        if (hint == null) return;
        hint.Renderer.gameObject.layer = layer;
        if (hint.Label == null) return;
        hint.Label.gameObject.layer = layer;
        // TextMesh Pro adds child renderers when a binding label uses a fallback font.
        foreach (Transform subMesh in hint.Label.transform)
            subMesh.gameObject.layer = layer;
    }

    private void UpdateHint(ref Hint hint, Transform target, InputControl control, string objectName,
        float gap, Vector3? targetTop = null, Vector2 offset = default)
    {
        if (target == null || control == null)
        {
            HideHint(hint);
            return;
        }
        if (hint == null)
        {
            var instance = new GameObject(objectName);
            instance.layer = viewLayer ?? gameObject.layer;
            instance.transform.SetParent(transform, false);
            hint = new Hint { Renderer = instance.AddComponent<SpriteRenderer>() };
        }
        if (hint.Target != target)
        {
            hint.Target = target;
            hint.Elapsed = 0f;
        }
        hint.Renderer.gameObject.SetActive(true);
        Sprite icon = GetControlIcon(control);
        hint.Renderer.sprite = icon;
        hint.Renderer.enabled = icon != null;
        if (icon == null)
        {
            if (hint.Label == null)
            {
                var label = new GameObject("Binding Label", typeof(RectTransform));
                label.layer = hint.Renderer.gameObject.layer;
                label.transform.SetParent(hint.Renderer.transform, false);
                hint.Label = label.AddComponent<TextMeshPro>();
                hint.Label.fontSize = 3f;
                hint.Label.fontStyle = FontStyles.Bold;
                hint.Label.alignment = TextAlignmentOptions.Bottom;
                hint.Label.richText = false;
                hint.Label.rectTransform.pivot = new Vector2(0.5f, 0f);
                hint.Label.rectTransform.sizeDelta = new Vector2(4f, 1f);
            }
            hint.Label.text = control.shortDisplayName ?? control.displayName;
        }
        if (hint.Label != null)
            hint.Label.gameObject.SetActive(icon == null);

        var targetSprite = target.GetComponentInChildren<SpriteRenderer>();
        Vector3 position = targetTop ?? target.position;
        if (!targetTop.HasValue && targetSprite != null)
            position.y = targetSprite.bounds.max.y;
        position.y += gap;
        if (icon != null)
            position.y += icon.bounds.extents.y * Mathf.Abs(transform.lossyScale.y);
        position += (Vector3)offset;
        position.z -= 0.1f;
        hint.Renderer.transform.position = position;
        int sortingLayer = targetSprite != null ? targetSprite.sortingLayerID : 0;
        int sortingOrder = (targetSprite != null ? targetSprite.sortingOrder : 0) + 20;
        hint.Renderer.sortingLayerID = sortingLayer;
        hint.Renderer.sortingOrder = sortingOrder;
        if (hint.Label != null)
        {
            hint.Label.sortingLayerID = sortingLayer;
            hint.Label.sortingOrder = sortingOrder;
        }
        hint.Elapsed += Time.deltaTime;
        float progress = popupDuration > 0f ? Mathf.Clamp01(hint.Elapsed / popupDuration) : 1f;
        // Reach the overshoot early, then snap back to the sprite's authored scale.
        bool appearing = progress < 0.4f;
        float phase = appearing ? progress / 0.4f : (progress - 0.4f) / 0.6f;
        float eased = 1f - Mathf.Pow(1f - phase, 3f);
        float scale = appearing ? Mathf.LerpUnclamped(0f, popupPeakScale, eased)
            : Mathf.LerpUnclamped(popupPeakScale, 1f, eased);
        hint.Renderer.transform.localScale = Vector3.one * scale;
    }

    private static void HideHint(Hint hint)
    {
        if (hint == null)
            return;
        hint.Target = null;
        hint.Renderer.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        CanInteract = false;
        PickupTarget = null;
        TakedownTarget = null;
        HideHint(pickup);
        HideHint(takedown);
        HideHint(struggle);
    }

    private void OnDestroy()
    {
        if (pickup != null && pickup.Renderer != null)
            Destroy(pickup.Renderer.gameObject);
        if (takedown != null && takedown.Renderer != null)
            Destroy(takedown.Renderer.gameObject);
        if (struggle != null && struggle.Renderer != null)
            Destroy(struggle.Renderer.gameObject);
    }
}
