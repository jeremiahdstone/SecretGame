using System.Collections.Generic;
using Pathfinding;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

public partial class StealthEnemyAI
{
    public enum FrogRetrievalPhase { None, Shocked, Pursuing, Carrying, ReturningToPickup, CheckingPickup }

    [Header("Sound investigation")]
    [SerializeField, Min(0f)] private float soundHearingRadius = 3f;
    [SerializeField, Min(0.1f)] private float soundLookDuration = 2f;

    [Header("Reaction animations")]
    [SerializeField] private AnimationClip shockedReaction;
    [SerializeField] private AnimationClip questionReaction;
    [Tooltip("Offset above the visible detection meter or the enemy's head when the meter is hidden.")]
    [SerializeField] private Vector3 reactionOffset = new Vector3(0f, 0f, -0.02f);

    [Header("Escaped frogs")]
    [SerializeField] private bool retrieveEscapedFrogs = true;
    [SerializeField, Min(0f)] private float frogShockDuration = 0.2f;
    [SerializeField, Min(0.1f)] private float frogRecheckDuration = 3f;
    [SerializeField, Min(0f)] private float frogChaseSpeed = 3f;
    [SerializeField, Min(0f)] private float frogCarrySpeed = 1.6f;
    [SerializeField, Min(0.1f)] private float frogPickupDistance = 0.9f;
    [SerializeField, Min(0.1f)] private float frogTaskTimeout = 30f;
    [SerializeField] private Transform frogCarryPoint;
    [SerializeField] private Vector3 frogCarryOffset = new Vector3(0f, 0.85f, -0.05f);

    [Header("Aggro frog retrieval")]
    [Tooltip("Recent drops by the pursued player trigger urgent retrieval instead of the casual reaction.")]
    [SerializeField, Min(0f)] private float aggroFrogDropMemory = 5f;
    [SerializeField, Min(0f)] private float aggroFrogPickupSpeed = 4.5f;
    [SerializeField, Min(0f)] private float aggroFrogReturnSpeed = 4f;

    [Header("Witnessed bush investigation")]
    [SerializeField, Min(0.1f)] private float bushInvestigationDistance = 1.2f;
    [Tooltip("Seconds of clear forward view needed during the entry hop. Confirmed sightings are remembered even if sight is lost before landing. Only an existing pursuit can identify the hiding place.")]
    [SerializeField, Min(0f)] private float bushEntryConfirmationTime = 0.15f;
    [Tooltip("Optional narrower forward cone for witnessing entry. Zero uses the enemy's current forward vision cone.")]
    [SerializeField, Range(0f, 179f)] private float bushEntryWitnessAngle;
    [Tooltip("Optional shorter range for witnessing entry. Zero uses the enemy's current vision range.")]
    [SerializeField, Min(0f)] private float bushEntryWitnessRange;
    [Tooltip("Seconds investigating within reach before forcing the witnessed player to hop out.")]
    [SerializeField, Min(0f)] private float bushForceOutDelay = 0.5f;
    private struct BushWitness
    {
        public Transform Player;
        public BushHideout Bush;
        public Vector2 Position;
        public float SeenAt;
        public Vector2 EntryPosition;
        public float VisibleDuration;
        public float SampledAt;
        public bool Confirmed;
    }
    private readonly Dictionary<Transform, BushWitness> pendingBushEntries = new();
    private readonly Dictionary<Transform, BushWitness> witnessedBushes = new();
    private BushHideout investigatedBush;
    private float bushForceOutRemaining;
    private bool bushReachedStandPoint;
    public BushHideout InvestigatedBush => investigatedBush;

    [Header("Incapacitation")]
    [SerializeField, Min(0.1f)] private float incapacitationDuration = 60f;
    [SerializeField, Min(0.1f)] private float recoverySearchDuration = 8f;
    [SerializeField, Min(0.1f)] private float recoverySearchRadius = 2f;
    [SerializeField] private Color incapacitatedTint = new Color(0.45f, 0.45f, 0.45f, 1f);

    [Header("Helping incapacitated allies")]
    [SerializeField, Min(0f)] private float allyReactionDuration = 1f;
    [SerializeField, Min(0.1f)] private float allyWakeDuration = 1.2f;
    [SerializeField, Min(0.1f)] private float allyHelpDistance = 0.9f;
    [SerializeField, Min(0.1f)] private float allyRescueTimeout = 20f;
    private StealthEnemyAI rescueTarget;
    private StealthEnemyAI rescuedBy;
    private float allyReactionRemaining;
    private float allyWakeRemaining;
    private float allyRescueRemaining;
    private float nextAllyNoticeTime;
    private readonly List<RaycastHit2D> takedownHits = new List<RaycastHit2D>();

    private Vector2 soundPosition;
    private float soundLookRemaining;
    private bool soundReached;
    private FrogWander taskFrog;
    private Vector2 frogLastSeenPosition;
    private float frogShockRemaining;
    private float frogTaskRemaining;
    private Vector2 frogReturnPosition;
    private Vector2 frogStandPosition;
    private Bounds frogReturnAreaBounds;
    private FrogWanderArea frogReturnArea;
    private bool frogReturnPlanned;
    private float nextFrogPlanTime;
    private Vector2 frogPickupLocation;
    private float frogRecheckRemaining;
    private bool frogInterruptedPursuit;
    private bool frogWasPursuing;
    private GameObject reactionObject;
    private SpriteRenderer reactionRenderer;
    private AnimationClip activeReaction;
    private float reactionElapsed;
    private PlayableGraph reactionGraph;
    private AnimationClipPlayable reactionPlayable;
    private readonly List<Collider2D> placementHits = new List<Collider2D>();
    private readonly List<RaycastHit2D> dropRayHits = new List<RaycastHit2D>();
    private float incapacitatedRemaining;
    private RigidbodyConstraints2D constraintsBeforeIncapacitation;
    private bool animatorWasEnabled;
    private bool playingPassedOutAnimation;
    private static readonly int PassedOutState = Animator.StringToHash("Base Layer.EnemyPassedOut");
    private static readonly int AwakeIdleState = Animator.StringToHash("Base Layer.Idle");
    private SpriteRenderer bodySprite;
    private Color colorBeforeIncapacitation;

