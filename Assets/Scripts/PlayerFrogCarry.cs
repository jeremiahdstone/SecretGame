using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInput), typeof(Animator))]
[DefaultExecutionOrder(100)]
public class PlayerFrogCarry : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float pickupRadius = 1.25f;
    [SerializeField, Min(0.1f)] private float dropDistance = 0.9f;
    [Tooltip("Support point for the bottom frog. Automatically finds the player's anchorPoint child.")]
    [SerializeField] private Transform headAnchor;
    [SerializeField] private Vector3 headOffset = new Vector3(0f, 0.85f, -0.05f);
    private static readonly int Holding = Animator.StringToHash("IsHoldingFrog");
    private readonly List<FrogWander> stack = new List<FrogWander>();
    private readonly List<Transform> anchors = new List<Transform>();
    private PlayerInput input;
    private Animator animator;
    private Movement movement;
    private Rigidbody2D body;
    private InputAction interact;
    private InputAction drop;

    public int Count => stack.Count;
    internal int ToadCount
    {
        get
        {
            int count = 0;
            foreach (var item in stack)
                if (item != null && !item.IsDuck) count++;
            return count;
        }
    }
    public IReadOnlyList<FrogWander> Frogs => stack;
    public Vector3 HeadSupportPosition
    {
        get
        {
            Vector3 point = headAnchor != null ? headAnchor.position : transform.TransformPoint(headOffset);
            return movement != null ? movement.HitVisualPosition(point) : point;
        }
    }

    private Vector2 Position => body != null ? body.position : (Vector2)transform.position;

    private void Awake()
    {
        input = GetComponent<PlayerInput>();
        animator = GetComponent<Animator>();
        movement = GetComponent<Movement>();
        body = GetComponent<Rigidbody2D>();
        if (headAnchor == null)
            headAnchor = transform.Find("anchorPoint");
    }

    private void Start()
    {
        if (input.actions == null)
            return;
        interact = input.actions.FindAction("Player/Interact");
        drop = input.actions.FindAction("Player/Drop");
    }

    private void Update()
    {
        PruneStack();
        if (!input.inputIsActive || input.hasMissingRequiredDevices || FadeHandler.IsTransitioning || (GameMenu.BlocksGameplay || CustomizeMenu.BlocksGameplay(input)) ||
            PlayerMapOverlay.BlocksGameplay(input) || OutfitPodium.BlocksGameplay(input) ||
            (movement != null && movement.IsStunned))
            return;
        var currentBush = BushHideout.Current(input);
        if (currentBush != null)
        {
            if (interact != null && interact.WasPressedThisFrame())
                currentBush.Interact(input, this);
            return;
        }
        if (drop != null && drop.WasPressedThisFrame())
        {
            if (TryDropBottom())
                UIAudio.PlayPress(0.5f, 0.7f);
            return;
        }
        if (interact == null || !interact.WasPressedThisFrame())
            return;

        var playSign = FindHubPlayTarget();
        if (playSign != null)
        {
            playSign.Interact(input);
            return;
        }

        var exit = FindManholeTarget();
        if (exit != null)
        {
            exit.Interact(input, this);
            return;
        }

        var bush = FindBushTarget();
        if (bush != null)
        {
            bush.Interact(input, this);
            return;
        }

        var customize = FindCustomizeTarget();
        if (customize != null)
        {
            customize.Open(input);
            return;
        }

        var podium = FindOutfitPodiumTarget();
        if (podium != null)
        {
            podium.Interact(input);
            return;
        }

        var duckShop = FindDuckShopTarget();
        if (duckShop != null)
        {
            duckShop.Interact(input);
            return;
        }

        Mailbox mailbox = FindMailboxTarget();
        if (mailbox != null)
            DepositFrogs(mailbox);
        else
            TryPickUpNearest();
    }

    internal Mailbox FindMailboxTarget() => isActiveAndEnabled && BushHideout.Current(input) == null && (movement == null || !movement.IsStunned)
        ? Mailbox.FindNearest(Position)
        : null;

    internal HubPlaySign FindHubPlayTarget() => BushHideout.Current(input) == null ? HubPlaySign.FindTarget(input, Position) : null;

    internal ManholeExit FindManholeTarget() => BushHideout.Current(input) == null ? ManholeExit.FindTarget(input, Position) : null;

    internal BushHideout FindBushTarget() => BushHideout.FindTarget(input, Position);

    internal CustomizeMenu FindCustomizeTarget() => CustomizeMenu.FindTarget(input, Position);

    internal OutfitPodium FindOutfitPodiumTarget() => OutfitPodium.FindTarget(input, Position);
    internal DuckShopProp FindDuckShopTarget() => DuckShopProp.FindTarget(input, Position);

    private void DepositFrogs(Mailbox mailbox)
    {
        UIAudio.PlayBigPress();
        bool launched = false;
        for (int i = stack.Count - 1; i >= 0; i--)
        {
            if (!stack[i].TryDeposit(mailbox, this)) continue;
            RemoveAt(i);
            launched = true;
        }
        if (!launched) mailbox.Bounce();
        RefreshStack();
    }

    public bool TryPickUpNearest()
    {
        if (!isActiveAndEnabled || (GameMenu.BlocksGameplay || CustomizeMenu.BlocksGameplay(input)) || PlayerMapOverlay.BlocksGameplay(input) || OutfitPodium.BlocksGameplay(input) || BushHideout.Current(input) != null || (movement != null && movement.IsStunned))
            return false;
        PruneStack();
        FrogWander nearest = FindPickupTarget();
        if (nearest == null)
            return false;
        return PickUp(nearest);
    }

    /// <summary>The same eligible target used by pickup and its button prompt.</summary>
    public FrogWander FindPickupTarget()
    {
        if (!isActiveAndEnabled || (GameMenu.BlocksGameplay || CustomizeMenu.BlocksGameplay(input)) || PlayerMapOverlay.BlocksGameplay(input) || OutfitPodium.BlocksGameplay(input) || BushHideout.Current(input) != null || (movement != null && movement.IsStunned))
            return null;
        FrogWander nearest = null;
        float distance = pickupRadius * pickupRadius;
        foreach (var frog in FrogWander.ActiveCollectibles)
        {
            if (frog == null || frog.IsCarried || frog.gameObject.scene != gameObject.scene)
                continue;
            float candidateDistance = ((Vector2)frog.transform.position - Position).sqrMagnitude;
            if (candidateDistance <= distance && FrogPlacement.CanReach(Position, frog))
            {
                nearest = frog;
                distance = candidateDistance;
            }
        }
        return nearest;
    }

    private bool PickUp(FrogWander nearest)
    {
        var anchor = new GameObject($"Frog Stack {stack.Count + 1}").transform;
        anchor.SetParent(transform, false);
        anchor.position = stack.Count == 0 ? HeadSupportPosition : stack[stack.Count - 1].StackSupportPosition;
        var anchorPosition = anchor.position;
        anchorPosition.z = HeadSupportPosition.z - stack.Count * 0.01f;
        anchor.position = anchorPosition;
        // A player can grab a ground frog that a guard had reserved, but never a carried frog.
        if (!nearest.TryCarry(anchor, this, true))
        {
            Destroy(anchor.gameObject);
            return false;
        }
        stack.Add(nearest);
        anchors.Add(anchor);
        RefreshStack();
        return true;
    }

    public bool TryDropBottom()
    {
        if ((GameMenu.BlocksGameplay || CustomizeMenu.BlocksGameplay(input)) || PlayerMapOverlay.BlocksGameplay(input) || OutfitPodium.BlocksGameplay(input) || BushHideout.Current(input) != null || (movement != null && movement.IsStunned))
            return false;
        PruneStack();
        if (stack.Count == 0)
            return false;
        Vector2 facing = movement != null ? movement.FacingDirection : Vector2.down;
        if (!FrogPlacement.TryFindDropPosition(stack[0], Position, facing, dropDistance, out Vector2 point) ||
            !stack[0].PutDown(point, this))
            return false;
        RemoveAt(0);
        RefreshStack(true);
        return true;
    }

    /// <summary>Knocks the top half off the stack, rounding up for an odd count.</summary>
    public int DropHalfFromHit(Vector2 direction)
    {
        PruneStack();
        int count = (stack.Count + 1) / 2;
        int dropped = 0;
        for (int i = stack.Count - 1; i >= 0 && dropped < count; i--)
        {
            // Fan frogs around the impact direction. Placement also reserves other drop landings.
            Vector2 scatter = Quaternion.Euler(0f, 0f, dropped * 137.5f) * direction;
            if (!FrogPlacement.TryFindDropPosition(stack[i], Position, scatter, dropDistance, out Vector2 point))
                continue;
            if (!stack[i].PutDown(point, this))
                continue;
            RemoveAt(i);
            dropped++;
        }
        RefreshStack(true);
        return dropped;
    }

    private void PruneStack()
    {
        bool changed = false;
        for (int i = stack.Count - 1; i >= 0; i--)
            if (stack[i] == null || !stack[i].IsCarried || stack[i].ReservationOwner != this)
            {
                RemoveAt(i);
                changed = true;
            }
        if (changed)
            RefreshStack(true);
    }

    private void RemoveAt(int index)
    {
        stack.RemoveAt(index);
        if (anchors[index] != null)
            Destroy(anchors[index].gameObject);
        anchors.RemoveAt(index);
    }

    private void RefreshStack(bool settle = false)
    {
        for (int i = 0; i < stack.Count; i++)
        {
            PositionSupport(i);
            if (settle)
                stack[i].SettleOnCarryAnchor(this);
        }
        if (animator != null && animator.runtimeAnimatorController != null)
            animator.SetBool(Holding, stack.Count > 0);
    }

    private void PositionSupport(int index)
    {
        Vector3 point = index == 0 ? HeadSupportPosition : stack[index - 1].StackSupportPosition;
        point.z = HeadSupportPosition.z - index * 0.01f;
        anchors[index].position = point;
    }

    private void LateUpdate()
    {
        PruneStack();
        // Resolve bottom-to-top after all normal LateUpdates so a moving stack has no one-frame gaps.
        for (int i = 0; i < stack.Count; i++)
        {
            stack[i].SetCarryWobble(movement != null ? movement.HitWobbleAngle : 0f, this);
            PositionSupport(i);
            stack[i].UpdateCarryPosition();
        }
    }

    private void OnDisable()
    {
        OutfitPodium.ReleasePlayer(input);
        BushHideout.ReleasePlayer(input);
        for (int i = stack.Count - 1; i >= 0; i--)
        {
            if (stack[i] != null && stack[i].IsCarried && stack[i].ReservationOwner == this)
            {
                Vector2 facing = movement != null ? movement.FacingDirection : Vector2.down;
                if (!FrogPlacement.TryFindDropPosition(stack[i], Position, facing, dropDistance, out Vector2 point))
                    point = Position;
                stack[i].PutDown(point, this, false);
            }
            RemoveAt(i);
        }
        RefreshStack();
    }
}
