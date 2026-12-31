using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>Random ground-plane hops with a separate visual arc and pauses between hops.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public partial class FrogWander : MonoBehaviour
{
    private const float HopSoundVolume = 0.25f;
    private const float CarrySoundVolume = 0.33f;
    private const float TakeoffPitch = 1.5f;
    private const float LandingPitch = 1f;

    [SerializeField] private FrogWanderArea wanderArea;
    [SerializeField] private Transform visual;
    [SerializeField] private Transform anchorPoint;
    [SerializeField] private Vector2 hopDistance = new Vector2(0.5f, 1f);
    [SerializeField] private Vector2 hopDuration = new Vector2(0.25f, 0.4f);
    [SerializeField] private Vector2 idleDuration = new Vector2(0.6f, 1.8f);
    [SerializeField, Min(0f)] private float hopHeight = 0.2f;
    [SerializeField] private LayerMask obstacleLayers = ~0;
    [SerializeField, Min(0.001f)] private float obstaclePadding = 0.03f;
    [SerializeField] private FootstepSounds footstepSounds;

    [Header("Carry animation")]
    [SerializeField, Min(0.05f)] private float pickupTweenDuration = 0.3f;
    [SerializeField, Min(0.05f)] private float dropTweenDuration = 0.3f;
    [SerializeField, Min(0.05f)] private float settleTweenDuration = 0.22f;
    [SerializeField, Min(0f)] private float carryHopHeight = 0.3f;

    private static readonly int Hopping = Animator.StringToHash("IsHopping");
    private static readonly int HopSpeed = Animator.StringToHash("HopAnimationSpeed");
    private readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(16);
    private Rigidbody2D body;
    private Collider2D groundCollider;
    private Animator animator;
    private Duck duck;
    private CharacterFootsteps footsteps;
    private SpriteRenderer sprite;
    private Vector3 visualRestPosition;
    private Vector2 hopStart;
    private Vector2 hopEnd;
    private float elapsed;
    private float duration;
    private float idleRemaining;
    private float jumpClipLength = 1f;
    private static readonly List<FrogWander> activeFrogs = new List<FrogWander>();
    private static readonly List<FrogWander> activeCollectibles = new List<FrogWander>();
    private Object reservationOwner;
    private Transform carryAnchor;
    private Transform carrier;
    private bool carried;
    private bool previousSimulated;
    private float groundZ;
    private Vector2 carriedExtents;
    private Vector2 carriedColliderOffset;
    private Vector2 lastCarrierPosition;
    private SpriteRenderer[] carriedSprites;
    private int[] originalSortingOrders;
    private float carriedHeight;
    private enum CarryMotion { None, Pickup, Drop, Settle, Deposit }
    private CarryMotion carryMotion;
    private Tween carryTween;
    private float carryProgress;
    private Vector3 carryMotionStart;
    private Vector3 settleOffset;
    private Vector3 dropTarget;
    private Mailbox depositMailbox;
    private RunData depositRun;
    private bool animatorEnabledBeforeCarry;
    private Quaternion rotationBeforeCarry;

    public bool IsHopping { get; private set; }
    public FrogWanderArea WanderArea { get => wanderArea; set => wanderArea = value; }
    public static IReadOnlyList<FrogWander> ActiveFrogs => activeFrogs;
    internal static IReadOnlyList<FrogWander> ActiveCollectibles => activeCollectibles;
    public bool IsCarried => carried;
    public bool IsDuck => duck != null;
    public Object ReservationOwner => reservationOwner;
    public LayerMask BlockingLayers => obstacleLayers;
    public float CarriedHeight => carriedHeight;
    public Transform AnchorPoint => anchorPoint;
    public bool IsCarryAnimating => carryMotion != CarryMotion.None;
    public bool IsDropping => carryMotion == CarryMotion.Drop;
    public Vector2 DropPosition => dropTarget;
    public Transform LastPlayerDropper { get; private set; }
    public float LastPlayerDropTime { get; private set; } = -1f;

    internal bool WasRecentlyDroppedBy(Transform player, float memory) =>
        player != null && LastPlayerDropper != null && LastPlayerDropTime >= 0f &&
        Time.time - LastPlayerDropTime <= memory &&
        (player == LastPlayerDropper || player.IsChildOf(LastPlayerDropper));
    public Vector3 StackSupportPosition => anchorPoint != null ? anchorPoint.position :
        sprite != null ? new Vector3(sprite.bounds.center.x, sprite.bounds.max.y, transform.position.z) : transform.position;
    public Vector3 PickupPromptPosition => anchorPoint != null && visual != null
        ? anchorPoint.position + visual.position - transform.TransformPoint(visualRestPosition)
        : StackSupportPosition;
    public bool IsOutsideAssignedHabitat => wanderArea != null && !carried &&
        !wanderArea.Contains(body != null ? body.position : (Vector2)transform.position);
    public Vector2 GroundExtents => carried ? carriedExtents : (Vector2)groundCollider.bounds.extents;
    public Vector2 GroundColliderOffset => carried ? carriedColliderOffset :
        (Vector2)groundCollider.bounds.center - body.position;

    public bool TryReserve(Object owner)
    {
        if (owner == null || !isActiveAndEnabled || carried || (reservationOwner != null && reservationOwner != owner))
            return false;
        reservationOwner = owner;
        return true;
    }

    public void ReleaseReservation(Object owner)
    {
        if (!carried && reservationOwner == owner)
            reservationOwner = null;
    }

    public bool TryCarry(Transform anchor, Component owner, bool takeGroundReservation = false)
    {
        if (anchor == null || owner == null)
            return false;
        if (takeGroundReservation && owner != null && isActiveAndEnabled && !carried)
            reservationOwner = owner;
        if (anchor == null || !TryReserve(owner))
            return false;
        LastPlayerDropper = null;
        LastPlayerDropTime = -1f;
        carriedExtents = groundCollider.bounds.extents;
        carriedColliderOffset = (Vector2)groundCollider.bounds.center - body.position;
        groundZ = transform.position.z;
        rotationBeforeCarry = transform.rotation;
        previousSimulated = body.simulated;
        FinishHop();
        animatorEnabledBeforeCarry = animator != null && animator.enabled;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
        carryAnchor = anchor;
        carrier = owner.transform;
        lastCarrierPosition = carrier.position;
        carried = true;
        carriedSprites = GetComponentsInChildren<SpriteRenderer>();
        Bounds visualBounds = groundCollider.bounds;
        if (carriedSprites.Length > 0)
        {
            visualBounds = carriedSprites[0].bounds;
            foreach (var renderer in carriedSprites)
                visualBounds.Encapsulate(renderer.bounds);
        }
        carriedHeight = Mathf.Max(carriedExtents.y * 2f, visualBounds.size.y);
        originalSortingOrders = new int[carriedSprites.Length];
        for (int i = 0; i < carriedSprites.Length; i++)
        {
            originalSortingOrders[i] = carriedSprites[i].sortingOrder;
            carriedSprites[i].sortingOrder = 3;
        }
        BeginCarryMotion(CarryMotion.Pickup, pickupTweenDuration);
        footsteps.PlayNearby(CarrySoundVolume, body.position, TakeoffPitch);
        if (owner is PlayerFrogCarry)
            UIAudio.PlayPress(0.8f, 1f);
        return true;
    }

    public bool PutDown(Vector2 position, Object owner, bool animate = true)
    {
        if (!carried || reservationOwner != owner || carryMotion == CarryMotion.Deposit)
            return false;
        LastPlayerDropper = owner is PlayerFrogCarry player ? player.transform : null;
        LastPlayerDropTime = LastPlayerDropper != null ? Time.time : -1f;
        transform.rotation = rotationBeforeCarry;
        if (animate)
        {
            dropTarget = new Vector3(position.x, position.y, groundZ);
            BeginCarryMotion(CarryMotion.Drop, dropTweenDuration);
        }
        else
            LandFromCarry(position);
        return true;
    }

    internal bool TryDeposit(Mailbox mailbox, Object owner)
    {
        if (!carried || reservationOwner != owner || carryMotion == CarryMotion.Deposit || !mailbox.isActiveAndEnabled)
            return false;
        depositMailbox = mailbox;
        var session = GameSession.instance;
        depositRun = session != null ? session.CurrentRun : null;
        transform.rotation = rotationBeforeCarry;
        BeginCarryMotion(CarryMotion.Deposit, mailbox.ScheduleLanding());
        return true;
    }

    internal void CompletePendingDeposit(RunData run)
    {
        if (carryMotion != CarryMotion.Deposit || depositRun != run) return;
        carryTween?.Kill();
        CompleteCarryMotion();
    }

    public void SettleOnCarryAnchor(Object owner)
    {
        if (!carried || reservationOwner != owner || carryMotion == CarryMotion.Drop ||
            carryMotion == CarryMotion.Pickup || carryMotion == CarryMotion.Deposit)
            return;
        BeginCarryMotion(CarryMotion.Settle, settleTweenDuration);
    }

    public void SetCarryWobble(float degrees, Object owner)
    {
        if (carried && reservationOwner == owner && carryMotion != CarryMotion.Drop && carryMotion != CarryMotion.Deposit)
            transform.rotation = Quaternion.Euler(0f, 0f, degrees) * rotationBeforeCarry;
    }

    private Vector3 AlignToSupport(Vector3 position)
    {
        if (sprite != null)
        {
            // A sprite's pivot need not be centered. Align its bottom-center to the support.
            position.x -= sprite.bounds.center.x - transform.position.x;
            position.y -= sprite.bounds.min.y - transform.position.y;
        }
        return position;
    }

    private void BeginCarryMotion(CarryMotion motion, float seconds)
    {
        KillCarryTween();
        carryMotionStart = transform.position;
        ShowCarryJumpFrame();
        carryMotion = motion;
        carryProgress = 0f;
        if (motion == CarryMotion.Settle)
            settleOffset = transform.position - AlignToSupport(carryAnchor.position);
        // Tween progress instead of a fixed endpoint: a carried target can move every frame.
        carryTween = DOTween.To(() => carryProgress, value => carryProgress = value, 1f, seconds)
            .SetEase(motion == CarryMotion.Settle ? Ease.InOutSine : Ease.Linear)
            .SetTarget(this)
            .OnComplete(CompleteCarryMotion);
    }

    private void CompleteCarryMotion()
    {
        CarryMotion completed = carryMotion;
        carryTween = null;
        if (completed == CarryMotion.Deposit)
        {
            if (depositMailbox == null || !depositMailbox.isActiveAndEnabled)
            {
                CancelDeposit();
                return;
            }

            transform.position = AlignToSupport(depositMailbox.LandingPosition);
            RestoreCarryIdleFrame();
            var depositor = reservationOwner is PlayerFrogCarry playerCarry
                ? playerCarry.GetComponent<UnityEngine.InputSystem.PlayerInput>() : null;
            if (duck != null) depositMailbox.ReceiveDuck(duck, depositRun, depositor);
            else depositMailbox.ReceiveFrog(GetComponent<Frog>(), depositRun, depositor);
            carried = false;
            carryMotion = CarryMotion.None;
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }

        carryMotion = CarryMotion.None;
        RestoreCarryIdleFrame();
        if (completed == CarryMotion.Drop)
            LandFromCarry(dropTarget);
        else if (carried && carryAnchor != null)
            transform.position = AlignToSupport(carryAnchor.position);
    }

    private void ShowCarryJumpFrame()
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return;
        animator.enabled = true;
        animator.SetBool(Hopping, duck == null);
        animator.Play(duck != null ? "Idle" : "Hop", 0, 0f);
        animator.Update(0f);
        // The existing Hop clip contains the jumping sprite; hold that pose during the tween.
        animator.enabled = false;
    }

    private void RestoreCarryIdleFrame()
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return;
        animator.enabled = true;
        animator.SetBool(Hopping, false);
        animator.Play("Idle", 0, 0f);
        animator.Update(0f);
        animator.enabled = animatorEnabledBeforeCarry;
    }

    private void KillCarryTween()
    {
        if (carryTween != null)
            carryTween.Kill(false);
        carryTween = null;
        carryMotion = CarryMotion.None;
    }

    private void LandFromCarry(Vector2 position)
    {
        RestoreFromCarry(position);
        PlayLanding(position, CarrySoundVolume);
    }

    private void RestoreFromCarry(Vector2 position)
    {
        KillCarryTween();
        RestoreCarryIdleFrame();
        transform.rotation = rotationBeforeCarry;
        transform.position = new Vector3(position.x, position.y, groundZ);
        body.position = position;
        body.simulated = previousSimulated;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        for (int i = 0; carriedSprites != null && i < carriedSprites.Length; i++)
            if (carriedSprites[i] != null)
                carriedSprites[i].sortingOrder = originalSortingOrders[i];
        carried = false;
        carryAnchor = null;
        carrier = null;
        depositMailbox = null;
        depositRun = null;
        reservationOwner = null;
        idleRemaining = Random.Range(idleDuration.x, idleDuration.y);
        // Unity can clear pairwise collision ignores when a rigidbody is unsimulated.
        FrogCollisionRules.RegisterFrog(this);
    }

    private void LateUpdate()
    {
        UpdateCarryPosition();
        UpdateRibbit();
    }

    public void UpdateCarryPosition()
    {
        if (!carried)
            return;
        if (carryMotion == CarryMotion.Drop)
        {
            transform.position = CarryHopPosition(carryMotionStart, dropTarget);
            return;
        }
        if (carryMotion == CarryMotion.Deposit)
        {
            if (depositMailbox != null && depositMailbox.isActiveAndEnabled)
                transform.position = CarryHopPosition(carryMotionStart, AlignToSupport(depositMailbox.LandingPosition));
            else
                CancelDeposit();
            return;
        }
        if (carryAnchor == null || carrier == null || reservationOwner == null)
        {
            RestoreFromCarry(lastCarrierPosition);
            return;
        }
        lastCarrierPosition = carrier.position;
        // Keep the frog independent of the carrier hierarchy so destroying a guard cannot destroy it.
        Vector3 target = AlignToSupport(carryAnchor.position);
        if (carryMotion == CarryMotion.Pickup)
            transform.position = CarryHopPosition(carryMotionStart, target);
        else if (carryMotion == CarryMotion.Settle)
            transform.position = target + settleOffset * (1f - carryProgress);
        else
            transform.position = target;
    }

    private void CancelDeposit()
    {
        Vector2 origin = lastCarrierPosition;
        if (!FrogPlacement.TryFindDropPosition(this, origin, Vector2.down, 0.9f, out var landing))
            landing = origin;
        RestoreFromCarry(landing);
    }

    private Vector3 CarryHopPosition(Vector3 start, Vector3 end)
        => FrogPlacement.HopPosition(start, end, carryProgress, carryHopHeight);

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        duck = GetComponent<Duck>();
        groundCollider = GetComponent<Collider2D>();
        footsteps = new CharacterFootsteps(transform, null, footstepSounds);
        body.gravityScale = 0f;
        body.constraints |= RigidbodyConstraints2D.FreezeRotation;
        if (visual == null)
        {
            Debug.LogError("Assign the frog's Visual child to FrogWander.", this);
            enabled = false;
            return;
        }
        visualRestPosition = visual.localPosition;
        animator = visual.GetComponent<Animator>();
        sprite = visual.GetComponent<SpriteRenderer>();
        if (anchorPoint == null)
            anchorPoint = transform.Find("anchorPoint");
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name.EndsWith(duck != null ? "Walk" : "Jump", System.StringComparison.OrdinalIgnoreCase))
                    jumpClipLength = Mathf.Max(clip.length, 0.001f);
        }
    }

    private void OnEnable()
    {
        activeCollectibles.Add(this);
        if (!IsDuck) activeFrogs.Add(this);
        FrogCollisionRules.RegisterFrog(this);
        idleRemaining = Random.Range(idleDuration.x, idleDuration.y);
        if (ribbitSound != null && ribbitReaction != null)
            ScheduleRibbit(staggerStart: true);
    }

    private void FixedUpdate()
    {
        if (carried || GameSession.BlocksRoundGameplay)
            return;
        if (!IsHopping)
        {
            body.linearVelocity = Vector2.zero;
            idleRemaining -= Time.fixedDeltaTime;
            if (idleRemaining <= 0f)
                TryStartHop();
            return;
        }

        elapsed += Time.fixedDeltaTime;
        float progress = Mathf.Clamp01(elapsed / duration);
        Vector2 desiredPosition = Vector2.Lerp(hopStart, hopEnd, progress);
        Vector2 delta = desiredPosition - body.position;
        // Sweep the ground collider each step, including against moving obstacles.
        // Trigger volumes do not block frogs. The Visual child never moves the collider upward.
        if (Blocked(delta, out float clearDistance))
        {
            Vector2 landing = body.position + delta.normalized * clearDistance;
            body.MovePosition(landing);
            LandHop(landing);
            return;
        }

        body.MovePosition(desiredPosition);
        visual.localPosition = visualRestPosition + Vector3.up * (Mathf.Sin(progress * Mathf.PI) * hopHeight);
        if (progress >= 1f)
            LandHop(desiredPosition);
    }

    private void TryStartHop()
    {
        Bounds bounds = wanderArea != null ? wanderArea.Bounds : default;
        bool stayInHabitat = wanderArea != null && bounds.Contains(
            new Vector3(body.position.x, body.position.y, bounds.center.z));
        Vector2 min = Vector2.zero;
        Vector2 max = Vector2.zero;
        if (stayInHabitat)
        {
            Vector2 margin = groundCollider.bounds.extents;
            min = (Vector2)bounds.min + margin + Vector2.one * obstaclePadding;
            max = (Vector2)bounds.max - margin - Vector2.one * obstaclePadding;
            if (min.x > max.x || min.y > max.y)
            {
                idleRemaining = 0.5f;
                return;
            }
        }

        for (int attempt = 0; attempt < 16; attempt++)
        {
            Vector2 direction = Random.insideUnitCircle.normalized;
            Vector2 target = body.position + direction * Random.Range(hopDistance.x, hopDistance.y);
            if (direction.sqrMagnitude < 0.5f ||
                (stayInHabitat && (target.x < min.x || target.x > max.x || target.y < min.y || target.y > max.y)) ||
                Blocked(target - body.position, out _))
                continue;

            hopStart = body.position;
            hopEnd = target;
            elapsed = 0f;
            duration = Random.Range(hopDuration.x, hopDuration.y);
            IsHopping = true;
            if (sprite != null && Mathf.Abs(direction.x) > 0.05f)
                sprite.flipX = direction.x < 0f;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                animator.SetFloat(HopSpeed, jumpClipLength / duration);
                animator.SetBool(Hopping, true);
            }
            footsteps.PlayNearby(HopSoundVolume, hopStart, TakeoffPitch);
            return;
        }
        idleRemaining = Random.Range(idleDuration.x, idleDuration.y);
    }

    private bool Blocked(Vector2 delta, out float clearDistance)
    {
        clearDistance = delta.magnitude;
        if (clearDistance < 0.0001f)
            return false;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(obstacleLayers);
        filter.useTriggers = false;
        int count = groundCollider.Cast(delta.normalized, filter, hits, clearDistance + obstaclePadding);
        bool blocked = false;
        for (int i = 0; i < count; i++)
        {
            if (FrogCollisionRules.IsCharacter(hits[i].collider))
                continue;
            if (Vector2.Dot(hits[i].normal, delta) >= 0f)
                continue; // Allow moving away from an existing contact.
            clearDistance = Mathf.Min(clearDistance, Mathf.Max(0f, hits[i].distance - obstaclePadding));
            blocked = true;
        }
        return blocked;
    }

    private void LandHop(Vector2 position)
    {
        FinishHop();
        PlayLanding(position, HopSoundVolume);
    }

    private void PlayLanding(Vector2 position, float volume) =>
        footsteps.PlayNearby(volume, position, LandingPitch);

    private void FinishHop()
    {
        IsHopping = false;
        idleRemaining = Random.Range(idleDuration.x, idleDuration.y);
        visual.localPosition = visualRestPosition;
        if (animator != null && animator.runtimeAnimatorController != null)
            animator.SetBool(Hopping, false);
    }

    private void OnDisable()
    {
        StopRibbit();
        activeCollectibles.Remove(this);
        activeFrogs.Remove(this);
        if (carried)
            RestoreFromCarry(carryMotion == CarryMotion.Drop ? (Vector2)dropTarget : lastCarrierPosition);
        reservationOwner = null;
        if (body != null)
            body.linearVelocity = Vector2.zero;
        if (visual != null)
            FinishHop();
    }

    private void OnDestroy() => FrogCollisionRules.UnregisterFrog(this);

    private void OnValidate()
    {
        hopDistance = ValidateRange(hopDistance, 0.05f);
        hopDuration = ValidateRange(hopDuration, 0.05f);
        idleDuration = ValidateRange(idleDuration, 0.02f);
        ribbitInterval = ValidateRange(ribbitInterval, 1f);
        ribbitPitch = ValidateRange(ribbitPitch, 0.1f);
    }

    private static Vector2 ValidateRange(Vector2 range, float minimum)
    {
        range.x = Mathf.Max(minimum, range.x);
        range.y = Mathf.Max(range.x, range.y);
        return range;
    }
}