    public FrogRetrievalPhase FrogPhase { get; private set; }
    public FrogWander FrogTarget => taskFrog;
    public Vector2 SoundInvestigationPosition => soundPosition;
    public bool ReachedSound => CurrentState == State.InvestigatingSound && soundReached;
    public float IncapacitationTimeRemaining => incapacitatedRemaining;
    private float FrogPickupSpeed => CurrentState == State.AggroRetrievingFrog ? aggroFrogPickupSpeed : frogChaseSpeed;
    private float FrogReturnSpeed => CurrentState == State.AggroRetrievingFrog ? aggroFrogReturnSpeed : frogCarrySpeed;

    internal static bool NotifyNearbySound(Scene scene, Vector2 position)
    {
        bool heard = false;
        foreach (var enemy in ActiveEnemies)
        {
            if (enemy == null || enemy.gameObject.scene != scene || enemy.soundHearingRadius <= 0f)
                continue;
            float radius = enemy.soundHearingRadius;
            if (((Vector2)enemy.transform.position - position).sqrMagnitude <= radius * radius)
                heard |= enemy.HearSound(position);
        }
        return heard;
    }

    /// <summary>Starts investigating a sound that has already been deemed audible.</summary>
    public bool HearSound(Vector2 position)
    {
        if (!isActiveAndEnabled || !Finite(position.x) || !Finite(position.y))
            return false;
        InitializeRoutine();
        if (CurrentState == State.Incapacitated || CurrentState == State.Chasing || CurrentState == State.Suspicious ||
            CurrentState == State.InvestigatingBush ||
            IsRetrievingFrog || IsDiving)
            return false;
        ReleaseRescueTask();
        ReleaseFrogTask();
        // Keep following the current route while consecutive footsteps update the destination.
        if (CurrentState != State.InvestigatingSound)
            ClearRoute();
        CurrentState = State.InvestigatingSound;
        soundPosition = position;
        soundReached = false;
        soundLookRemaining = soundLookDuration;
        investigationRemaining = investigationTimeout;
        scanTurnRemaining = scanTurnInterval;
        if (Suspicion == 0f)
            trackedPlayer = null;
        alertRemaining = alertCooldown;
        return true;
    }

    private Vector2 InvestigateHeardSound(float deltaTime)
    {
        if (!soundReached)
        {
            if (Vector2.Distance(body.position, soundPosition) <= arrivalDistance + ArrivalTolerance)
            {
                soundReached = true;
                ClearRoute();
                return Vector2.zero;
            }
            investigationRemaining -= deltaTime;
            if (investigationRemaining <= 0f)
            {
                ResumeRoutine();
                return Vector2.zero;
            }
            return MoveToward(soundPosition, searchSpeed, arrivalDistance);
        }
        soundLookRemaining -= deltaTime;
        Scan(deltaTime);
        if (soundLookRemaining <= 0f)
            ResumeRoutine();
        return Vector2.zero;
    }

    public void Incapacitate() => Incapacitate(incapacitationDuration);

    /// <summary>Interrupts any activity. Repeated hits extend, rather than shorten, the down time.</summary>
    public void Incapacitate(float seconds)
    {
        if (!Finite(seconds) || seconds <= 0f)
            throw new System.ArgumentOutOfRangeException(nameof(seconds));
        if (!isActiveAndEnabled)
            return;
        witnessedBushes.Clear();
        pendingBushEntries.Clear();
        investigatedBush = null;
        ClearTeamAlert();
        InitializeRoutine();
        if (CurrentState == State.Incapacitated)
        {
            incapacitatedRemaining = Mathf.Max(incapacitatedRemaining, seconds);
            return;
        }
        ReleaseRescueTask();
        ReleaseFrogTask();
        ClearRoute();
        if (IsDiving)
            EndDiveAnimation();
        CurrentState = State.Incapacitated;
        HideReaction();
        incapacitatedRemaining = seconds;
        Suspicion = 0f;
        trackedPlayer = null;
        alertRemaining = 0f;
        searchPoints.Clear();
        searchTimerStarted = false;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        constraintsBeforeIncapacitation = body.constraints;
        body.constraints = RigidbodyConstraints2D.FreezeAll;
        UpdateAnimator(Vector2.zero);
        animatorWasEnabled = animator.enabled;
        playingPassedOutAnimation = animator.runtimeAnimatorController != null && animator.HasState(0, PassedOutState);
        if (playingPassedOutAnimation)
        {
            animator.enabled = true;
            animator.Play(PassedOutState, 0, 0f);
            animator.Update(0f);
        }
        else
            animator.enabled = false;
        bodySprite = GetComponent<SpriteRenderer>();
        if (bodySprite != null)
        {
            colorBeforeIncapacitation = bodySprite.color;
            if (!playingPassedOutAnimation)
                bodySprite.color *= incapacitatedTint;
        }
        PlayImpactSquash();
    }

