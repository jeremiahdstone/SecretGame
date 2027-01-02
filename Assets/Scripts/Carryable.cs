using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

public enum CarryState { Grounded, Held, Dropping, Thrown, Transferring }

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public sealed class Carryable : MonoBehaviour
{
    [SerializeField] private SpriteRenderer visual;
    [SerializeField] private Transform anchorPoint;
    [SerializeField] private LayerMask blockingLayers = Physics2D.DefaultRaycastLayers;
    [SerializeField, Min(0f)] private float weight = 1f;
    [SerializeField] private bool weightAffectedByToadBonus;
    [SerializeField] private bool avoidCharactersOnLanding;
    [SerializeField] private FootstepSounds footstepSounds;
    [SerializeField, Range(0f, 1f)] private float throwLandingVolume = 1f;
    [SerializeField] private bool playCarryFootsteps = true;

    [Header("Carry animation")]
    [SerializeField, Min(0.05f)] private float pickupTweenDuration = 0.3f;
    [SerializeField, Min(0.05f)] private float dropTweenDuration = 0.3f;
    [SerializeField, Min(0.05f)] private float settleTweenDuration = 0.22f;
    [SerializeField, Min(0f)] private float carryHopHeight = 0.3f;
    [SerializeField] private string carryPose;
    [SerializeField] private string idlePose;
    [SerializeField] private string hopParameter;

    private enum HeldMotion { None, Pickup, Settle }
    private static readonly List<Carryable> active = new();
    private Rigidbody2D body;
    private Collider2D footprint;
    private Animator animator;
    private CharacterFootsteps footsteps;
    private Component carrier;
    private Carryable carrierItem;
    private Transform carryAnchor;
    private Vector2 lastCarrierPosition;
    private UnityEngine.Object reservationOwner;
    private bool wasSimulated;
    private bool animatorWasEnabled;
    private bool holdingPose;
    private float groundZ;
    private Quaternion groundRotation;
    private int groundSortingOrder;
    private Vector2 storedExtents;
    private Vector2 storedColliderOffset;
    private HeldMotion heldMotion;
    private Tween motion;
    private float progress;
    private Vector3 motionStart;
    private Vector3 settleOffset;
    private Func<Vector3?> transferTarget;
    private Action transferComplete;
    private SpriteRenderer animatedVisual;
    private MaterialPropertyBlock visualProperties;
    private bool originalForceRenderingOff;
    private bool usingVisualCopy;
    private Vector3 visualRestPosition;
    private Tween squash;
    private float squashAmount;
    private float squashAngle;
    private Vector3 flightOffset;
    private float flightAngle;

    internal static IReadOnlyList<Carryable> Active => active;
    internal UnityEngine.Audio.AudioMixerGroup SoundOutput => footstepSounds != null ? footstepSounds.Output : null;
    public CarryState State { get; private set; }
    public bool IsGrounded => State == CarryState.Grounded;
    public bool IsTransported => !IsGrounded;
    public bool IsHeld => State == CarryState.Held;
    public bool IsCarryAnimating => motion != null;
    public bool ReservesLanding => State == CarryState.Dropping || State == CarryState.Thrown;
    internal bool ShowsGroundShadow => IsGrounded || State == CarryState.Thrown;
    internal bool IsInFlight => State == CarryState.Thrown || State == CarryState.Dropping ||
        (IsHeld && carrierItem != null && carrierItem.IsInFlight);
    public UnityEngine.Object ReservationOwner => reservationOwner;
    public Transform AnchorPoint => anchorPoint;
    public LayerMask BlockingLayers => blockingLayers;
    public Vector2 LandingPosition { get; private set; }
    public Vector2 GroundExtents => IsGrounded ? (Vector2)footprint.bounds.extents : storedExtents;
    public Vector2 GroundColliderOffset => IsGrounded
        ? (Vector2)footprint.bounds.center - GroundPosition : storedColliderOffset;
    public Vector2 GroundPosition
    {
        get
        {
            if (!IsHeld)
                return IsGrounded ? body.position : (Vector2)transform.position;
            if (carrierItem != null)
                return carrierItem.GroundPosition;
            return carrier != null ? (Vector2)carrier.transform.position : lastCarrierPosition;
        }
    }
    public Transform LastPlayerDropper { get; private set; }
    public float LastPlayerDropTime { get; private set; } = -1f;
    internal Transform CarrierTransform => IsHeld && carrier != null ? carrier.transform : null;
    internal PlayerCarry NestedStack { get; private set; }
    public float EffectiveWeight => WeightWithContents(false);
    internal bool AvoidCharactersOnLanding => avoidCharactersOnLanding;
    internal float FlightAngle => flightAngle;
    public Vector3 SupportPosition => VisualPoint(anchorPoint != null ? anchorPoint.position :
        visual != null ? new Vector3(visual.bounds.center.x, visual.bounds.max.y, transform.position.z) : transform.position);
    public Vector3 StackSupportPosition => NestedStack != null ? NestedStack.StackTopPosition : SupportPosition;
    internal Vector3 PickupPromptPosition => visual != null && visual.transform != transform
        ? SupportPosition + visual.transform.position - transform.TransformPoint(visualRestPosition)
        : SupportPosition;
    internal Func<Component, bool> CanBePickedUp { private get; set; }
    internal bool CatchableInFlight { private get; set; }
    internal bool IsMotionRenderer(Renderer renderer) => renderer == animatedVisual;
    public event Action<CarryState> StateChanged;
    public event Action<Vector2> Landed;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        footprint = GetComponent<Collider2D>();
        if (visual == null)
            visual = GetComponent<SpriteRenderer>();
        if (anchorPoint == null)
            anchorPoint = transform.Find("anchorPoint");
        animator = visual != null ? visual.GetComponent<Animator>() : null;
        if (visual != null)
            visualRestPosition = transform.InverseTransformPoint(visual.transform.position);
        NestedStack = GetComponent<PlayerCarry>();
        footsteps = new CharacterFootsteps(transform, null, footstepSounds);
    }

    private void OnEnable() => active.Add(this);

    internal float WeightWithContents(bool ignoreToadWeight) =>
        (ignoreToadWeight && weightAffectedByToadBonus ? 0f : weight) +
        (NestedStack != null ? NestedStack.StackWeight(ignoreToadWeight) : 0f);

    internal bool WasRecentlyDroppedBy(Transform player, float memory) =>
        player != null && LastPlayerDropper != null && Time.time - LastPlayerDropTime <= memory &&
        (player == LastPlayerDropper || player.IsChildOf(LastPlayerDropper));

    internal bool CanCarry(Component owner, bool allowCatch = false)
    {
        if (!isActiveAndEnabled || (!IsGrounded && !(allowCatch && CatchableInFlight && State == CarryState.Thrown)) ||
            owner == null || CanBePickedUp?.Invoke(owner) == false)
            return false;
        // Ownership is independent of the Transform hierarchy.
        for (Transform ancestor = owner.transform; ancestor != null;)
        {
            if (ancestor == transform)
                return false;
            ancestor = ancestor.TryGetComponent<Carryable>(out var item) ? item.CarrierTransform : null;
        }
        return true;
    }

    public bool TryReserve(UnityEngine.Object owner)
    {
        if (owner == null || !isActiveAndEnabled || !IsGrounded || (reservationOwner != null && reservationOwner != owner))
            return false;
        reservationOwner = owner;
        return true;
    }

    public void ReleaseReservation(UnityEngine.Object owner)
    {
        if (IsGrounded && reservationOwner == owner)
            reservationOwner = null;
    }

    public bool TryCarry(Transform anchor, Component owner, bool takeGroundReservation = false, bool allowCatch = false)
    {
        if (anchor == null || !CanCarry(owner, allowCatch))
            return false;
        bool catching = State == CarryState.Thrown;
        if (!catching && !takeGroundReservation && !TryReserve(owner))
            return false;

        reservationOwner = owner;
        LastPlayerDropper = null;
        LastPlayerDropTime = -1f;
        Vector2 soundPosition = body.position;
        if (catching)
        {
            motion?.Kill();
            motion = null;
            transform.position += flightOffset;
            flightOffset = Vector3.zero;
            flightAngle = 0f;
        }
        else
        {
            storedExtents = footprint.bounds.extents;
            storedColliderOffset = (Vector2)footprint.bounds.center - body.position;
            groundZ = transform.position.z;
            groundRotation = transform.rotation;
            wasSimulated = body.simulated;
            animatorWasEnabled = animator != null && animator.enabled;
            if (visual != null)
                groundSortingOrder = visual.sortingOrder;
        }
        CancelSquash();
        carrier = owner;
        carrierItem = owner.GetComponent<Carryable>();
        carryAnchor = anchor;
        lastCarrierPosition = carrierItem != null ? carrierItem.GroundPosition : (Vector2)owner.transform.position;
        SetState(CarryState.Held);
        UpdateVisual();
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
        if (visual != null)
        {
            visual.sortingOrder = 3;
        }
        heldMotion = HeldMotion.Pickup;
        ShowCarryPose();
        BeginMotion(pickupTweenDuration, Ease.Linear, FinishHeldMotion);
        if (playCarryFootsteps)
            footsteps.PlayNearby(0.33f, soundPosition, 1.5f);
        return true;
    }

    public bool PutDown(Vector2 position, UnityEngine.Object owner, bool animate = true)
        => PutDown(position, owner, animate, dropTweenDuration, carryHopHeight);

    internal bool PutDown(Vector2 position, UnityEngine.Object owner, bool animate, float duration, float height)
    {
        if (!IsHeld || reservationOwner != owner)
            return false;
        RecordRelease(owner);
        transform.rotation = groundRotation;
        LandingPosition = position;
        SetState(CarryState.Dropping);
        if (animate)
        {
            ShowCarryPose();
            dropArcHeight = height;
            BeginMotion(duration, Ease.Linear, () => RestoreGround(position, playCarryFootsteps));
        }
        else
            RestoreGround(position, playCarryFootsteps);
        return true;
    }

    private float dropArcHeight;

    internal bool BeginTransfer(UnityEngine.Object owner, float seconds, Func<Vector3?> target, Action completed)
    {
        if (!IsHeld || reservationOwner != owner)
            return false;
        transferTarget = target;
        transferComplete = completed;
        transform.rotation = groundRotation;
        SetState(CarryState.Transferring);
        ShowCarryPose();
        BeginMotion(seconds, Ease.Linear, FinishTransfer);
        return true;
    }

    internal void FinishTransfer()
    {
        if (State != CarryState.Transferring)
            return;
        Vector3? target = transferTarget?.Invoke();
        if (!target.HasValue)
        {
            CancelTransfer();
            return;
        }
        var completed = transferComplete;
        RestoreGround(AlignToSupport(target.Value));
        completed?.Invoke();
    }

    private void CancelTransfer()
    {
        if (!CarryPlacement.TryFindDropPosition(this, lastCarrierPosition, Vector2.down, 0.9f, out var landing))
            landing = lastCarrierPosition;
        RestoreGround(landing);
    }

    private void RecordRelease(UnityEngine.Object owner)
    {
        LastPlayerDropper = owner is PlayerCarry player ? player.transform : null;
        LastPlayerDropTime = LastPlayerDropper != null ? Time.time : -1f;
    }

    internal bool Launch(PlayerCarry owner, Vector2 origin, Vector2 landing,
        float seconds, float height, float rotation, float intensity)
    {
        if (!IsHeld || reservationOwner != owner)
            return false;
        Vector3 startOffset = (Vector2)transform.position - origin;
        if (NestedStack?.HasHeldItems() == true)
        {
            rotation = 0f;
            CancelSquash();
        }
        RecordRelease(owner);
        lastCarrierPosition = origin;
        LandingPosition = landing;
        transform.rotation = groundRotation;
        RestoreIdlePose();
        SetState(CarryState.Thrown);
        BeginMotion(seconds, Ease.Linear, () => FinishFlight(origin, intensity));
        UpdateFlight(origin, startOffset, height, rotation);
        motion.OnUpdate(() => UpdateFlight(origin, startOffset, height, rotation));
        return true;
    }

    private static Vector3 ArcOffset(Vector3 startOffset, float height, float t) =>
        startOffset * (1f - t) + Vector3.up * (4f * height * t * (1f - t));

    private void UpdateFlight(Vector2 origin, Vector3 startOffset, float height, float rotation)
    {
        Vector2 point = Vector2.Lerp(origin, LandingPosition, progress);
        transform.position = new Vector3(point.x, point.y, groundZ);
        body.position = point;
        flightOffset = ArcOffset(startOffset, height, progress);
        flightAngle = rotation * progress;
        UpdateVisual();
    }

    private void FinishFlight(Vector2 origin, float intensity)
    {
        Vector2 point = LandingPosition;
        // A dynamic collider may have entered the reserved area during flight.
        if (!CarryPlacement.CanLandThrow(this, point) &&
            !CarryPlacement.TryFindDropPosition(this, point, origin - point, 0.65f, out point))
            point = CarryPlacement.TryFindDropPosition(this, origin, LandingPosition - origin, 0.9f, out var nearby)
                ? nearby : origin;
        RestoreGround(point);
        footsteps.PlayNearby(throwLandingVolume, point, 1f);
        PlaySquash(intensity);
    }

    internal void FinishTransport()
    {
        if (State == CarryState.Thrown)
            FinishFlight(lastCarrierPosition, 0f);
        else if (State == CarryState.Dropping)
            RestoreGround(LandingPosition);
        else if (IsHeld)
        {
            Vector2 origin = GroundPosition;
            bool found = CarryPlacement.TryFindDropPosition(this, origin, Vector2.down, 1.5f, out var point);
            RestoreGround(found ? point : origin);
        }
    }

    internal void SettleOnCarryAnchor(PlayerCarry owner)
    {
        if (!IsHeld || reservationOwner != owner || heldMotion == HeldMotion.Pickup)
            return;
        settleOffset = transform.position - AlignToSupport(carryAnchor.position);
        heldMotion = HeldMotion.Settle;
        ShowCarryPose();
        BeginMotion(settleTweenDuration, Ease.InOutSine, FinishHeldMotion);
    }

    internal void SetCarryWobble(float degrees, PlayerCarry owner)
    {
        if (IsHeld && reservationOwner == owner)
            transform.rotation = Quaternion.Euler(0f, 0f, degrees) * groundRotation;
    }

    private Vector3 AlignToSupport(Vector3 position)
    {
        if (visual != null)
        {
            position.x -= visual.bounds.center.x - transform.position.x;
            position.y -= visual.bounds.min.y - transform.position.y;
        }
        return position;
    }

    private void BeginMotion(float seconds, Ease ease, TweenCallback complete)
    {
        motion?.Kill();
        progress = 0f;
        motionStart = transform.position;
        motion = DOTween.To(() => progress, value => progress = value, 1f, seconds)
            .SetEase(ease).SetTarget(this).OnComplete(complete);
    }

    private void FinishHeldMotion()
    {
        motion = null;
        heldMotion = HeldMotion.None;
        RestoreIdlePose();
        if (IsHeld && carryAnchor != null)
            transform.position = AlignToSupport(carryAnchor.position);
    }

    private void ShowCarryPose()
    {
        if (string.IsNullOrEmpty(carryPose) || animator == null || animator.runtimeAnimatorController == null)
            return;
        animator.enabled = true;
        if (!string.IsNullOrEmpty(hopParameter))
            animator.SetBool(hopParameter, carryPose != idlePose);
        animator.Play(carryPose, 0, 0f);
        animator.Update(0f);
        animator.enabled = false;
        holdingPose = true;
    }

    private void RestoreIdlePose()
    {
        if (!holdingPose)
            return;
        holdingPose = false;
        if (animator == null || animator.runtimeAnimatorController == null)
            return;
        animator.enabled = true;
        if (animator.isActiveAndEnabled)
        {
            if (!string.IsNullOrEmpty(hopParameter))
                animator.SetBool(hopParameter, false);
            animator.Play(idlePose, 0, 0f);
            animator.Update(0f);
        }
        animator.enabled = animatorWasEnabled;
    }

    private void RestoreGround(Vector2 position, bool playLanding = false)
    {
        motion?.Kill();
        motion = null;
        heldMotion = HeldMotion.None;
        RestoreIdlePose();
        flightOffset = Vector3.zero;
        flightAngle = 0f;
        transform.SetPositionAndRotation(new Vector3(position.x, position.y, groundZ), groundRotation);
        body.position = position;
        body.simulated = wasSimulated;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        if (visual != null)
            visual.sortingOrder = groundSortingOrder;
        carrier = null;
        carrierItem = null;
        carryAnchor = null;
        transferTarget = null;
        transferComplete = null;
        reservationOwner = null;
        SetState(CarryState.Grounded);
        UpdateVisual();
        Landed?.Invoke(position);
        if (playLanding)
            footsteps.PlayNearby(0.33f, position, 1f);
    }

    private void SetState(CarryState state)
    {
        State = state;
        StateChanged?.Invoke(state);
    }

    private void LateUpdate()
    {
        if (!IsHeld || carrier == null || !(carrier is PlayerCarry))
            UpdateCarryPosition();
        UpdateVisual();
    }

    public void UpdateCarryPosition()
    {
        if (State == CarryState.Dropping)
        {
            var target = new Vector3(LandingPosition.x, LandingPosition.y, groundZ);
            transform.position = CarryPlacement.HopPosition(motionStart, target, progress, dropArcHeight);
            return;
        }
        if (State == CarryState.Transferring)
        {
            Vector3? point = transferTarget?.Invoke();
            if (point.HasValue)
                transform.position = CarryPlacement.HopPosition(motionStart, AlignToSupport(point.Value), progress, carryHopHeight);
            else
                CancelTransfer();
            return;
        }
        if (!IsHeld)
            return;
        if (carryAnchor == null || carrier == null)
        {
            RestoreGround(lastCarrierPosition);
            return;
        }
        lastCarrierPosition = carrierItem != null ? carrierItem.GroundPosition : (Vector2)carrier.transform.position;
        Vector3 targetPosition = AlignToSupport(carryAnchor.position);
        if (heldMotion == HeldMotion.Pickup)
            transform.position = CarryPlacement.HopPosition(motionStart, targetPosition, progress, carryHopHeight);
        else if (heldMotion == HeldMotion.Settle)
            transform.position = targetPosition + settleOffset * (1f - progress);
        else
            transform.position = targetPosition;
        UpdateVisual();
    }

    internal Vector3 VisualPoint(Vector3 worldPoint) =>
        transform.position + flightOffset + Quaternion.Euler(0f, 0f, flightAngle) * (worldPoint - transform.position);

    internal void PlaySquash(float intensity, float wobbleDegrees = 0f)
    {
        squash?.Kill();
        squashAmount = 0f;
        squashAngle = 0f;
        if ((intensity <= 0f && wobbleDegrees == 0f) || !isActiveAndEnabled)
            return;
        squash = DOTween.Sequence()
            .Append(DOTween.To(() => squashAmount, value => squashAmount = value, intensity, 0.065f).SetEase(Ease.OutQuad))
            .Join(DOTween.To(() => squashAngle, value => squashAngle = value, wobbleDegrees, 0.065f).SetEase(Ease.OutQuad))
            .Append(DOTween.To(() => squashAmount, value => squashAmount = value, -intensity * 0.45f, 0.07f))
            .Join(DOTween.To(() => squashAngle, value => squashAngle = value, -wobbleDegrees * 0.55f, 0.07f))
            .Append(DOTween.To(() => squashAmount, value => squashAmount = value, 0f, 0.1f).SetEase(Ease.OutCubic))
            .Join(DOTween.To(() => squashAngle, value => squashAngle = value, 0f, 0.1f).SetEase(Ease.OutCubic))
            .SetTarget(this).OnComplete(() => squash = null);
        UpdateVisual();
    }

    internal void CancelSquash()
    {
        squash?.Kill();
        squash = null;
        squashAmount = 0f;
        squashAngle = 0f;
        UpdateVisual();
    }

    private void UpdateVisual()
    {
        if (visual == null)
            return;
        // A visual copy lets root-animated characters keep their existing clips and
        // lets the shadow continue using its original, unmodified Transform.
        bool needsCopy = State == CarryState.Thrown || squash != null;
        if (needsCopy)
        {
            if (animatedVisual == null)
            {
                var instance = new GameObject("Carry Motion Visual");
                instance.layer = visual.gameObject.layer;
                instance.transform.SetParent(transform, false);
                animatedVisual = instance.AddComponent<SpriteRenderer>();
                visualProperties = new MaterialPropertyBlock();
            }
            if (!usingVisualCopy)
            {
                originalForceRenderingOff = visual.forceRenderingOff;
                visual.forceRenderingOff = true;
                usingVisualCopy = true;
            }
            var rotation = Quaternion.Euler(0f, 0f, flightAngle + squashAngle);
            animatedVisual.transform.SetPositionAndRotation(VisualPoint(visual.transform.position), rotation * visual.transform.rotation);
            var scale = visual.transform == transform ? Vector3.one : visual.transform.localScale;
            animatedVisual.transform.localScale = Vector3.Scale(scale, new Vector3(1f + squashAmount, 1f - squashAmount, 1f));
            animatedVisual.sprite = visual.sprite;
            animatedVisual.color = visual.color;
            animatedVisual.flipX = visual.flipX;
            animatedVisual.flipY = visual.flipY;
            animatedVisual.sharedMaterial = visual.sharedMaterial;
            animatedVisual.sortingLayerID = visual.sortingLayerID;
            animatedVisual.sortingOrder = visual.sortingOrder;
            animatedVisual.spriteSortPoint = visual.spriteSortPoint;
            animatedVisual.maskInteraction = visual.maskInteraction;
            visual.GetPropertyBlock(visualProperties);
            animatedVisual.SetPropertyBlock(visualProperties);
            animatedVisual.enabled = visual.enabled && !originalForceRenderingOff;
        }
        else if (usingVisualCopy)
        {
            visual.forceRenderingOff = originalForceRenderingOff;
            animatedVisual.enabled = false;
            usingVisualCopy = false;
        }
    }

    private void OnDisable()
    {
        active.Remove(this);
        squash?.Kill();
        squash = null;
        squashAmount = 0f;
        squashAngle = 0f;
        FinishTransport();
        if (State == CarryState.Transferring)
            CancelTransfer();
        reservationOwner = null;
        UpdateVisual();
    }
}
