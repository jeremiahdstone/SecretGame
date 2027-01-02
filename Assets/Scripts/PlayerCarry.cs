using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInput), typeof(Animator))]
[DefaultExecutionOrder(100)]
public sealed class PlayerCarry : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float pickupRadius = 1.25f;
    [SerializeField, Min(0.1f)] private float dropDistance = 0.9f;
    [SerializeField] private Transform headAnchor;
    [SerializeField] private Vector3 headOffset = new Vector3(0f, 0.85f, -0.05f);
    [SerializeField, Min(1)] private int strugglePresses = 5;
    [SerializeField, Min(0.05f)] private float struggleTimeout = 0.65f;
    [SerializeField, Range(0f, 0.4f)] private float struggleIntensity = 0.12f;
    [SerializeField, Range(0f, 30f)] private float struggleWobbleDegrees = 12f;

    private static readonly int Holding = Animator.StringToHash("IsHoldingFrog");
    private readonly List<Carryable> stack = new();
    private readonly List<Transform> anchors = new();
    private PlayerInput input;
    private Animator animator;
    private Movement movement;
    private Rigidbody2D body;
    private Carryable self;
    private InputAction interact;
    private InputAction drop;
    private int struggleCount;
    private float lastStruggle;

    public int Count => stack.Count;
    public IReadOnlyList<Carryable> Items => stack;
    public float TotalWeight => StackWeight(false);
    internal Carryable Bottom => Count > 0 ? stack[0] : null;
    internal Carryable Self => self;
    internal Vector2 Position => body != null ? body.position : (Vector2)transform.position;
    internal Vector3 StackTopPosition => Count > 0 && stack[Count - 1] != null
        ? stack[Count - 1].StackSupportPosition : HeadSupportPosition;
    public Vector3 HeadSupportPosition
    {
        get
        {
            Vector3 point = headAnchor != null ? headAnchor.position : transform.TransformPoint(headOffset);
            if (movement != null)
                point = movement.HitVisualPosition(point);
            return self != null ? self.VisualPoint(point) : point;
        }
    }

    internal float StackWeight(bool ignoreToadWeight)
    {
        // Evaluate through the hierarchy so removing a nested item takes effect immediately.
        float total = 0f;
        foreach (var item in stack)
            if (item != null && item.IsHeld && item.ReservationOwner == this)
                total += item.WeightWithContents(ignoreToadWeight);
        return total;
    }

    internal bool HasHeldItems()
    {
        foreach (var item in stack)
            if (item != null && item.IsHeld && item.ReservationOwner == this)
                return true;
        return false;
    }

    private bool HasInput => input != null && input.inputIsActive && !input.hasMissingRequiredDevices;
    private bool CanUseGameplay => isActiveAndEnabled && !FadeHandler.IsTransitioning && !GameSession.RoundIsEnding &&
        !ManholeExit.IsExtracting && !GameMenu.BlocksGameplay && !CustomizeMenu.BlocksGameplay(input) &&
        !PlayerMapOverlay.BlocksGameplay(input) && !OutfitPodium.BlocksGameplay(input);
    internal bool CanAct => CanUseGameplay && (self == null || self.IsGrounded) &&
        (movement == null || !movement.IsHitReacting);
    private bool CanPickUp => CanAct && BushHideout.Current(input) == null;
    internal bool CanDrop => CanPickUp && HasInput && HasHeldItems();
    internal bool CanThrow => CanPickUp && HasInput && Bottom != null &&
        movement != null && movement.isActiveAndEnabled && !movement.IsAttacking;
    internal bool CanStruggle
    {
        get
        {
            if (!HasInput || !CanUseGameplay || self == null || !self.IsHeld || self.IsInFlight)
                return false;
            for (var owner = self.ReservationOwner as PlayerCarry; owner != null; owner = owner.Self?.ReservationOwner as PlayerCarry)
                if (BushHideout.Current(owner.input) != null)
                    return false;
            return true;
        }
    }

    private void Awake()
    {
        input = GetComponent<PlayerInput>();
        animator = GetComponent<Animator>();
        movement = GetComponent<Movement>();
        body = GetComponent<Rigidbody2D>();
        self = GetComponent<Carryable>();
        if (self != null)
        {
            self.CanBePickedUp = () => HasInput && CanPickUp && (body == null || body.simulated);
            self.StateChanged += OnCarryStateChanged;
        }
        if (headAnchor == null)
            headAnchor = transform.Find("anchorPoint");
    }

    private void Start()
    {
        interact = input.actions?.FindAction("Player/Interact");
        drop = input.actions?.FindAction("Player/Drop");
    }

    private void Update()
    {
        PruneStack();
        if (!HasInput || !CanAct)
        {
            if (CanStruggle && drop?.WasPressedThisFrame() == true)
                Struggle();
            return;
        }

        var currentBush = BushHideout.Current(input);
        if (currentBush != null)
        {
            if (interact?.WasPressedThisFrame() == true)
                currentBush.Interact(input, this);
            return;
        }
        if (drop?.WasPressedThisFrame() == true)
        {
            if (TryDropBottom())
                UIAudio.PlayPress(0.5f, 0.7f);
            return;
        }
        if (interact?.WasPressedThisFrame() == true && !InteractWithScenery())
            TryPickUpNearest();
    }

    private void OnCarryStateChanged(CarryState state)
    {
        struggleCount = 0;
    }

    private void Struggle()
    {
        if (!(self.ReservationOwner is PlayerCarry owner))
            return;
        struggleCount = Time.time - lastStruggle <= struggleTimeout ? struggleCount + 1 : 1;
        lastStruggle = Time.time;
        float direction = struggleCount % 2 == 1 ? 1f : -1f;
        self.PlaySquash(struggleIntensity, direction * struggleWobbleDegrees);
        if (struggleCount >= strugglePresses)
            owner.TryDrop(self, movement != null ? movement.FacingDirection : Vector2.down);
    }

    private bool InteractWithScenery()
    {
        var playSign = FindHubPlayTarget();
        if (playSign != null)
        {
            playSign.Interact(input);
            return true;
        }

        var exit = FindManholeTarget();
        if (exit != null)
        {
            exit.Interact(input, this);
            return true;
        }

        var bush = FindBushTarget();
        if (bush != null)
        {
            bush.Interact(input, this);
            return true;
        }

        var customize = FindCustomizeTarget();
        if (customize != null)
        {
            customize.Open(input);
            return true;
        }

        var podium = FindOutfitPodiumTarget();
        if (podium != null)
        {
            podium.Interact(input);
            return true;
        }

        var duckShop = FindDuckShopTarget();
        if (duckShop != null)
        {
            duckShop.Interact(input);
            return true;
        }

        Mailbox mailbox = FindMailboxTarget();
        if (mailbox == null)
            return false;
        mailbox.Interact(this);
        return true;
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

    public bool TryPickUpNearest()
    {
        PruneStack();
        var item = FindPickupTarget();
        return item != null && PickUp(item);
    }

    public Carryable FindPickupTarget()
    {
        if (!CanPickUp)
            return null;
        Carryable nearest = null;
        float distance = pickupRadius * pickupRadius;
        foreach (var item in Carryable.Active)
        {
            if (item == null || item.gameObject.scene != gameObject.scene || !item.CanCarry(this))
                continue;
            float candidateDistance = (item.GroundPosition - Position).sqrMagnitude;
            if (candidateDistance <= distance && CarryPlacement.CanReach(Position, item))
            {
                nearest = item;
                distance = candidateDistance;
            }
        }
        return nearest;
    }

    private bool PickUp(Carryable item)
    {
        var anchor = new GameObject($"Stack Support {Count + 1}").transform;
        anchor.SetParent(transform, false);
        anchor.position = StackTopPosition;
        if (!item.TryCarry(anchor, this, takeGroundReservation: true))
        {
            Destroy(anchor.gameObject);
            return false;
        }
        stack.Add(item);
        anchors.Add(anchor);
        RefreshStack();
        UIAudio.PlayPress(0.8f, 1f);
        return true;
    }

    public bool TryDropBottom()
    {
        if (!CanPickUp)
            return false;
        PruneStack();
        return Bottom != null && TryDrop(Bottom, Facing);
    }

    internal bool TryThrowBottom(Carryable item, Vector2 landing, float duration, float height, float spin, float intensity)
    {
        if (!CanThrow || item != Bottom || !CarryPlacement.CanLandThrow(item, landing) ||
            !item.Launch(this, Position, landing, duration, height, spin, intensity))
            return false;
        RemoveReleased(item);
        return true;
    }

    private Vector2 Facing => movement != null ? movement.FacingDirection : Vector2.down;

    private bool TryDrop(Carryable item, Vector2 direction, bool animate = true)
    {
        if (item == null || !stack.Contains(item))
            return false;
        Vector2 origin = self != null ? self.GroundPosition : Position;
        if (!CarryPlacement.TryFindDropPosition(item, origin, direction, dropDistance, out Vector2 point) ||
            !item.PutDown(point, this, animate))
            return false;
        RemoveReleased(item);
        return true;
    }

    public int DropHalfFromHit(Vector2 direction)
    {
        PruneStack();
        int count = (Count + 1) / 2;
        int dropped = 0;
        for (int i = Count - 1; i >= 0 && dropped < count; i--)
        {
            Vector2 scatter = Quaternion.Euler(0f, 0f, dropped * 137.5f) * direction;
            if (TryDrop(stack[i], scatter))
                dropped++;
        }
        return dropped;
    }

    internal void RemoveReleased(Carryable item)
    {
        int index = stack.IndexOf(item);
        if (index < 0)
            return;
        RemoveAt(index);
        RefreshStack(settle: true);
    }

    private void PruneStack()
    {
        bool changed = false;
        for (int i = Count - 1; i >= 0; i--)
        {
            var item = stack[i];
            if (item != null && item.IsHeld && item.ReservationOwner == this)
                continue;
            RemoveAt(i);
            changed = true;
        }
        if (changed)
            RefreshStack(settle: true);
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
        for (int i = 0; i < Count; i++)
        {
            PositionSupport(i);
            if (settle)
                stack[i].SettleOnCarryAnchor(this);
        }
        if (animator != null && animator.runtimeAnimatorController != null)
            animator.SetBool(Holding, Count > 0);
    }

    private void PositionSupport(int index)
    {
        Vector3 point = index == 0 ? HeadSupportPosition : stack[index - 1].StackSupportPosition;
        if (index > 0)
            point.z -= 0.01f;
        anchors[index].position = point;
    }

    private void LateUpdate()
    {
        if (self == null || !self.IsHeld)
            UpdateStack();
    }

    private void UpdateStack(float inheritedWobble = 0f)
    {
        PruneStack();
        float wobble = inheritedWobble + (movement != null ? movement.HitWobbleAngle : 0f) +
            (self != null ? self.FlightAngle : 0f);
        for (int i = 0; i < Count; i++)
        {
            var item = stack[i];
            item.SetCarryWobble(wobble, this);
            PositionSupport(i);
            item.UpdateCarryPosition();
            item.NestedStack?.UpdateStack(wobble);
        }
    }

    internal void EndTransport()
    {
        if (self == null || self.IsGrounded)
            return;
        if (self.IsHeld && self.ReservationOwner is PlayerCarry owner)
        {
            for (var ancestor = owner; ancestor != null; ancestor = ancestor.Self?.ReservationOwner as PlayerCarry)
                BushHideout.ReleasePlayer(ancestor.input);
            if (!owner.TryDrop(self, Facing, animate: false))
            {
                self.FinishTransport();
                owner.RemoveReleased(self);
            }
        }
        else
            self.FinishTransport();
    }

    private void OnDisable()
    {
        OutfitPodium.ReleasePlayer(input);
        BushHideout.ReleasePlayer(input);
        EndTransport();
        PruneStack();
        for (int i = Count - 1; i >= 0; i--)
        {
            var item = stack[i];
            if (!TryDrop(item, Facing, animate: false))
            {
                item.FinishTransport();
                RemoveAt(i);
            }
        }
        RefreshStack();
    }

    private void OnDestroy()
    {
        if (self == null)
            return;
        self.StateChanged -= OnCarryStateChanged;
        self.CanBePickedUp = null;
    }
}