    private void UpdateIncapacitation(float deltaTime)
    {
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        incapacitatedRemaining = Mathf.Max(0f, incapacitatedRemaining - deltaTime);
        if (incapacitatedRemaining > 0f)
            return;
        RestoreAfterIncapacitation();
        // Recovery searches the guard's surroundings, without inventing a new player sighting.
        BeginSearchAt(body.position, Vector2.zero, recoverySearchDuration, recoverySearchRadius);
    }

    private void RestoreAfterIncapacitation()
    {
        StopImpactSquash();
        incapacitatedRemaining = 0f;
        body.constraints = constraintsBeforeIncapacitation;
        if (playingPassedOutAnimation && animator.runtimeAnimatorController != null && animator.HasState(0, AwakeIdleState))
        {
            animator.enabled = true;
            animator.Play(AwakeIdleState, 0, 0f);
            animator.Update(0f);
        }
        playingPassedOutAnimation = false;
        animator.enabled = animatorWasEnabled;
        if (bodySprite != null)
            bodySprite.color = colorBeforeIncapacitation;
    }

    internal void BeginWitnessingBushEntry(Transform player, BushHideout bush)
    {
        if (player == null) return;
        pendingBushEntries.Remove(player);
        if (!isActiveAndEnabled || CurrentState == State.Incapacitated || !IsPursuing || bush == null ||
            trackedPlayer == null || (trackedPlayer != player && !trackedPlayer.IsChildOf(player)) ||
            player.gameObject.scene != gameObject.scene)
            return;
        // Keep observing the hop even if its first frame is briefly occluded or
        // the guard is still turning. Actual clear sight is required to confirm it.
        pendingBushEntries[player] = new BushWitness
        {
            Player = player, Bush = bush, Position = bush.InvestigationPosition,
            EntryPosition = player.position, SampledAt = Time.time, SeenAt = Time.time,
            Confirmed = bushEntryConfirmationTime <= 0f && HasClearBushEntryView(player, bush, player.position)
        };
    }

    private bool HasClearBushEntryView(Transform player, BushHideout bush, Vector2 entryPosition)
    {
        if (!isActiveAndEnabled || CurrentState == State.Incapacitated || player == null || bush == null ||
            trackedPlayer == null || (trackedPlayer != player && !trackedPlayer.IsChildOf(player)))
            return false;
        // Match actual alerted forward vision, without the inferred 360-degree
        // pursuit view. Judge the ground entrance, not the sprite's raised hop arc.
        Vector2 delta = bush.InvestigationPosition - EyePosition;
        float range = bushEntryWitnessRange > 0f
            ? Mathf.Min(EffectiveVisionRange, bushEntryWitnessRange) : EffectiveVisionRange;
        Vector2 look = facing == Vector2.zero ? DirectionVector(guardDirection) : facing;
        float angle = bushEntryWitnessAngle > 0f
            ? Mathf.Min(EffectiveVisionAngle, bushEntryWitnessAngle) : EffectiveVisionAngle;
        if (delta.sqrMagnitude > range * range || (entryPosition - EyePosition).sqrMagnitude > range * range ||
            (delta.sqrMagnitude > 0.001f && Vector2.Dot(look, delta.normalized) < Mathf.Cos(angle * 0.5f * Mathf.Deg2Rad)))
            return false;
        // The bush can hide its own interior; walls or cover across the entrance
        // still prevent the guard from identifying where the player went.
        return CarryPlacement.CanReach(EyePosition, entryPosition, visionBlockingLayers) &&
            bush.CanBeInvestigatedFrom(EyePosition, visionBlockingLayers);
    }

    internal void WitnessBushEntry(Transform player, BushHideout bush)
    {
        if (player == null || !pendingBushEntries.TryGetValue(player, out var observation) || observation.Bush != bush)
            return;
        float elapsed = Mathf.Max(0f, Time.time - observation.SampledAt);
        observation.SampledAt = Time.time;
        if (HasClearBushEntryView(player, bush, observation.EntryPosition))
        {
            observation.VisibleDuration += elapsed;
            observation.SeenAt = Time.time;
            observation.Confirmed |= observation.VisibleDuration >= bushEntryConfirmationTime;
        }
        else
            observation.VisibleDuration = 0f;
        pendingBushEntries[player] = observation;
    }

    internal void PlayerHiddenInBush(Transform player, BushHideout bush)
    {
        if (player == null || !pendingBushEntries.TryGetValue(player, out var observation)) return;
        pendingBushEntries.Remove(player);
        if (observation.Bush != bush || !observation.Confirmed)
            return;
        witnessedBushes[player] = observation;
        if (IsDiving || IsRetrievingFrog) return;
        TryBeginWitnessedBushInvestigation();
    }

    private bool TryGetBushWitness(Transform player, out BushWitness witness)
    {
        if (player != null)
        {
            var input = player.GetComponentInParent<UnityEngine.InputSystem.PlayerInput>();
            if (input != null) player = input.transform;
            if (witnessedBushes.TryGetValue(player, out witness)) return true;
        }
        witness = default;
        return false;
    }

    private static bool IsWitnessedPlayerHidden(BushWitness witness) =>
        witness.Player != null && witness.Bush != null && witness.Bush.isActiveAndEnabled &&
        BushHideout.IsHidden(witness.Player) &&
        BushHideout.Current(witness.Player.GetComponent<UnityEngine.InputSystem.PlayerInput>()) == witness.Bush;

