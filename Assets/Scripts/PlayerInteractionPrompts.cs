using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Per-player, world-space hints for currently available interactions.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInput), typeof(PlayerFrogCarry), typeof(Movement))]
public class PlayerInteractionPrompts : MonoBehaviour
{
    [SerializeField] private Sprite pickupIcon;
    [SerializeField] private Sprite takedownIcon;
    [Tooltip("Gap above the frog's head anchor, excluding transparent sprite padding.")]
    [SerializeField, Min(0f)] private float pickupHeightAboveTarget = 0.0625f;
    [SerializeField, Min(0f)] private float heightAboveTarget = 0.0625f;
    [SerializeField, Min(0f)] private float popupDuration = 0.08f;
    [Tooltip("Brief scale overshoot before settling back to the sprite's native scale of 1.")]
    [SerializeField, Range(1f, 1.5f)] private float popupPeakScale = 1.15f;

    private static readonly Vector2 MailboxPromptOffset = new Vector2(1f, -3f) / 16f;

    private PlayerInput input;
    private PlayerFrogCarry carry;
    private Movement movement;
    private Hint pickup;
    private Hint takedown;

    private sealed class Hint
    {
        public SpriteRenderer Renderer;
        public Transform Target;
        public float Elapsed;
    }

    public FrogWander PickupTarget { get; private set; }
    public StealthEnemyAI TakedownTarget { get; private set; }

    private void Awake()
    {
        input = GetComponent<PlayerInput>();
        carry = GetComponent<PlayerFrogCarry>();
        movement = GetComponent<Movement>();
    }

    private void LateUpdate()
    {
        bool available = input.enabled && input.inputIsActive && !input.hasMissingRequiredDevices &&
            !movement.IsHitReacting && !FadeHandler.IsTransitioning;
        bool canInteract = available && ActionEnabled("Player/Interact");
        var playSign = canInteract ? carry.FindHubPlayTarget() : null;
        var exit = canInteract && playSign == null ? carry.FindManholeTarget() : null;
        bool canUseScenery = canInteract && playSign == null && exit == null;
        Mailbox mailbox = canUseScenery ? carry.FindMailboxTarget() : null;
        PickupTarget = canUseScenery && mailbox == null ? carry.FindPickupTarget() : null;
        TakedownTarget = available && ActionEnabled("Player/Attack") && movement.CanStartAttack
            ? movement.FindTakedownTarget() : null;
        Transform interactTarget = playSign != null ? playSign.transform :
            exit != null ? exit.transform : mailbox != null ? mailbox.Visual :
            PickupTarget != null ? PickupTarget.transform : null;
        UpdateHint(ref pickup, interactTarget, pickupIcon, "Pickup Prompt",
            pickupHeightAboveTarget, PickupTarget != null ? (Vector3?)PickupTarget.PickupPromptPosition : null,
            mailbox != null ? MailboxPromptOffset : Vector2.zero);
        var enemyAnchor = TakedownTarget != null ? TakedownTarget.transform.Find("anchorPoint") : null;
        UpdateHint(ref takedown, TakedownTarget != null ? TakedownTarget.transform : null, takedownIcon, "Takedown Prompt",
            heightAboveTarget, enemyAnchor != null ? (Vector3?)enemyAnchor.position : null);
    }

    private bool ActionEnabled(string actionName)
    {
        // Read this player's action copy; icons never change the player's bindings.
        return input.actions != null && input.actions.FindAction(actionName)?.enabled == true;
    }

    private void UpdateHint(ref Hint hint, Transform target, Sprite icon, string objectName,
        float gap, Vector3? targetTop = null, Vector2 offset = default)
    {
        if (target == null || icon == null)
        {
            HideHint(hint);
            return;
        }
        if (hint == null)
        {
            var instance = new GameObject(objectName);
            instance.layer = gameObject.layer;
            instance.transform.SetParent(transform, false);
            hint = new Hint { Renderer = instance.AddComponent<SpriteRenderer>() };
        }
        if (hint.Target != target)
        {
            hint.Target = target;
            hint.Elapsed = 0f;
        }
        hint.Renderer.gameObject.SetActive(true);
        hint.Renderer.sprite = icon;
        var targetSprite = target.GetComponentInChildren<SpriteRenderer>();
        Vector3 position = targetTop ?? target.position;
        if (!targetTop.HasValue && targetSprite != null)
            position.y = targetSprite.bounds.max.y;
        position.y += gap + icon.bounds.extents.y * Mathf.Abs(transform.lossyScale.y);
        position += (Vector3)offset;
        position.z -= 0.1f;
        hint.Renderer.transform.position = position;
        if (targetSprite != null)
        {
            hint.Renderer.sortingLayerID = targetSprite.sortingLayerID;
            hint.Renderer.sortingOrder = targetSprite.sortingOrder + 20;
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
        PickupTarget = null;
        TakedownTarget = null;
        HideHint(pickup);
        HideHint(takedown);
    }

    private void OnDestroy()
    {
        if (pickup != null && pickup.Renderer != null)
            Destroy(pickup.Renderer.gameObject);
        if (takedown != null && takedown.Renderer != null)
            Destroy(takedown.Renderer.gameObject);
    }
}