    private bool TryBeginWitnessedBushInvestigation()
    {
        if (TryGetBushWitness(trackedPlayer, out var current) && IsWitnessedPlayerHidden(current))
        {
            BeginBushInvestigation(current);
            return true;
        }
        // Keep the current pursuit instead of switching to a different hidden player.
        if (CurrentState == State.Chasing || HasWitnessedBushExit(trackedPlayer)) return false;
        foreach (var witness in witnessedBushes.Values)
            if (IsWitnessedPlayerHidden(witness))
            {
                BeginBushInvestigation(witness);
                return true;
            }
        return false;
    }

    private void BeginBushInvestigation(BushWitness witness)
    {
        InitializeRoutine();
        ReleaseRescueTask();
        ClearTeamAlert();
        ClearRoute();
        investigatedBush = witness.Bush;
        bushForceOutRemaining = bushForceOutDelay;
        bushReachedStandPoint = false;
        trackedPlayer = witness.Player;
        // This is the witnessed hiding place, never the hidden player's transform.
        lastKnownPosition = witness.Position;
        lastKnownMovementDirection = Vector2.zero;
        lastSeenTime = witness.SeenAt;
        CurrentState = State.InvestigatingBush;
        Suspicion = 1f;
        unseenTime = 0f;
        alertRemaining = alertCooldown;
        searchPoints.Clear();
        searchTimerStarted = false;
        FacePoint(witness.Position);
        ShowReaction(questionReaction);
    }

    private Vector2 InvestigateBush(float deltaTime)
    {
        if (!TryGetBushWitness(trackedPlayer, out var witness) || !IsWitnessedPlayerHidden(witness))
        {
            investigatedBush = null;
            BeginSearch();
            return Vector2.zero;
        }
        Suspicion = 1f;
        alertRemaining = alertCooldown;
        Vector2 fromBush = body.position - witness.Position;
        Vector2 side = fromBush.sqrMagnitude > 0.001f ? fromBush.normalized : -facing;
        float distance = Mathf.Max(bushInvestigationDistance,
            witness.Bush.GroundRadius + groundCollider.bounds.extents.magnitude + obstaclePadding);
        Vector2 standPoint = witness.Position + side * distance;
        // A grid path can end slightly short of the requested point. Treat its
        // reachable endpoint as arrival instead of waiting there indefinitely.
        bushReachedStandPoint |= fromBush.magnitude <= distance + arrivalDistance + ArrivalTolerance ||
            HasReachedDestination(standPoint, arrivalDistance);
        Vector2 velocity = Vector2.zero;
        if (!bushReachedStandPoint)
        {
            bushForceOutRemaining = bushForceOutDelay;
            velocity = MoveToward(standPoint, searchSpeed, arrivalDistance);
        }
        else
        {
            ClearRoute();
            if (witness.Bush.CanBeInvestigatedFrom(EyePosition, obstacleLayers))
            {
                bushForceOutRemaining = Mathf.Max(0f, bushForceOutRemaining - deltaTime);
                if (bushForceOutRemaining <= 0f)
                {
                    witness.Bush.TryForceOut(witness.Player, body.position);
                    // Retry blocked exits without restarting the squash every tick.
                    bushForceOutRemaining = Mathf.Max(0.25f, bushForceOutDelay);
                }
            }
            else
                bushForceOutRemaining = bushForceOutDelay;
        }
        FacePoint(witness.Position);
        return velocity;
    }

    private bool HasWitnessedBushExit(Transform player) =>
        TryGetBushWitness(player, out var witness) && witness.Bush != null &&
        BushHideout.IsExiting(witness.Player) &&
        BushHideout.Current(witness.Player.GetComponent<UnityEngine.InputSystem.PlayerInput>()) == witness.Bush;

    internal void PlayerExitingBush(Transform player, BushHideout bush)
    {
        if (player != null) pendingBushEntries.Remove(player);
        if (!isActiveAndEnabled || CurrentState == State.Incapacitated ||
            !TryGetBushWitness(player, out var witness) || witness.Bush != bush)
            return;
        // Keep the witness through the hop, then discard it when the player lands.
        if (BushHideout.Current(player.GetComponent<UnityEngine.InputSystem.PlayerInput>()) != bush)
            witnessedBushes.Remove(player);
        if (trackedPlayer == null || (trackedPlayer != player && !trackedPlayer.IsChildOf(player)))
        {
            lastKnownPosition = witness.Position;
            lastKnownMovementDirection = Vector2.zero;
            lastSeenTime = witness.SeenAt;
        }
        trackedPlayer = player;
        Suspicion = 1f;
        unseenTime = 0f;
        alertRemaining = alertCooldown;
        investigatedBush = null;
        if (IsRetrievingFrog)
        {
            frogInterruptedPursuit = frogWasPursuing = true;
            return;
        }
        if (IsDiving) return;
        bool alreadyChasing = CurrentState == State.Chasing;
        ReleaseRescueTask();
        ClearTeamAlert();
        ClearRoute();
        CurrentState = State.Chasing;
        if (!alreadyChasing)
        {
            pursuitElapsed = 0f;
            nextChaseAlertTime = 0f;
            ShowPlayerDetected();
        }
    }

    private void TryNoticeEscapedFrog()
    {
        if (!retrieveEscapedFrogs)
            return;
        FrogWander closest = null;
        float closestDistance = float.PositiveInfinity;
        bool wasPursuing = IsPursuing;
        bool interruptedPursuit = wasPursuing ||
            (CurrentState == State.Searching && trackedPlayer != null && lastSeenTime >= 0f);
        bool closestIsUrgent = false;
        foreach (var frog in FrogWander.ActiveFrogs)
        {
            if (frog == null || !frog.IsOutsideAssignedHabitat ||
                (frog.Carry.ReservationOwner != null && frog.Carry.ReservationOwner != this))
                continue;
            float distance = ((Vector2)frog.transform.position - body.position).sqrMagnitude;
            bool urgent = interruptedPursuit && frog.Carry.WasRecentlyDroppedBy(trackedPlayer, aggroFrogDropMemory);
            if ((urgent && !closestIsUrgent || urgent == closestIsUrgent && distance < closestDistance) && CanSee(frog.transform))
            {
                closest = frog;
                closestDistance = distance;
                closestIsUrgent = urgent;
            }
        }
        if (closest == null || !closest.Carry.TryReserve(this))
            return;
        ReleaseRescueTask();
        ClearTeamAlert();
        frogInterruptedPursuit = interruptedPursuit;
        frogWasPursuing = wasPursuing;
        if (!interruptedPursuit)
        {
            Suspicion = 0f;
            trackedPlayer = null;
            unseenTime = 0f;
        }
        taskFrog = closest;
        frogLastSeenPosition = closest.transform.position;
        frogShockRemaining = frogShockDuration;
        frogTaskRemaining = frogTaskTimeout;
        FrogPhase = closestIsUrgent ? FrogRetrievalPhase.Pursuing : FrogRetrievalPhase.Shocked;
        CurrentState = closestIsUrgent ? State.AggroRetrievingFrog : State.RetrievingFrog;
        waitingAtWaypoint = false;
        pauseRemaining = 0f;
        ClearRoute();
        FacePoint(frogLastSeenPosition);
        if (closestIsUrgent) ShowReaction(shockedReaction);
        else ShowFrogSurprise();
    }

    private void UpdateFrogPursuitMemory(float deltaTime)
    {
        if (frogInterruptedPursuit)
        {
            alertRemaining = Mathf.Max(alertRemaining, alertCooldown);
            if (CanSee(trackedPlayer))
            {
                ObservePlayer(trackedPlayer);
                Suspicion = 1f;
                unseenTime = 0f;
                return;
            }
            if (HasWitnessedBushExit(trackedPlayer))
            {
                Suspicion = 1f;
                unseenTime = 0f;
                return;
            }
            unseenTime += deltaTime;
        }
        // Retain the player's identity and last observed evidence while occupied.
        // A hidden player's current position is never sampled.
        DecaySuspicion(deltaTime);
    }

    private Vector2 RetrieveFrog(float deltaTime)
    {
        frogTaskRemaining -= deltaTime;
        if (FrogPhase == FrogRetrievalPhase.ReturningToPickup || FrogPhase == FrogRetrievalPhase.CheckingPickup)
        {
            if (frogTaskRemaining <= 0f)
                return FinishFrogTask();
            if (FrogPhase == FrogRetrievalPhase.ReturningToPickup)
            {
                if (Vector2.Distance(body.position, frogPickupLocation) > arrivalDistance + ArrivalTolerance)
                    return MoveToward(frogPickupLocation, patrolSpeed, arrivalDistance);
                FrogPhase = FrogRetrievalPhase.CheckingPickup;
                frogRecheckRemaining = frogRecheckDuration;
                scanTurnRemaining = scanTurnInterval;
                ClearRoute();
                return Vector2.zero;
            }
            Scan(deltaTime);
            TryNoticeEscapedFrog();
            if (FrogPhase != FrogRetrievalPhase.CheckingPickup)
                return Vector2.zero;
            frogRecheckRemaining -= deltaTime;
            return frogRecheckRemaining <= 0f ? FinishFrogTask() : Vector2.zero;
        }
        if (taskFrog == null || !taskFrog.isActiveAndEnabled || taskFrog.WanderArea == null ||
            taskFrog.Carry.ReservationOwner != this || frogTaskRemaining <= 0f)
            return FinishFrogTask();
        if (FrogPhase != FrogRetrievalPhase.Carrying)
        {
            if (!taskFrog.IsOutsideAssignedHabitat)
                return FinishFrogTask();
            bool visible = CanSee(taskFrog.transform);
            if (visible)
                frogLastSeenPosition = taskFrog.transform.position;
            if (FrogPhase == FrogRetrievalPhase.Shocked)
            {
                frogShockRemaining -= deltaTime;
                if (frogShockRemaining <= 0f)
                {
                    FrogPhase = FrogRetrievalPhase.Pursuing;
                    HideFrogSurprise();
                }
                return Vector2.zero;
            }
            float distance = Vector2.Distance(body.position, frogLastSeenPosition);
            if (visible && distance <= frogPickupDistance + ArrivalTolerance)
            {
                EnsureFrogCarryPoint();
                frogPickupLocation = taskFrog.transform.position;
                if (!taskFrog.Carry.TryCarry(frogCarryPoint, this))
                    return FinishFrogTask();
                FrogPhase = FrogRetrievalPhase.Carrying;
                frogTaskRemaining = frogTaskTimeout;
                frogReturnPlanned = false;
                nextFrogPlanTime = 0f;
                ClearRoute();
                return Vector2.zero;
            }
            if (!visible && distance <= arrivalDistance + ArrivalTolerance)
                return FinishFrogTask();
            return MoveToward(frogLastSeenPosition, FrogPickupSpeed,
                visible ? frogPickupDistance : arrivalDistance);
        }

        if (!taskFrog.Carry.IsHeld)
            return FinishFrogTask();
        if (frogReturnArea != taskFrog.WanderArea || frogReturnAreaBounds != taskFrog.WanderArea.Bounds)
            frogReturnPlanned = false;
        if (!frogReturnPlanned)
        {
            if (Time.time < nextFrogPlanTime)
                return Vector2.zero;
            nextFrogPlanTime = Time.time + 0.5f;
            frogReturnPlanned = TryPlanFrogReturn();
            if (!frogReturnPlanned)
                return Vector2.zero;
        }
        if (Vector2.Distance(body.position, frogStandPosition) <= arrivalDistance + ArrivalTolerance)
        {
            if (CanPlaceFrog(frogReturnPosition, body.position))
            {
                if (!taskFrog.Carry.PutDown(frogReturnPosition, this))
                    return FinishFrogTask();
                taskFrog = null;
                frogReturnArea = null;
                frogReturnPlanned = false;
                if (frogInterruptedPursuit)
                    return FinishFrogTask();
                FrogPhase = FrogRetrievalPhase.ReturningToPickup;
                frogTaskRemaining = frogTaskTimeout;
                ClearRoute();
                return Vector2.zero;
            }
            frogReturnPlanned = false;
            ClearRoute();
            return Vector2.zero;
        }
        return MoveToward(frogStandPosition, FrogReturnSpeed, arrivalDistance);
    }

    private bool TryPlanFrogReturn()
    {
        var astar = AstarPath.active;
        var item = taskFrog.Carry;
        Vector2 offset = item.GroundColliderOffset;
        if (astar == null || astar.isScanning || !taskFrog.WanderArea.TryGetPlacementBounds(
            item.GroundExtents + new Vector2(Mathf.Abs(offset.x), Mathf.Abs(offset.y)),
            obstaclePadding, out Bounds interior))
            return false;
        var constraint = NavigationConstraint(astar);
        var start = astar.GetNearest(body.position, constraint).node;
        if (start == null)
            return false;
        Vector2[] directions = { Vector2.down, Vector2.right, Vector2.up, Vector2.left };
        Vector2 nearestInterior = interior.ClosestPoint(new Vector3(body.position.x, body.position.y, interior.center.z));
        // Leave a little room for grid snapping while keeping the whole frog inside.
        var candidates = new List<Vector2>(40)
        {
            Vector2.MoveTowards(nearestInterior, interior.center, 0.2f)
        };
        for (int attempt = 1; attempt < 40; attempt++)
            candidates.Add(new Vector2(Random.Range(interior.min.x, interior.max.x), Random.Range(interior.min.y, interior.max.y)));
        candidates.Sort((a, b) => (a - body.position).sqrMagnitude.CompareTo((b - body.position).sqrMagnitude));
        foreach (Vector2 sample in candidates)
        {
            var dropNode = astar.GetNearest(sample, constraint).node;
            if (dropNode == null || !dropNode.Walkable || !PathUtilities.IsPathPossible(start, dropNode))
                continue;
            Vector2 drop = (Vector3)dropNode.position;
            if (!interior.Contains(new Vector3(drop.x, drop.y, interior.center.z)))
                continue;
            System.Array.Sort(directions, (a, b) =>
                (drop + a * (frogPickupDistance + 0.15f) - body.position).sqrMagnitude.CompareTo(
                    (drop + b * (frogPickupDistance + 0.15f) - body.position).sqrMagnitude));
            foreach (var direction in directions)
            {
                var standNode = astar.GetNearest(drop + direction * (frogPickupDistance + 0.15f), constraint).node;
                if (standNode == null || !standNode.Walkable || !PathUtilities.IsPathPossible(start, standNode))
                    continue;
                Vector2 stand = (Vector3)standNode.position;
                if (Vector2.Distance(stand, drop) > frogPickupDistance + 0.5f || !CanPlaceFrog(drop, stand))
                    continue;
                frogReturnPosition = drop;
                frogStandPosition = stand;
                frogReturnArea = taskFrog.WanderArea;
                frogReturnAreaBounds = frogReturnArea.Bounds;
                ClearRoute();
                return true;
            }
        }
        return false;
    }

    private bool CanPlaceFrog(Vector2 position, Vector2 guardPosition)
    {
        var item = taskFrog.Carry;
        Vector2 frogCenter = position + item.GroundColliderOffset;
        Vector2 frogExtents = item.GroundExtents + Vector2.one * obstaclePadding;
        Vector2 guardOffset = (Vector2)groundCollider.bounds.center - body.position;
        Vector2 separation = frogCenter - (guardPosition + guardOffset);
        Vector2 combined = frogExtents + (Vector2)groundCollider.bounds.extents;
        if ((Mathf.Abs(separation.x) < combined.x && Mathf.Abs(separation.y) < combined.y) ||
            CarryPlacement.LandingIsReserved(item, frogCenter, frogExtents))
            return false;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(obstacleLayers);
        filter.useTriggers = false;
        Physics2D.OverlapBox(frogCenter, frogExtents * 2f, 0f, filter, placementHits);
        foreach (var hit in placementHits)
            if (!FrogCollisionRules.IsCharacter(hit) && hit.transform != taskFrog.transform && !hit.transform.IsChildOf(taskFrog.transform))
                return false;
        return true;
    }

    private Vector2 FinishFrogTask()
    {
        bool resumePursuit = frogInterruptedPursuit;
        bool playerVisible = resumePursuit && CanSee(trackedPlayer);
        bool witnessedExit = resumePursuit && HasWitnessedBushExit(trackedPlayer);
        ReleaseFrogTask();
        if (resumePursuit)
        {
            alertRemaining = alertCooldown;
            pursuitElapsed = 0f;
            nextChaseAlertTime = 0f;
            unseenTime = 0f;
            ClearRoute();
            if (!playerVisible && !witnessedExit && TryBeginWitnessedBushInvestigation())
                return Vector2.zero;
            if (playerVisible || witnessedExit)
            {
                CurrentState = State.Chasing;
                if (playerVisible) ObservePlayer(trackedPlayer);
                Suspicion = 1f;
            }
            else
                BeginSearch();
        }
        else
            ResumeRoutine();
        return Vector2.zero;
    }

    private void ReleaseFrogTask()
    {
        if (taskFrog != null)
        {
            if (taskFrog.Carry.IsHeld && taskFrog.Carry.ReservationOwner == this)
            {
                Vector2 drop = body.position;
                for (int i = 0; i < 32; i++)
                {
                    float angle = i * 45f * Mathf.Deg2Rad;
                    Vector2 candidate = body.position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (frogPickupDistance + 0.2f + i / 8 * 0.25f);
                    if (!CanPlaceFrog(candidate, body.position) || !ClearDropLine(candidate))
                        continue;
                    drop = candidate;
                    break;
                }
                taskFrog.Carry.PutDown(drop, this, false);
            }
            taskFrog.Carry.ReleaseReservation(this);
        }
        taskFrog = null;
        frogReturnArea = null;
        frogReturnPlanned = false;
        FrogPhase = FrogRetrievalPhase.None;
        frogInterruptedPursuit = false;
        frogWasPursuing = false;
        HideFrogSurprise();
    }

    private bool ClearDropLine(Vector2 destination)
    {
        Vector2 delta = destination - body.position;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(obstacleLayers);
        filter.useTriggers = false;
        Physics2D.Raycast(body.position, delta.normalized, filter, dropRayHits, delta.magnitude);
        foreach (var hit in dropRayHits)
            if (!FrogCollisionRules.IsCharacter(hit.collider) && hit.transform != taskFrog.transform && !hit.transform.IsChildOf(taskFrog.transform))
                return false;
        return true;
    }

    private void EnsureFrogCarryPoint()
    {
        if (frogCarryPoint == null)
            frogCarryPoint = transform.Find("anchorPoint");
        if (frogCarryPoint != null)
            return;
        frogCarryPoint = new GameObject("Frog Carry Point").transform;
        frogCarryPoint.SetParent(transform, false);
        frogCarryPoint.localPosition = frogCarryOffset;
    }

    private void FacePoint(Vector2 point)
    {
        Vector2 delta = point - body.position;
        if (delta.sqrMagnitude < 0.0001f)
            return;
        facing = Mathf.Abs(delta.x) > Mathf.Abs(delta.y)
            ? new Vector2(Mathf.Sign(delta.x), 0f) : new Vector2(0f, Mathf.Sign(delta.y));
    }

    private void ShowFrogSurprise()
    {
        ShowReaction(questionReaction);
    }

    private void HideFrogSurprise()
    {
        if (activeReaction == questionReaction)
            HideReaction();
    }

    private void ShowReaction(AnimationClip clip)
    {
        if (clip == null)
            return;
        if (reactionObject == null)
        {
            EnsureFrogCarryPoint();
            reactionObject = new GameObject("Reaction");
            reactionObject.transform.SetParent(frogCarryPoint, false);
            var renderer = reactionObject.AddComponent<SpriteRenderer>();
            reactionRenderer = renderer;
            bodySprite = GetComponent<SpriteRenderer>();
            if (bodySprite != null)
            {
                renderer.sortingLayerID = bodySprite.sortingLayerID;
                renderer.sortingOrder = bodySprite.sortingOrder + 12;
            }
            var reactionAnimator = reactionObject.AddComponent<Animator>();
            reactionAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        if (reactionGraph.IsValid())
            reactionGraph.Destroy();
        activeReaction = clip;
        reactionElapsed = 0f;
        reactionObject.SetActive(true);
        // A separate Animator plays sprite curves without touching locomotion.
        reactionGraph = PlayableGraph.Create("Enemy Reaction");
        reactionGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        reactionPlayable = AnimationClipPlayable.Create(reactionGraph, clip);
        var output = AnimationPlayableOutput.Create(reactionGraph, "Sprite", reactionObject.GetComponent<Animator>());
        output.SetSourcePlayable(reactionPlayable);
        reactionGraph.Play();
        reactionGraph.Evaluate(0f);
        reactionRenderer.flipX = facing.x < 0f;
        if (clip == questionReaction)
            reactionAudio.PlayNearby(gameplaySounds?.Curious, 0.16f, body.position);
    }

    private void UpdateReaction(float deltaTime)
    {
        if (activeReaction == null)
            return;
        reactionElapsed += deltaTime;
        if (reactionElapsed >= activeReaction.length)
        {
            HideReaction();
            return;
        }
        reactionPlayable.SetTime(reactionElapsed);
        reactionGraph.Evaluate(0f);
        reactionRenderer.flipX = facing.x < 0f;
    }

    private void PositionReaction()
    {
        Vector3 position = detectionBarOffset;
        if (detectionBarRoot != null && detectionBarRoot.gameObject.activeSelf)
            // Use the settled height so the popup doesn't bounce the reaction.
            position.y += detectionBarTrack.transform.localScale.y * 0.5f;
        else if (bodySprite != null && bodySprite.sprite != null)
        {
            var body = bodySprite.sprite;
            position.y = (body.rect.height - body.pivot.y) / body.pixelsPerUnit;
        }

        // The reaction frames already include padding below the artwork.
        var sprite = reactionRenderer.sprite;
        if (sprite != null)
            position.y += sprite.pivot.y / sprite.pixelsPerUnit;
        reactionObject.transform.position = transform.TransformPoint(position + reactionOffset);
    }

    private void HideReaction()
    {
        activeReaction = null;
        if (reactionGraph.IsValid())
            reactionGraph.Destroy();
        if (reactionObject != null)
            reactionObject.SetActive(false);
    }

    public bool CanBeTakenDown(Vector2 attackerPosition, Vector2 attackerFacing, float range, float rearAngle,
        Transform attacker = null)
    {
        if (!isActiveAndEnabled || CurrentState == State.Incapacitated || body == null)
            return false;
        // The pursued player cannot dodge behind for a takedown. A different player
        // can still sneak up during pursuit, including dives and recovery.
        // Without an attacker identity, keep the conservative pursuit restriction.
        if (IsPursuing &&
            (attacker == null || trackedPlayer == null || attacker == trackedPlayer ||
             attacker.IsChildOf(trackedPlayer) || trackedPlayer.IsChildOf(attacker)))
            return false;
        Vector2 toAttacker = attackerPosition - body.position;
        if (toAttacker.sqrMagnitude > range * range || toAttacker.sqrMagnitude < 0.0001f)
            return false;
        Vector2 direction = toAttacker.normalized;
        // Position behind the guard matters; the player's animation facing does not.
        if (Vector2.Dot(facing, direction) > -Mathf.Cos(rearAngle * 0.5f * Mathf.Deg2Rad))
            return false;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(obstacleLayers);
        filter.useTriggers = false;
        Physics2D.Raycast(attackerPosition, -direction, filter, takedownHits, toAttacker.magnitude);
        foreach (var hit in takedownHits)
            if (hit.collider.attachedRigidbody != body && !FrogCollisionRules.IsCharacter(hit.collider) &&
                !FrogCollisionRules.IsFrog(hit.collider))
                return false;
        return true;
    }

    private void TryNoticeDownedAlly()
    {
        if (Time.time < nextAllyNoticeTime)
            return;
        StealthEnemyAI closest = null;
        float closestDistance = float.PositiveInfinity;
        foreach (var ally in activeEnemies)
        {
            if (ally == this || ally == null || ally.CurrentState != State.Incapacitated ||
                ally.rescuedBy != null || !CanSee(ally.transform))
                continue;
            float distance = (ally.body.position - body.position).sqrMagnitude;
            if (distance < closestDistance)
            {
                closest = ally;
                closestDistance = distance;
            }
        }
        if (closest == null)
            return;
        ReleaseFrogTask();
        ClearRoute();
        rescueTarget = closest;
        closest.rescuedBy = this;
        CurrentState = State.RescuingAlly;
        alertRemaining = alertCooldown;
        allyReactionRemaining = allyReactionDuration;
        allyWakeRemaining = allyWakeDuration;
        allyRescueRemaining = allyRescueTimeout;
        FacePoint(closest.body.position);
        ShowReaction(questionReaction);
    }

    private Vector2 RescueAlly(float deltaTime)
    {
        allyRescueRemaining -= deltaTime;
        if (rescueTarget == null || !rescueTarget.isActiveAndEnabled ||
            rescueTarget.rescuedBy != this || allyRescueRemaining <= 0f)
        {
            ReleaseRescueTask();
            BeginSearchAt(body.position, facing, recoverySearchDuration, recoverySearchRadius);
            return Vector2.zero;
        }
        if (rescueTarget.CurrentState != State.Incapacitated)
        {
            Vector2 origin = rescueTarget.body.position;
            ReleaseRescueTask();
            BeginSearchAt(origin, facing, recoverySearchDuration, recoverySearchRadius);
            return Vector2.zero;
        }
        FacePoint(rescueTarget.body.position);
        if (allyReactionRemaining > 0f)
        {
            allyReactionRemaining -= deltaTime;
            return Vector2.zero;
        }
        if (Vector2.Distance(body.position, rescueTarget.body.position) > allyHelpDistance + ArrivalTolerance ||
            !CanSee(rescueTarget.transform))
        {
            allyWakeRemaining = allyWakeDuration;
            return MoveToward(rescueTarget.body.position, searchSpeed, allyHelpDistance);
        }
        ClearRoute();
        allyWakeRemaining -= deltaTime;
        if (allyWakeRemaining <= 0f)
        {
            var ally = rescueTarget;
            Vector2 origin = ally.body.position;
            Vector2 direction = (body.position - origin).normalized;
            if (direction == Vector2.zero)
                direction = facing;
            float duration = Mathf.Max(recoverySearchDuration, ally.recoverySearchDuration);
            float radius = Mathf.Max(recoverySearchRadius, ally.recoverySearchRadius);
            ReleaseRescueTask();
            ally.RestoreAfterIncapacitation();
            // Both investigate the same incident, starting on opposite sides of the area.
            ally.BeginSearchAt(origin, -direction, duration, radius);
            BeginSearchAt(origin, direction, duration, radius);
        }
        return Vector2.zero;
    }

    private void ReleaseRescueTask()
    {
        if (rescueTarget == null)
            return;
        if (rescueTarget.rescuedBy == this)
            rescueTarget.rescuedBy = null;
        rescueTarget = null;
        nextAllyNoticeTime = Time.time + 5f;
        if (activeReaction == questionReaction)
            HideReaction();
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
