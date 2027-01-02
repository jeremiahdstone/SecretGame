using System.Collections.Generic;
using Pathfinding;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Four-direction sight, gradual awareness, and guard/patrol/chase behaviour on the XY plane.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(Animator))]
[RequireComponent(typeof(Seeker))]
public partial class StealthEnemyAI : MonoBehaviour
{
    public enum State { Guarding, Patrolling, Chasing, Searching, Returning, InvestigatingSound, RetrievingFrog, Incapacitated, RescuingAlly, Diving, Sliding, RecoveringFromDive, Suspicious, AggroRetrievingFrog, InvestigatingBush }
    public enum Routine { Guarding, Patrolling }
    public enum Direction { Down, Right, Up, Left }

    [Header("Routine")]
    [SerializeField] private Routine routine = Routine.Guarding;
    [SerializeField] private Direction guardDirection = Direction.Down;
    [SerializeField] private Transform[] patrolPoints = new Transform[0];
    [SerializeField, Min(0f)] private float waypointPause = 1f;
    [SerializeField, Min(0.01f)] private float arrivalDistance = 0.1f;

    [Header("Movement")]
    [SerializeField, Min(0f)] private float patrolSpeed = 2f;
    [SerializeField, Min(0f)] private float chaseSpeed = 3.5f;
    [SerializeField, Min(0.01f)] private float chaseStopDistance = 0.8f;
    [SerializeField] private LayerMask obstacleLayers = ~0;
    [SerializeField, Min(0f)] private float obstaclePadding = 0.03f;
    [Tooltip("Extra space to keep around other guards while moving. Solid enemy collision remains enabled at zero.")]
    [SerializeField, Min(0f)] private float enemySeparationDistance = 0.3f;
    [SerializeField, Min(0f)] private float enemyAvoidanceStrength = 1.5f;

    [Header("A* navigation")]
    [SerializeField, Min(0.05f)] private float repathInterval = 0.25f;
    [SerializeField, Min(0.01f)] private float destinationChangeDistance = 0.5f;
    [SerializeField, Min(0.01f)] private float pathWaypointDistance = 0.06f;
    [Tooltip("Allow a goal slightly outside the walkable grid to finish at its nearby valid path endpoint.")]
    [SerializeField, Min(0f)] private float destinationSnapDistance = 0.75f;
    [Tooltip("Seconds without movement before abandoning a blocked search point or skipping a patrol waypoint.")]
    [SerializeField, Min(0.1f)] private float navigationStallTimeout = 2f;
    [Tooltip("Time before retrying an unreachable or physically blocked patrol waypoint. Moving the waypoint clears its cooldown.")]
    [SerializeField, Min(0f)] private float blockedWaypointRetryDelay = 8f;

    [Header("Vision and suspicion")]
    [Tooltip("Optional explicit player. When empty, all joined players can be detected.")]
    [SerializeField] private Transform playerTarget;
    [SerializeField] private Vector2 eyeOffset = new Vector2(0f, 0.15f);
    [SerializeField, Min(0.1f)] private float visionRange = 7f;
    [SerializeField, Range(1f, 179f)] private float visionAngle = 90f;
    [Tooltip("Short peripheral cone in front of the enemy. Zero disables it; the rear stays blind.")]
    [SerializeField, Min(0f)] private float closeVisionRange = 0.8f;
    [SerializeField, Range(1f, 180f)] private float closeVisionAngle = 180f;
    [SerializeField] private LayerMask visionBlockingLayers = ~0;
    [Tooltip("Seconds of uninterrupted sight to detect a player at zero distance.")]
    [SerializeField, Min(0.05f)] private float nearDetectionTime = 0.15f;
    [Tooltip("Seconds of uninterrupted sight to detect a player at maximum range.")]
    [SerializeField, Min(0.05f)] private float farDetectionTime = 1f;
    [Tooltip("Suspicion lost per second when the player is out of sight.")]
    [SerializeField, Min(0.01f)] private float suspicionDecay = 0.5f;

    [Header("Suspicious investigation")]
    [SerializeField, Range(0.05f, 0.95f)] private float suspiciousThreshold = 0.3f;
    [SerializeField, Min(0f)] private float suspiciousPauseDuration = 0.4f;
    [SerializeField, Min(0f)] private float suspiciousMoveSpeed = 1.2f;
    [SerializeField, Min(0.01f)] private float suspiciousStopDistance = 0.8f;
    [SerializeField, Min(0.1f)] private float suspiciousLookDuration = 1.5f;
    [SerializeField, Min(0.1f)] private float suspiciousTravelTimeout = 4f;

    [Header("Alerted perception")]
    [SerializeField, Range(1f, 179f)] private float alertedVisionAngle = 150f;
    [SerializeField, Min(1f)] private float alertedVisionRangeMultiplier = 1.2f;
    [SerializeField, Min(0.05f)] private float alertedDetectionTime = 0.3f;
    [Tooltip("Seconds to keep chasing the last seen position after losing sight. Seeing the player again resets this timer.")]
    [SerializeField, Min(0f)] private float lostSightGracePeriod = 4f;
    [Tooltip("Continue this far along the player's last observed movement after losing sight. Walls still block the prediction.")]
    [SerializeField, Min(0f)] private float pursuitLookAheadDistance = 1.5f;
    [Tooltip("Extra vigilance after returning to the guard post or patrol.")]
    [SerializeField, Min(0f)] private float alertCooldown = 15f;

    [Header("Teamwork")]
    [SerializeField] private bool enableTeamwork = true;
    [SerializeField, Min(0f)] private float teamAlertRange = 5f;
    [Tooltip("Nearby alert calls can be heard from behind, but solid walls block them.")]
    [SerializeField, Min(0f)] private float teamCallRange = 2.5f;
    [SerializeField, Min(0.05f)] private float teamRecognitionTime = 0.2f;
    [SerializeField, Min(0.1f)] private float teamAlertMemory = 5f;
    [SerializeField, Min(0.1f)] private float teamAlertRepeatInterval = 0.5f;
    [SerializeField, Min(0.1f)] private float teamReportRefreshDistance = 0.75f;
    [SerializeField, Min(0.1f)] private float teamInvestigationDuration = 4f;

    [Header("Searching")]
    [Tooltip("Search time starts only after arriving at the last known position.")]
    [SerializeField, Min(0.1f)] private float searchDuration = 12f;
    [SerializeField, Min(0.1f)] private float searchRadius = 3f;
    [SerializeField, Range(0, 8)] private int searchPointCount = 4;
    [SerializeField, Min(0f)] private float searchPointPause = 1f;
    [SerializeField, Min(0.05f)] private float scanTurnInterval = 0.5f;
    [SerializeField, Min(0f)] private float searchSpeed = 2f;
    [Tooltip("Abandon an unreachable last known position after this many seconds; separate from the search timer.")]
    [SerializeField, Min(0.1f)] private float investigationTimeout = 20f;
    [SerializeField, Min(0.1f)] private float searchPointTravelTimeout = 4f;
    [Tooltip("Avoid recently inspected locations when planning another search.")]
    [SerializeField, Min(0f)] private float checkedSearchMemory = 20f;

    private static readonly int FacingX = Animator.StringToHash("FacingX");
    private static readonly int FacingY = Animator.StringToHash("FacingY");
    private static readonly int Moving = Animator.StringToHash("IsMoving");
    private static readonly int AnimationSpeed = Animator.StringToHash("AnimationSpeed");
    private static readonly int HoldingFrog = Animator.StringToHash("IsHoldingFrog");
    private const float ArrivalTolerance = 0.001f;
    private readonly List<RaycastHit2D> sightHits = new List<RaycastHit2D>(16);
    private readonly List<RaycastHit2D> movementHits = new List<RaycastHit2D>(16);
    private readonly List<Vector3> route = new List<Vector3>();
    private readonly List<Vector2> searchPoints = new List<Vector2>();
    private struct BlockedWaypoint { public Vector2 Position; public float RetryAt; }
    private readonly Dictionary<Transform, BlockedWaypoint> blockedWaypoints = new Dictionary<Transform, BlockedWaypoint>();
    private float suspiciousPauseRemaining;
    private float suspiciousLookRemaining;
    private struct SearchCandidate { public Vector2 Position; public float Interest; public float Forward; }
    private struct SearchVisit { public Vector2 Position; public float Time; }
    private readonly List<SearchCandidate> searchCandidates = new List<SearchCandidate>();
    private readonly List<SearchVisit> searchVisits = new List<SearchVisit>();
    private readonly List<RaycastHit2D> searchSightHits = new List<RaycastHit2D>();
    private readonly List<RaycastHit2D> teamAlertHits = new List<RaycastHit2D>();
    private Transform teamReportedPlayer;
    private Vector2 teamReportedPosition;
    private float teamReportedSeenAt = -1f;
    private float teamAlertExpiresAt;
    private bool teamWasSuspicious;
    private bool teamRecognitionActive;
    private float teamRecognitionElapsed;
    private float teamRecognitionStart;
    private float nextChaseAlertTime;
    private Vector2 teamInvestigationPosition;
    private bool teamHasInvestigation;
    private Seeker seeker;
    private Pathfinding.Path pendingPath;
    private Vector2 routeDestination;
    private int routeIndex;
    private float nextRepathTime;
    private bool hasDestination;
    private bool hasRouteEndpoint;
    private Vector2 routeEndpoint;
    private Vector2 routeEndpointDestination;
    private bool monitoringNavigation;
    private Vector2 progressDestination;
    private Vector2 progressPosition;
    private float noProgressTime;
    private bool navigationStalled;
    private float patrolSelectionDeadline;
    private float guardRetryRemaining;
    private bool warnedAboutNavigation;
    private Rigidbody2D body;
    private Collider2D groundCollider;
    private Animator animator;
    private Vector2 guardPosition;
    private Vector2 facing;
    private Vector2 lastKnownPosition;
    private Vector2 lastKnownMovementDirection;
    private float lastSeenTime = -1f;
    private Transform trackedPlayer;
    private int patrolIndex;
    private int patrolSelectionVersion;
    private bool patrolSelectionNeeded;
    private int pendingPatrolCandidates;
    private float nextPatrolSelectionTime;
    private float pauseRemaining;
    private float unseenTime;
    private bool waitingAtWaypoint;
    private float alertRemaining;
    private float searchRemaining;
    private float investigationRemaining;
    private float searchPauseRemaining;
    private float scanTurnRemaining;
    private float pointTravelRemaining;
    private int searchPointIndex;
    private bool searchTimerStarted;
    private bool routineInitialized;
    private Vector2 searchOrigin;
    private Vector2 searchDirection;
    private float currentSearchRadius;

    public State CurrentState { get; private set; }
    public float Suspicion { get; private set; }
    public Vector2 FacingDirection => facing;
    public Transform TrackedPlayer => trackedPlayer;
    public bool IsRetrievingFrog => CurrentState == State.RetrievingFrog || CurrentState == State.AggroRetrievingFrog;
    public bool IsRunning => isActiveAndEnabled && !IsDiving && CurrentState != State.Incapacitated &&
        body != null && body.linearVelocity.sqrMagnitude > 0.0001f && LocomotionSpeed > patrolSpeed + 0.001f;
    [Header("Run particles")]
    [SerializeField] private ParticleSystem runParticlePrefab;
    [SerializeField] private Transform runParticleFeet;
    private CharacterRunParticles runParticles;
    public bool HasInterruptedPursuit => IsRetrievingFrog && frogInterruptedPursuit;
    public bool IsPursuing => CurrentState == State.Chasing || CurrentState == State.InvestigatingBush || IsDiving ||
        (HasInterruptedPursuit && frogWasPursuing);
    public bool IsAlerted => IsPursuing || CurrentState == State.Searching || CurrentState == State.InvestigatingSound ||
        CurrentState == State.Returning || CurrentState == State.RescuingAlly || alertRemaining > 0f;
    public float EffectiveVisionAngle => IsAlerted ? Mathf.Max(visionAngle, alertedVisionAngle) : visionAngle;
    public float EffectiveVisionRange => visionRange * (IsAlerted ? alertedVisionRangeMultiplier : 1f);
    public float LostSightGraceRemaining => CurrentState == State.Chasing
        ? Mathf.Max(0f, lostSightGracePeriod - unseenTime) : 0f;
    public Vector2 LastKnownPlayerPosition => lastKnownPosition;
    public Vector2 LastKnownMovementDirection => lastKnownMovementDirection;
    public float LastSeenTime => lastSeenTime;
    public bool SearchTimerStarted => searchTimerStarted;
    public float SearchTimeRemaining => CurrentState == State.Searching ? searchRemaining : 0f;
    public float AlertTimeRemaining => alertRemaining;
    public bool HasTeamAlert => teamReportedPlayer != null && Time.time < teamAlertExpiresAt;
    public Transform TeamReportedPlayer => HasTeamAlert ? teamReportedPlayer : null;
    public Vector2 TeamReportedPosition => teamReportedPosition;
    internal float NavigationPadding => obstaclePadding;
    public IReadOnlyList<Vector2> SearchDestinations => searchPoints;
    public Vector2 SearchOrigin => searchOrigin;
    public Transform PlayerTarget { get => playerTarget; set => playerTarget = value; }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        groundCollider = GetComponent<Collider2D>();
        animator = GetComponent<Animator>();
        runParticles = new CharacterRunParticles(transform, GetComponent<SpriteRenderer>(), runParticlePrefab, runParticleFeet);
        footsteps = new CharacterFootsteps(transform, runParticleFeet, footstepSounds);
        reactionAudio = new NearbyAudio(transform, gameplaySounds != null ? gameplaySounds.Output : null);
        // RequireComponent also covers new enemies; this migrates existing scene instances.
        seeker = GetComponent<Seeker>();
        if (seeker == null)
            seeker = gameObject.AddComponent<Seeker>();
        // AI owns translation; dynamic player bodies must not shove the enemy off its route.
        // MoveToward's collider sweep still stops movement against the obstacle layers.
        body.bodyType = RigidbodyType2D.Kinematic;
        body.useFullKinematicContacts = true;
        body.gravityScale = 0f;
        body.constraints |= RigidbodyConstraints2D.FreezeRotation;
        facing = DirectionVector(guardDirection);
        FrogCollisionRules.RegisterCharacter(this);
    }

    private static readonly List<StealthEnemyAI> activeEnemies = new List<StealthEnemyAI>();
    public static IReadOnlyList<StealthEnemyAI> ActiveEnemies => activeEnemies;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetEnemyRegistry() => activeEnemies.Clear();

    private void OnEnable()
    {
        StealthNavigationClearance.RegisterCallbacks();
        if (Application.isPlaying)
            StealthNavigationClearance.QueueRefresh(AstarPath.active);
        if (!activeEnemies.Contains(this))
            activeEnemies.Add(this);
        FrogCollisionRules.RegisterCharacter(this);
    }
    private void OnDestroy()
    {
        if (detectionBarSprite != null)
            Destroy(detectionBarSprite);
        activeEnemies.Remove(this);
        FrogCollisionRules.UnregisterCharacter(this);
    }

    private void Start()
    {
        InitializeRoutine();
    }

    internal void SetPatrol(Transform[] points, float pause)
    {
        patrolPoints = points;
        waypointPause = pause;
        routine = Routine.Patrolling;
    }

    internal void SetGuard(Vector2 direction)
    {
        routine = Routine.Guarding;
        patrolPoints = System.Array.Empty<Transform>();
        guardDirection = Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
            ? (direction.x > 0f ? Direction.Right : Direction.Left)
            : (direction.y > 0f ? Direction.Up : Direction.Down);
        facing = DirectionVector(guardDirection);
        guardPosition = body.position;
        if (routineInitialized) ResumeRoutine();
        UpdateAnimator(Vector2.zero);
    }

    private void InitializeRoutine()
    {
        if (routineInitialized)
            return;
        routineInitialized = true;
        guardPosition = body.position;
        ResumeRoutine();
        UpdateAnimator(Vector2.zero);
    }

    private void FixedUpdate()
    {
        if (GameSession.BlocksRoundGameplay)
        {
            body.linearVelocity = Vector2.zero;
            UpdateAnimator(Vector2.zero);
            return;
        }
        float deltaTime = Time.fixedDeltaTime;
        suspicionGainRate = 0f;
        // Detection later in this tick cannot immediately count as an established pursuit.
        pursuitElapsed = CurrentState == State.Chasing ? pursuitElapsed + deltaTime : 0f;
        if (CurrentState == State.Incapacitated)
        {
            UpdateIncapacitation(deltaTime);
            return;
        }
        alertRemaining = Mathf.Max(0f, alertRemaining - deltaTime);
        diveCooldownRemaining = Mathf.Max(0f, diveCooldownRemaining - deltaTime);
        if (IsDiving)
        {
            UpdateDive(deltaTime);
            UpdateReaction(deltaTime);
            return;
        }
        // A visible loose frog outranks players, sounds, and ally rescue. A committed
        // dive finishes first so dropped frogs give both sides time to recover.
        if (!IsRetrievingFrog || FrogPhase == FrogRetrievalPhase.ReturningToPickup ||
            FrogPhase == FrogRetrievalPhase.CheckingPickup)
            TryNoticeEscapedFrog();
        if (IsRetrievingFrog)
        {
            UpdateFrogPursuitMemory(deltaTime);
            Vector2 frogVelocity = RetrieveFrog(deltaTime);
            body.linearVelocity = frogVelocity;
            UpdateAnimator(frogVelocity);
            UpdateReaction(deltaTime);
            return;
        }
        if (CurrentState == State.InvestigatingBush || TryBeginWitnessedBushInvestigation())
        {
            Vector2 bushVelocity = InvestigateBush(deltaTime);
            body.linearVelocity = bushVelocity;
            UpdateAnimator(bushVelocity);
            UpdateReaction(deltaTime);
            return;
        }
        if (CurrentState == State.Chasing)
        {
            if (CanSee(trackedPlayer))
            {
                Suspicion = 1f;
                ObservePlayer(trackedPlayer);
                unseenTime = 0f;
            }
            else if (HasWitnessedBushExit(trackedPlayer))
            {
                // The witnessed player is emerging through the bush's collider.
                // Keep full recognition until the hop clears it, without sampling
                // a position that is still occluded by the bush or another wall.
                Suspicion = 1f;
                unseenTime = 0f;
            }
            else
            {
                DecaySuspicion(deltaTime);
                unseenTime += deltaTime;
                if (unseenTime >= lostSightGracePeriod)
                    BeginSearch();
            }
        }
        else
        {
            UpdateSuspicion(deltaTime);
        }

        UpdateChaseAlerts();

        if (CurrentState != State.Chasing && CurrentState != State.Suspicious && CurrentState != State.RescuingAlly && Suspicion == 0f)
            TryNoticeDownedAlly();

        Vector2 velocity;
        switch (CurrentState)
        {
            case State.Chasing:
                if (TryBeginDive())
                {
                    UpdateDive(deltaTime);
                    return;
                }
                Vector2 chaseDestination = unseenTime > 0f ? GetPursuitDestination() : lastKnownPosition;
                float stoppingDistance = unseenTime > 0f ? arrivalDistance : chaseStopDistance;
                velocity = MoveToward(chaseDestination, chaseSpeed, stoppingDistance);
                if (unseenTime > 0f && HasReachedDestination(chaseDestination, stoppingDistance))
                    Scan(deltaTime);
                break;
            case State.Searching:
                velocity = Search(deltaTime);
                break;
            case State.Suspicious:
                velocity = InvestigateSuspicion(deltaTime);
                break;
            case State.Returning:
                velocity = ReturnToRoutine(deltaTime);
                break;
            case State.InvestigatingSound:
                velocity = InvestigateHeardSound(deltaTime);
                break;
            case State.RescuingAlly:
                velocity = RescueAlly(deltaTime);
                break;
            case State.Patrolling:
                velocity = Patrol(deltaTime);
                break;
            default:
                velocity = Guard(deltaTime);
                break;
        }
        body.linearVelocity = velocity;
        UpdateAnimator(velocity);
        UpdateReaction(deltaTime);
    }

    private void UpdateSuspicion(float deltaTime)
    {
        Transform visiblePlayer = FindVisiblePlayer();
        if (visiblePlayer == null)
        {
            teamRecognitionActive = false;
            DecaySuspicion(deltaTime);
            if (Suspicion == 0f && CurrentState != State.Searching)
                trackedPlayer = null;
            return;
        }

        // Awareness belongs to one player; several players cannot combine their suspicion.
        if (trackedPlayer != visiblePlayer)
            Suspicion = 0f;
        float previousSuspicion = Suspicion;
        float distance = Vector2.Distance(EyePosition, visiblePlayer.position);
        Suspicion = Mathf.Clamp01(Suspicion + deltaTime / DetectionTimeAtDistance(distance));
        if (HasTeamAlert && teamWasSuspicious && visiblePlayer == teamReportedPlayer)
        {
            if (!teamRecognitionActive)
            {
                teamRecognitionActive = true;
                teamRecognitionElapsed = 0f;
                teamRecognitionStart = Suspicion;
            }
            teamRecognitionElapsed += deltaTime / DetectionTimeMultiplier;
            Suspicion = Mathf.Max(Suspicion, Mathf.Lerp(teamRecognitionStart, 1f,
                Mathf.Clamp01(teamRecognitionElapsed / Mathf.Max(0.05f, teamRecognitionTime))));
        }
        else
            teamRecognitionActive = false;
        if (Suspicion < 1f && deltaTime > 0f)
            suspicionGainRate = Mathf.Max(0f, (Suspicion - previousSuspicion) / deltaTime);
        ObservePlayer(visiblePlayer);
        if (Suspicion >= 1f)
        {
            ReleaseRescueTask();
            ReleaseFrogTask();
            ClearRoute();
            CurrentState = State.Chasing;
            nextChaseAlertTime = 0f;
            teamRecognitionActive = false;
            ShowPlayerDetected();
            alertRemaining = alertCooldown;
            unseenTime = 0f;
            waitingAtWaypoint = false;
            pauseRemaining = 0f;
            searchTimerStarted = false;
            searchPoints.Clear();
        }
        else if (Suspicion >= suspiciousThreshold && CurrentState != State.Suspicious && CurrentState != State.Searching)
        {
            ReleaseRescueTask();
            ReleaseFrogTask();
            ClearRoute();
            CurrentState = State.Suspicious;
            suspiciousPauseRemaining = suspiciousPauseDuration;
            suspiciousLookRemaining = suspiciousLookDuration;
            investigationRemaining = suspiciousTravelTimeout;
            scanTurnRemaining = scanTurnInterval;
            waitingAtWaypoint = false;
            ShowReaction(questionReaction);
        }
    }

    private Vector2 InvestigateSuspicion(float deltaTime)
    {
        bool visible = CanSee(trackedPlayer);
        if (visible || suspiciousPauseRemaining > 0f)
        {
            Vector2 direction = lastKnownPosition - body.position;
            if (direction.sqrMagnitude > 0.0001f)
                facing = Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
                    ? new Vector2(Mathf.Sign(direction.x), 0f) : new Vector2(0f, Mathf.Sign(direction.y));
        }
        if (suspiciousPauseRemaining > 0f)
        {
            suspiciousPauseRemaining = Mathf.Max(0f, suspiciousPauseRemaining - deltaTime);
            return Vector2.zero;
        }
        investigationRemaining -= deltaTime;
        if (HasReachedDestination(lastKnownPosition, suspiciousStopDistance) || navigationStalled || investigationRemaining <= 0f)
        {
            if (visible)
                return Vector2.zero;
            suspiciousLookRemaining -= deltaTime;
            Scan(deltaTime);
            if (suspiciousLookRemaining <= 0f)
            {
                HideReaction();
                ResumeRoutine();
            }
            return Vector2.zero;
        }
        return MoveToward(lastKnownPosition, suspiciousMoveSpeed, suspiciousStopDistance);
    }

    private void ObservePlayer(Transform player)
    {
        Vector2 observedPosition = player.position;
        if (trackedPlayer != player)
            lastKnownMovementDirection = Vector2.zero;
        else if (lastSeenTime >= 0f)
        {
            Vector2 displacement = observedPosition - lastKnownPosition;
            if (displacement.sqrMagnitude > 0.0001f)
                lastKnownMovementDirection = displacement.normalized;
        }
        trackedPlayer = player;
        lastKnownPosition = observedPosition;
        lastSeenTime = Time.time;
    }

    private void DecaySuspicion(float deltaTime)
    {
        Suspicion = Mathf.MoveTowards(Suspicion, 0f, suspicionDecay * deltaTime);
    }

    private Vector2 GetPursuitDestination()
    {
        // Predict from witnessed movement only; never read the hidden player's position.
        if (lastKnownMovementDirection == Vector2.zero || pursuitLookAheadDistance <= 0f)
            return lastKnownPosition;
        float distance = pursuitLookAheadDistance;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(visionBlockingLayers);
        filter.useTriggers = false;
        Physics2D.Raycast(lastKnownPosition, lastKnownMovementDirection, filter, sightHits, distance);
        foreach (var hit in sightHits)
        {
            if (hit.collider.attachedRigidbody == body || FrogCollisionRules.IsCharacter(hit.collider) ||
                FrogCollisionRules.IsFrog(hit.collider))
                continue;
            distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - obstaclePadding));
        }
        return lastKnownPosition + lastKnownMovementDirection * distance;
    }

    private Transform FindVisiblePlayer()
    {
        if (playerTarget != null)
            return CanSee(playerTarget) ? playerTarget : null;

        // Keep the suspected player while visible, avoiding resets when players cross paths.
        if (CanSee(trackedPlayer))
            return trackedPlayer;
        if (HasTeamAlert && CanSee(teamReportedPlayer))
            return teamReportedPlayer;
        Transform nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (var player in PlayerInput.all)
        {
            float distance = ((Vector2)player.transform.position - EyePosition).sqrMagnitude;
            if (distance < nearestDistance && CanSee(player.transform))
            {
                nearest = player.transform;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    private void UpdateChaseAlerts()
    {
        if (!enableTeamwork || CurrentState != State.Chasing || trackedPlayer == null || lastSeenTime < 0f ||
            Time.time - lastSeenTime > Mathf.Max(Time.fixedDeltaTime, lostSightGracePeriod) || Time.time < nextChaseAlertTime)
            return;
        nextChaseAlertTime = Time.time + Mathf.Max(0.1f, teamAlertRepeatInterval);
        foreach (var ally in activeEnemies)
            if (ally != null && ally != this)
                ally.ReceiveChaseAlert(this);
    }

    private void ReceiveChaseAlert(StealthEnemyAI source)
    {
        if (!enableTeamwork || !isActiveAndEnabled || CurrentState == State.Incapacitated ||
            CurrentState == State.Chasing || CurrentState == State.InvestigatingBush || IsRetrievingFrog || IsDiving || source.trackedPlayer == null)
            return;
        Transform player = source.trackedPlayer;
        if (playerTarget != null && playerTarget != player)
            return;
        // Preserve attention to another player we can actually see; meters never combine.
        if (trackedPlayer != null && trackedPlayer != player && Suspicion > 0f && CanSee(trackedPlayer))
            return;
        if (HasTeamAlert && teamReportedPlayer != player && CanSee(teamReportedPlayer))
            return;
        float distance = Vector2.Distance(EyePosition, source.EyePosition);
        if (distance > Mathf.Min(teamAlertRange, source.teamAlertRange))
            return;
        bool canHear = distance <= Mathf.Min(teamCallRange, source.teamCallRange) && HasClearTeamCommunication(source);
        if (!canHear && !CanSee(source.transform))
            return;
        InitializeRoutine();
        bool sameReport = HasTeamAlert && teamReportedPlayer == player;
        if (sameReport && source.lastSeenTime < teamReportedSeenAt)
            return;
        if (!sameReport)
        {
            teamWasSuspicious = trackedPlayer == player && (CurrentState == State.Suspicious || Suspicion >= suspiciousThreshold);
            teamRecognitionActive = false;
            teamHasInvestigation = false;
        }
        // Only copy the sender's observed snapshot. Do not ObservePlayer here.
        teamReportedPlayer = player;
        teamReportedPosition = source.lastKnownPosition;
        teamReportedSeenAt = source.lastSeenTime;
        teamAlertExpiresAt = Time.time + Mathf.Max(0.1f, teamAlertMemory);
        alertRemaining = Mathf.Max(alertRemaining, alertCooldown);
        Vector2 look = teamReportedPosition - body.position;
        if (look.sqrMagnitude > 0.0001f)
            facing = Mathf.Abs(look.x) > Mathf.Abs(look.y)
                ? new Vector2(Mathf.Sign(look.x), 0f) : new Vector2(0f, Mathf.Sign(look.y));
        if (teamWasSuspicious && CanSee(player))
            return; // Own sight will complete recognition; an ally cannot grant a chase.
        if (teamHasInvestigation && Vector2.Distance(teamInvestigationPosition, teamReportedPosition) < teamReportRefreshDistance)
            return; // Repeated calls must not restart the search countdown.
        ReleaseRescueTask();
        ReleaseFrogTask();
        teamHasInvestigation = true;
        teamInvestigationPosition = teamReportedPosition;
        BeginSearchAt(teamReportedPosition, source.lastKnownMovementDirection, teamInvestigationDuration, searchRadius);
        ShowReaction(questionReaction);
    }

    private bool HasClearTeamCommunication(StealthEnemyAI source)
    {
        Vector2 delta = source.EyePosition - EyePosition;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(visionBlockingLayers);
        filter.useTriggers = false;
        Physics2D.Raycast(EyePosition, delta.normalized, filter, teamAlertHits, delta.magnitude);
        foreach (var hit in teamAlertHits)
            if (!FrogCollisionRules.IsCharacter(hit.collider) && !FrogCollisionRules.IsFrog(hit.collider))
                return false;
        return true;
    }

    private void ClearTeamAlert()
    {
        teamReportedPlayer = null;
        teamReportedSeenAt = -1f;
        teamAlertExpiresAt = 0f;
        teamWasSuspicious = false;
        teamRecognitionActive = false;
        teamHasInvestigation = false;
    }

    private Vector2 EyePosition => body != null
        ? body.position + eyeOffset : (Vector2)transform.position + eyeOffset;

    /// <summary>Tests range, the facing cone (or known pursuit target), and solid sight blockers.</summary>
    public bool CanSee(Transform target)
    {
        if (target == null || !target.gameObject.activeInHierarchy ||
            target == transform || target.IsChildOf(transform) || BushHideout.IsHidden(target) ||
            (target.TryGetComponent<Movement>(out var player) && player.IsTransported))
            return false;
        Vector2 delta = (Vector2)target.position - EyePosition;
        float distance = delta.magnitude;
        Vector2 look = facing == Vector2.zero ? DirectionVector(guardDirection) : facing;
        float alignment = distance > 0.0001f ? Vector2.Dot(look, delta / distance) : 1f;
        bool inMainCone = distance <= EffectiveVisionRange &&
            alignment >= Mathf.Cos(EffectiveVisionAngle * 0.5f * Mathf.Deg2Rad);
        bool inCloseCone = closeVisionRange > 0f && distance <= closeVisionRange &&
            alignment >= Mathf.Cos(closeVisionAngle * 0.5f * Mathf.Deg2Rad);
        // A known target cannot disappear merely by crossing behind a pursuing enemy.
        // This does not reveal other players sneaking up behind an unaware guard.
        bool inPursuitView = target == trackedPlayer && IsPursuing &&
            distance <= EffectiveVisionRange;
        if (!inMainCone && !inCloseCone && !inPursuitView)
            return false;

        var filter = new ContactFilter2D();
        filter.SetLayerMask(visionBlockingLayers);
        filter.useTriggers = false;
        Physics2D.Raycast(EyePosition, delta.normalized, filter, sightHits, distance);
        foreach (var hit in sightHits)
        {
            Transform hitTransform = hit.collider.transform;
            if (hit.collider.attachedRigidbody == body || hitTransform == transform ||
                hitTransform.IsChildOf(transform) || hitTransform == target || hitTransform.IsChildOf(target))
                continue;
            return false;
        }
        return true;
    }

    public float DetectionTimeAtDistance(float distance)
    {
        float time = IsAlerted ? alertedDetectionTime :
            Mathf.Lerp(nearDetectionTime, farDetectionTime, Mathf.Clamp01(distance / visionRange));
        return time * DetectionTimeMultiplier;
    }

    private static float DetectionTimeMultiplier => GameSession.instance?.CurrentRun?.EnemyDetectionTimeMultiplier ?? 1f;
    private static float EnemySpeedMultiplier => GameSession.instance?.CurrentRun?.EnemySpeedMultiplier ?? 1f;

    private void BeginSearch()
    {
        BeginSearchAt(lastKnownPosition, lastKnownMovementDirection, searchDuration, searchRadius);
    }

    private void BeginSearchAt(Vector2 origin, Vector2 direction, float duration, float radius)
    {
        ClearRoute();
        CurrentState = State.Searching;
        searchTimerStarted = false;
        searchOrigin = origin;
        searchDirection = direction;
        currentSearchRadius = radius;
        searchRemaining = duration;
        investigationRemaining = investigationTimeout;
        searchPointIndex = 0;
        searchPoints.Clear();
    }

    private Vector2 Search(float deltaTime)
    {
        if (!searchTimerStarted)
        {
            // Travel time must not consume the local search window.
            if (HasReachedDestination(searchOrigin, arrivalDistance))
            {
                ClearRoute();
                searchTimerStarted = true;
                RememberSearchLocation(body.position);
                ChooseSearchPoints();
                BeginSearchPause();
                return Vector2.zero;
            }
            investigationRemaining -= deltaTime;
            if (investigationRemaining <= 0f || navigationStalled)
            {
                FinishSearch();
                return Vector2.zero;
            }
            return MoveToward(searchOrigin, searchSpeed, arrivalDistance);
        }

        searchRemaining = Mathf.Max(0f, searchRemaining - deltaTime);
        if (searchRemaining <= 0f)
        {
            FinishSearch();
            return Vector2.zero;
        }
        if (searchPauseRemaining > 0f || searchPointIndex >= searchPoints.Count)
        {
            searchPauseRemaining = Mathf.Max(0f, searchPauseRemaining - deltaTime);
            Scan(deltaTime);
            return Vector2.zero;
        }
        Vector2 destination = searchPoints[searchPointIndex];
        pointTravelRemaining -= deltaTime;
        if (HasReachedDestination(destination, arrivalDistance) || pointTravelRemaining <= 0f || navigationStalled)
        {
            if (HasReachedDestination(destination, arrivalDistance))
                RememberSearchLocation(body.position);
            searchPointIndex++;
            ClearRoute();
            BeginSearchPause();
            return Vector2.zero;
        }
        return MoveToward(destination, searchSpeed, arrivalDistance);
    }

    private void BeginSearchPause()
    {
        searchPauseRemaining = searchPointPause;
        scanTurnRemaining = scanTurnInterval;
        pointTravelRemaining = searchPointTravelTimeout;
    }

    private void Scan(float deltaTime)
    {
        scanTurnRemaining -= deltaTime;
        if (scanTurnRemaining > 0f)
            return;
        scanTurnRemaining = scanTurnInterval;
        facing = new Vector2(-facing.y, facing.x);
    }

    private void ChooseSearchPoints()
    {
        var astar = AstarPath.active;
        if (astar == null || astar.isScanning)
            return;
        var constraint = NavigationConstraint(astar);
        var originNode = astar.GetNearest(body.position, constraint).node;
        if (originNode == null || !originNode.Walkable)
            return;
        PruneSearchHistory();
        searchCandidates.Clear();
        if (searchPointCount == 0)
            return;
        foreach (var graph in astar.graphs)
        {
            if (!(graph is GridGraph grid) || !constraint.graphMask.Contains((int)graph.graphIndex) || grid.nodes == null)
                continue;
            foreach (var node in grid.nodes)
                AddSearchCandidate(node, grid, originNode, constraint);
        }
        if (searchCandidates.Count == 0)
        {
            // Deterministic fallback also supports non-grid graphs and open spaces.
            Vector2 forward = searchDirection == Vector2.zero ? facing : searchDirection;
            for (int step = 0; step < 16; step++)
            {
                Vector2 direction = Quaternion.Euler(0f, 0f, (step % 8) * 45f) * forward;
                float radius = currentSearchRadius * (step < 8 ? 0.7f : 0.45f);
                AddSearchCandidate(astar.GetNearest(searchOrigin + direction * radius, constraint).node, null, originNode, constraint);
            }
        }
        float spacing = Mathf.Min(0.75f, currentSearchRadius * 0.5f);
        while (searchPoints.Count < searchPointCount)
        {
            int best = -1;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < searchCandidates.Count; i++)
            {
                var candidate = searchCandidates[i];
                float separation = currentSearchRadius;
                foreach (var existing in searchPoints)
                    separation = Mathf.Min(separation, Vector2.Distance(candidate.Position, existing));
                if (separation < spacing)
                    continue;
                float score = candidate.Interest + candidate.Forward * (searchPoints.Count == 0 ? 5f : 1.5f)
                    + separation / Mathf.Max(0.1f, currentSearchRadius) * 2f;
                if (score > bestScore)
                {
                    best = i;
                    bestScore = score;
                }
            }
            if (best < 0)
                break;
            searchPoints.Add(searchCandidates[best].Position);
            searchCandidates.RemoveAt(best);
        }
    }

    private void AddSearchCandidate(GraphNode node, GridGraph grid, GraphNode originNode, NNConstraint constraint)
    {
        if (node == null || !constraint.Suitable(node) || !PathUtilities.IsPathPossible(originNode, node))
            return;
        Vector2 point = (Vector3)node.position;
        Vector2 delta = point - searchOrigin;
        float distance = delta.magnitude;
        if (distance < Mathf.Min(0.5f, currentSearchRadius * 0.5f) || distance > currentSearchRadius || HasRecentlySearched(point))
            return;
        float interest = distance / Mathf.Max(0.1f, currentSearchRadius) * 0.2f;
        if (grid != null && node is GridNode gridNode)
        {
            int exits = 0;
            int directions = 0;
            int steps = Mathf.Max(1, Mathf.CeilToInt(0.75f / grid.nodeSize));
            for (int direction = 0; direction < 4; direction++)
            {
                var current = gridNode;
                bool open = true;
                for (int step = 0; step < steps; step++)
                {
                    if (!current.HasConnectionInDirection(direction))
                    {
                        open = false;
                        break;
                    }
                    current = grid.nodes[current.NodeInGridIndex + grid.neighbourOffsets[direction]];
                }
                if (!open)
                    continue;
                exits++;
                directions |= 1 << direction;
            }
            bool corner = exits == 2 && directions != 5 && directions != 10;
            interest += exits == 3 ? 2.5f : corner ? 2f : exits <= 1 ? 1.5f : 0f;
        }
        if (IsSearchPointOccluded(searchOrigin, point))
            interest += 1.5f;
        Vector2 forward = searchDirection == Vector2.zero ? facing : searchDirection;
        searchCandidates.Add(new SearchCandidate
        {
            Position = point, Interest = interest,
            Forward = forward.sqrMagnitude > 0f ? Vector2.Dot(forward.normalized, delta.normalized) : 0f
        });
    }

    private bool IsSearchPointOccluded(Vector2 origin, Vector2 point)
    {
        Vector2 delta = point - origin;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(visionBlockingLayers);
        filter.useTriggers = false;
        Physics2D.Raycast(origin, delta.normalized, filter, searchSightHits, delta.magnitude);
        foreach (var hit in searchSightHits)
            if (!FrogCollisionRules.IsCharacter(hit.collider) && !FrogCollisionRules.IsFrog(hit.collider))
                return true;
        return false;
    }

    public bool HasRecentlySearched(Vector2 point)
    {
        float spacing = Mathf.Min(0.75f, currentSearchRadius * 0.5f);
        foreach (var visit in searchVisits)
            if (Time.time - visit.Time < checkedSearchMemory && Vector2.Distance(visit.Position, point) < spacing &&
                !IsSearchPointOccluded(visit.Position, point))
                return true;
        return false;
    }

    private void RememberSearchLocation(Vector2 point)
    {
        if (checkedSearchMemory <= 0f)
            return;
        PruneSearchHistory();
        for (int i = searchVisits.Count - 1; i >= 0; i--)
            if (Vector2.Distance(searchVisits[i].Position, point) < 0.25f)
                searchVisits.RemoveAt(i);
        if (searchVisits.Count >= 64)
            searchVisits.RemoveAt(0);
        searchVisits.Add(new SearchVisit { Position = point, Time = Time.time });
    }

    private void PruneSearchHistory()
    {
        for (int i = searchVisits.Count - 1; i >= 0; i--)
            if (Time.time - searchVisits[i].Time >= checkedSearchMemory)
                searchVisits.RemoveAt(i);
    }

    private void FinishSearch()
    {
        ClearRoute();
        SelectClosestPatrolPoint();
        CurrentState = State.Returning;
        if (Suspicion == 0f)
            trackedPlayer = null;
        alertRemaining = alertCooldown;
        searchPoints.Clear();
    }

    private Vector2 ReturnToRoutine(float deltaTime)
    {
        Vector2 destination = guardPosition;
        if (navigationStalled)
        {
            if (routine == Routine.Patrolling)
                AdvancePatrolPoint(true);
            else
            {
                ClearRoute();
                CurrentState = State.Guarding;
                guardRetryRemaining = 1f;
                return Vector2.zero;
            }
        }
        if (routine == Routine.Patrolling)
        {
            if (!EnsurePatrolPointSelected())
            {
                Scan(deltaTime);
                return Vector2.zero;
            }
            if (!TryGetPatrolDestination(out destination))
            {
                Scan(deltaTime);
                return Vector2.zero;
            }
        }
        if (HasReachedDestination(destination, arrivalDistance))
        {
            ResumeRoutine(false);
            alertRemaining = alertCooldown;
            return Vector2.zero;
        }
        return MoveToward(destination, patrolSpeed, arrivalDistance);
    }

    private void SelectClosestPatrolPoint()
    {
        // Invalidate old callbacks if a chase or another task interrupted selection.
        patrolSelectionVersion++;
        pendingPatrolCandidates = 0;
        patrolSelectionNeeded = routine == Routine.Patrolling;
        nextPatrolSelectionTime = 0f;
    }

    private bool EnsurePatrolPointSelected()
    {
        if (!patrolSelectionNeeded)
            return true;
        if (pendingPatrolCandidates > 0 && Time.time >= patrolSelectionDeadline)
        {
            // A late callback from a superseded selection must not hold the enemy forever.
            patrolSelectionVersion++;
            pendingPatrolCandidates = 0;
        }
        if (pendingPatrolCandidates > 0 || Time.time < nextPatrolSelectionTime)
            return false;
        bool hasPatrolPoint = false;
        if (patrolPoints != null)
            foreach (var point in patrolPoints)
                if (point != null)
                    hasPatrolPoint = true;
        if (!hasPatrolPoint)
        {
            patrolSelectionNeeded = false;
            return true;
        }
        nextPatrolSelectionTime = Time.time + 1f;
        var astar = AstarPath.active;
        if (patrolPoints == null || astar == null || !astar.isActiveAndEnabled ||
            astar.isScanning || astar.graphs == null || astar.graphs.Length == 0)
            return false;

        int version = ++patrolSelectionVersion;
        patrolSelectionDeadline = Time.time + Mathf.Max(1f, navigationStallTimeout);
        int bestIndex = -1;
        float shortestLength = float.PositiveInfinity;
        Vector2 origin = body.position;
        // Queue independent queries: using the movement Seeker would cancel earlier candidates.
        for (int i = 0; i < patrolPoints.Length; i++)
            if (patrolPoints[i] != null && !IsWaypointBlacklisted(patrolPoints[i]))
                pendingPatrolCandidates++;
        for (int i = 0; i < patrolPoints.Length; i++)
        {
            if (patrolPoints[i] == null || IsWaypointBlacklisted(patrolPoints[i]))
                continue;
            int index = i;
            Transform point = patrolPoints[i];
            Vector2 destination = point.position;
            var request = ABPath.Construct(origin, destination, path =>
            {
                if (this == null || version != patrolSelectionVersion)
                    return;
                // Accept a small safe projection onto the grid, but reject remote/disconnected goals.
                var result = (ABPath)path;
                if (!path.error && path.CompleteState == PathCompleteState.Complete &&
                    point != null && patrolPoints != null && index < patrolPoints.Length &&
                    patrolPoints[index] == point &&
                    Vector2.Distance(result.endPoint, point.position) <= Mathf.Max(arrivalDistance, destinationSnapDistance) + ArrivalTolerance)
                {
                    float length = path.GetTotalLength();
                    if (length < shortestLength || (length == shortestLength && index < bestIndex))
                    {
                        shortestLength = length;
                        bestIndex = index;
                    }
                }
                else if (point != null && Vector2.Distance(destination, point.position) <= ArrivalTolerance &&
                    (CurrentState == State.Returning || CurrentState == State.Patrolling))
                    BlacklistWaypoint(point);
                pendingPatrolCandidates--;
                if (pendingPatrolCandidates == 0 && isActiveAndEnabled &&
                    (CurrentState == State.Returning || CurrentState == State.Patrolling) && bestIndex >= 0)
                {
                    patrolIndex = bestIndex;
                    patrolSelectionNeeded = false;
                }
            });
            request.nnConstraint = NavigationConstraint(astar);
            request.enabledTags = seeker.traversableTags;
            request.tagPenalties = seeker.tagPenalties;
            AstarPath.StartPath(request);
        }
        // Stay put and retry if no waypoint is reachable; never use the stale queued point.
        return false;
    }

    private bool TryGetPatrolDestination(out Vector2 destination)
    {
        destination = guardPosition;
        if (patrolPoints == null || patrolPoints.Length == 0)
            return false;
        patrolIndex %= patrolPoints.Length;
        for (int i = 0; i < patrolPoints.Length; i++)
        {
            if (patrolPoints[patrolIndex] != null && !IsWaypointBlacklisted(patrolPoints[patrolIndex]))
            {
                destination = patrolPoints[patrolIndex].position;
                return true;
            }
            patrolIndex = (patrolIndex + 1) % patrolPoints.Length;
        }
        return false;
    }

    private Vector2 Patrol(float deltaTime)
    {
        if (!EnsurePatrolPointSelected())
        {
            Scan(deltaTime);
            return Vector2.zero;
        }
        if (navigationStalled)
            AdvancePatrolPoint(true);
        if (!TryGetPatrolDestination(out Vector2 destination))
        {
            bool hasAssignedPoint = false;
            if (patrolPoints != null)
                foreach (var point in patrolPoints)
                    hasAssignedPoint |= point != null;
            if (hasAssignedPoint)
                Scan(deltaTime);
            else
                CurrentState = State.Guarding;
            return Vector2.zero;
        }

        if (waitingAtWaypoint)
        {
            pauseRemaining -= deltaTime;
            if (pauseRemaining > 0f)
                return Vector2.zero;
            AdvancePatrolPoint();
            return Vector2.zero;
        }
        if (HasReachedDestination(destination, arrivalDistance))
        {
            waitingAtWaypoint = true;
            pauseRemaining = waypointPause;
            return Vector2.zero;
        }
        return MoveToward(destination, patrolSpeed, arrivalDistance);
    }

    public bool IsWaypointBlacklisted(Transform point)
    {
        if (point == null || !blockedWaypoints.TryGetValue(point, out BlockedWaypoint blocked))
            return false;
        if (Time.time >= blocked.RetryAt || Vector2.Distance(point.position, blocked.Position) > ArrivalTolerance)
        {
            blockedWaypoints.Remove(point);
            return false;
        }
        return true;
    }

    private void BlacklistWaypoint(Transform point)
    {
        if (point != null && blockedWaypointRetryDelay > 0f)
            blockedWaypoints[point] = new BlockedWaypoint { Position = point.position, RetryAt = Time.time + blockedWaypointRetryDelay };
    }

    private void AdvancePatrolPoint(bool blocked = false)
    {
        if (blocked && patrolPoints != null && patrolPoints.Length > 0)
            BlacklistWaypoint(patrolPoints[patrolIndex % patrolPoints.Length]);
        ClearRoute();
        waitingAtWaypoint = false;
        pauseRemaining = 0f;
        if (patrolPoints != null && patrolPoints.Length > 0)
            patrolIndex = (patrolIndex + 1) % patrolPoints.Length;
    }

    private Vector2 Guard(float deltaTime)
    {
        if (HasReachedDestination(guardPosition, arrivalDistance))
        {
            facing = DirectionVector(guardDirection);
            return Vector2.zero;
        }
        if (navigationStalled)
        {
            ClearRoute();
            guardRetryRemaining = 1f;
        }
        if (guardRetryRemaining > 0f)
        {
            guardRetryRemaining -= deltaTime;
            Scan(deltaTime);
            return Vector2.zero;
        }
        return MoveToward(guardPosition, patrolSpeed, arrivalDistance);
    }

    private bool HasReachedDestination(Vector2 destination, float stoppingDistance)
    {
        if (Vector2.Distance(body.position, destination) <= stoppingDistance + ArrivalTolerance)
            return true;
        return hasRouteEndpoint &&
            Vector2.Distance(routeEndpointDestination, destination) <= ArrivalTolerance &&
            Vector2.Distance(body.position, routeEndpoint) <= stoppingDistance + ArrivalTolerance;
    }

    private void MonitorNavigationProgress(Vector2 destination)
    {
        if (!monitoringNavigation || Vector2.Distance(destination, progressDestination) > 0.1f ||
            Vector2.Distance(body.position, progressPosition) >= 0.05f)
        {
            monitoringNavigation = true;
            progressDestination = destination;
            progressPosition = body.position;
            noProgressTime = 0f;
            navigationStalled = false;
            return;
        }
        noProgressTime += Time.fixedDeltaTime;
        navigationStalled = noProgressTime >= navigationStallTimeout;
    }

    private Vector2 MoveToward(Vector2 destination, float speed, float stoppingDistance)
    {
        MonitorNavigationProgress(destination);
        Vector2 delta = destination - body.position;
        float distance = delta.magnitude;
        if (HasReachedDestination(destination, stoppingDistance))
        {
            ClearRoute();
            return Vector2.zero;
        }
        if (!TryGetPathWaypoint(destination, out Vector2 waypoint, out bool finalWaypoint))
            return Vector2.zero;
        delta = waypoint - body.position;
        float waypointDistance = delta.magnitude;
        if (waypointDistance < 0.0001f)
            return Vector2.zero;
        Vector2 direction = delta / waypointDistance;
        float x = Mathf.Abs(direction.x);
        float y = Mathf.Abs(direction.y);
        bool horizontal = x > y || (Mathf.Approximately(x, y) && facing.x != 0f);
        facing = horizontal ? new Vector2(Mathf.Sign(direction.x), 0f)
            : new Vector2(0f, Mathf.Sign(direction.y));

        // Stopping distance applies to the destination, never to intermediate corners.
        float travel = Mathf.Min(speed * EnemySpeedMultiplier * Time.fixedDeltaTime, waypointDistance);
        if (finalWaypoint)
            travel = Mathf.Min(travel, Mathf.Max(0f, distance - stoppingDistance));
        direction = AvoidNearbyEnemies(direction);
        Vector2 movement = SweepMovement(direction, travel);
        // Try going around a guard before waiting on the same path point.
        if (movement.magnitude < travel * 0.5f)
        {
            Vector2 right = new Vector2(direction.y, -direction.x);
            Vector2 alternative = SweepMovement((direction + right).normalized, travel);
            if (alternative.sqrMagnitude > movement.sqrMagnitude)
                movement = alternative;
            alternative = SweepMovement((direction - right).normalized, travel);
            if (alternative.sqrMagnitude > movement.sqrMagnitude)
                movement = alternative;
        }
        return movement / Time.fixedDeltaTime;
    }

    private Vector2 AvoidNearbyEnemies(Vector2 direction)
    {
        Vector2 steering = direction;
        foreach (var other in activeEnemies)
        {
            if (other == null || other == this || other.groundCollider == null || !other.groundCollider.enabled)
                continue;
            Vector2 offset = (Vector2)groundCollider.bounds.center - (Vector2)other.groundCollider.bounds.center;
            float distance = offset.magnitude;
            float spacing = groundCollider.bounds.extents.magnitude + other.groundCollider.bounds.extents.magnitude + enemySeparationDistance;
            if (distance < 0.001f || distance >= spacing || Vector2.Dot(direction, -offset) <= 0f)
                continue;
            float weight = (1f - distance / spacing) * enemyAvoidanceStrength;
            // Both approaching guards favour their own right, avoiding symmetric deadlock.
            steering += (offset / distance + new Vector2(direction.y, -direction.x)) * weight;
        }
        return steering.normalized;
    }

    private Vector2 SweepMovement(Vector2 direction, float travel)
    {
        var filter = new ContactFilter2D();
        int layers = obstacleLayers;
        foreach (var other in activeEnemies)
            if (other != null && other.groundCollider != null)
                layers |= 1 << other.groundCollider.gameObject.layer;
        filter.SetLayerMask(layers);
        filter.useTriggers = false;
        groundCollider.Cast(direction, filter, movementHits, travel * 2f + obstaclePadding);
        foreach (var hit in movementHits)
        {
            var other = hit.collider.GetComponentInParent<StealthEnemyAI>();
            if (FrogCollisionRules.IsFrog(hit.collider) ||
                (FrogCollisionRules.IsCharacter(hit.collider) && other == null) || other == this)
                continue;
            if (other == null && (obstacleLayers.value & (1 << hit.collider.gameObject.layer)) == 0)
                continue;
            if (Vector2.Dot(hit.normal, direction) < 0f)
                // Kinematic bodies do not resolve each other's penetration. Reserve half
                // the free gap so two guards moving in the same tick cannot cross.
                travel = Mathf.Min(travel, Mathf.Max(0f, hit.distance * (other != null ? 0.5f : 1f) - obstaclePadding));
        }
        return direction * travel;
    }

    private bool TryGetPathWaypoint(Vector2 destination, out Vector2 waypoint, out bool finalWaypoint)
    {
        waypoint = body.position;
        finalWaypoint = false;
        var astar = AstarPath.active;
        if (astar == null || !astar.isActiveAndEnabled || astar.graphs == null || astar.graphs.Length == 0)
        {
            ClearRoute();
            if (!warnedAboutNavigation)
            {
                Debug.LogWarning("Stealth enemy needs a scanned A* graph. Use Tools > Stealth Enemies > Configure 2D Navigation.", this);
                warnedAboutNavigation = true;
            }
            return false;
        }
        if (astar.isScanning)
            return false;
        warnedAboutNavigation = false;

        bool destinationChanged = !hasDestination ||
            (destination - routeDestination).sqrMagnitude > destinationChangeDistance * destinationChangeDistance;
        if (seeker.IsDone() && (destinationChanged || Time.time >= nextRepathTime))
        {
            // Follow the current route until its replacement arrives. Clearing it here
            // causes a one-tick stop on moving targets and restarts the walk animation.
            hasDestination = true;
            routeDestination = destination;
            nextRepathTime = Time.time + repathInterval;
            // Copy the returned points in OnPathComplete because A* pools Path objects.
            var request = ABPath.Construct(body.position, destination);
            // Do not silently snap an unreachable goal onto the start's connected island.
            request.nnConstraint = NavigationConstraint(astar);
            pendingPath = request;
            seeker.StartPath(request, OnPathComplete);
        }
        while (routeIndex < route.Count - 1 &&
            Vector2.Distance(body.position, route[routeIndex]) <= pathWaypointDistance)
            routeIndex++;
        if (routeIndex >= route.Count)
            return false;
        waypoint = route[routeIndex];
        finalWaypoint = routeIndex == route.Count - 1;
        return true;
    }

    private NNConstraint NavigationConstraint(AstarPath astar)
    {
        var constraint = NNConstraint.Default;
        constraint.graphMask = seeker.graphMask;
        constraint.constrainTags = true;
        constraint.tags = seeker.traversableTags;
        foreach (var graph in astar.graphs)
            if (graph != null && graph.name == "Stealth Enemy Navigation" && seeker.graphMask.Contains((int)graph.graphIndex))
                constraint.graphMask = GraphMask.FromGraph(graph);
        return constraint;
    }

    private void OnPathComplete(Pathfinding.Path path)
    {
        if (!isActiveAndEnabled || path != pendingPath)
            return;
        pendingPath = null;
        route.Clear();
        routeIndex = 0;
        hasRouteEndpoint = false;
        if (path.error || path.CompleteState != PathCompleteState.Complete || path.vectorPath == null || path.vectorPath.Count == 0)
            return;
        Vector2 endpoint = path.vectorPath[path.vectorPath.Count - 1];
        if (Vector2.Distance(endpoint, routeDestination) > Mathf.Max(arrivalDistance, destinationSnapDistance) + ArrivalTolerance)
            return;
        routeEndpoint = endpoint;
        routeEndpointDestination = routeDestination;
        hasRouteEndpoint = true;
        route.AddRange(path.vectorPath);
        // The calculation is asynchronous: skip the old start point rather than walking back to it.
        if (route.Count > 1)
            routeIndex = 1;
    }

    private void ClearRoute()
    {
        pendingPath = null;
        if (seeker != null && !seeker.IsDone())
            seeker.CancelCurrentPathRequest();
        route.Clear();
        routeIndex = 0;
        hasDestination = false;
        hasRouteEndpoint = false;
        monitoringNavigation = false;
        navigationStalled = false;
        noProgressTime = 0f;
        nextRepathTime = 0f;
    }

    private void ResumeRoutine(bool selectPatrolPoint = true)
    {
        ClearRoute();
        if (selectPatrolPoint)
            SelectClosestPatrolPoint();
        waitingAtWaypoint = false;
        pauseRemaining = 0f;
        guardRetryRemaining = 0f;
        CurrentState = routine == Routine.Patrolling && patrolPoints != null && patrolPoints.Length > 0
            ? State.Patrolling : State.Guarding;
        if (Suspicion == 0f)
            trackedPlayer = null;
        unseenTime = 0f;
        searchTimerStarted = false;
        searchPoints.Clear();
    }

    private float LocomotionSpeed => CurrentState == State.Chasing ? chaseSpeed
        : CurrentState == State.Suspicious ? suspiciousMoveSpeed
        : CurrentState == State.Searching || CurrentState == State.InvestigatingSound || CurrentState == State.RescuingAlly ||
          CurrentState == State.InvestigatingBush ? searchSpeed
        : IsRetrievingFrog ? (FrogPhase == FrogRetrievalPhase.Carrying ? FrogReturnSpeed
            : FrogPhase == FrogRetrievalPhase.ReturningToPickup ? patrolSpeed : FrogPickupSpeed)
        : patrolSpeed;

    private void UpdateAnimator(Vector2 velocity)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return;
        animator.SetFloat(FacingX, facing.x);
        animator.SetFloat(FacingY, facing.y);
        animator.SetBool(Moving, velocity.sqrMagnitude > 0.0001f);
        animator.SetBool(HoldingFrog, taskFrog != null && taskFrog.Carry.IsHeld && taskFrog.Carry.ReservationOwner == this);
        animator.SetFloat(AnimationSpeed, patrolSpeed > 0f ? LocomotionSpeed * EnemySpeedMultiplier / patrolSpeed : 1f);
    }

    private void OnDisable()
    {
        StopSuspicionAudio();
        runParticles?.Clear();
        witnessedBushes.Clear();
        pendingBushEntries.Clear();
        investigatedBush = null;
        ClearTeamAlert();
        if (detectionBarRoot != null)
            detectionBarRoot.gameObject.SetActive(false);
        pursuitElapsed = 0f;
        if (CurrentState == State.Suspicious)
            ResumeRoutine();
        if (IsDiving)
        {
            EndDiveAnimation();
            ResumeRoutine();
        }
        activeEnemies.Remove(this);
        ReleaseRescueTask();
        SelectClosestPatrolPoint();
        HideReaction();
        ReleaseFrogTask();
        if (CurrentState == State.Incapacitated)
        {
            RestoreAfterIncapacitation();
            ResumeRoutine();
        }
        ClearRoute();
        if (body != null)
            body.linearVelocity = Vector2.zero;
        UpdateAnimator(Vector2.zero);
    }

    private static Vector2 DirectionVector(Direction direction)
    {
        switch (direction)
        {
            case Direction.Right: return Vector2.right;
            case Direction.Up: return Vector2.up;
            case Direction.Left: return Vector2.left;
            default: return Vector2.down;
        }
    }

    private void OnValidate()
    {
        farDetectionTime = Mathf.Max(nearDetectionTime, farDetectionTime);
    }

    private void OnDrawGizmosSelected()
    {
        Vector2 look = Application.isPlaying ? facing : DirectionVector(guardDirection);
        float angle = Application.isPlaying ? EffectiveVisionAngle : visionAngle;
        float range = Application.isPlaying ? EffectiveVisionRange : visionRange;
        Vector3 origin = Application.isPlaying ? (Vector3)EyePosition : transform.position + (Vector3)eyeOffset;
        Gizmos.color = CurrentState == State.Chasing ? Color.red : new Color(1f, 0.8f, 0.2f);
        DrawVisionCone(origin, look, range, angle);
        if (closeVisionRange > 0f)
        {
            Gizmos.color = Color.cyan;
            DrawVisionCone(origin, look, closeVisionRange, closeVisionAngle);
        }
        if (Application.isPlaying && (CurrentState == State.Searching || CurrentState == State.Chasing))
        {
            Gizmos.color = Color.red;
            Vector2 remembered = CurrentState == State.Searching ? searchOrigin : lastKnownPosition;
            Gizmos.DrawWireSphere(remembered, 0.15f);
            if (CurrentState == State.Searching)
            {
                Gizmos.DrawWireSphere(searchOrigin, currentSearchRadius);
                Gizmos.color = Color.yellow;
                foreach (var point in searchPoints)
                    Gizmos.DrawWireSphere(point, 0.12f);
            }
        }
        if (patrolPoints == null)
            return;
        Gizmos.color = Color.cyan;
        for (int i = 0; i < patrolPoints.Length; i++)
        {
            if (patrolPoints[i] == null)
                continue;
            Gizmos.DrawWireSphere(patrolPoints[i].position, arrivalDistance);
            var next = patrolPoints[(i + 1) % patrolPoints.Length];
            if (next != null)
                Gizmos.DrawLine(patrolPoints[i].position, next.position);
        }
    }

    private static void DrawVisionCone(Vector3 origin, Vector2 look, float range, float angle)
    {
        Vector3 previous = origin + Quaternion.Euler(0f, 0f, -angle * 0.5f) * look * range;
        Gizmos.DrawLine(origin, previous);
        for (int i = 1; i <= 24; i++)
        {
            Vector3 next = origin + Quaternion.Euler(0f, 0f, Mathf.Lerp(-angle * 0.5f, angle * 0.5f, i / 24f))
                * look * range;
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
        Gizmos.DrawLine(origin, previous);
    }
}

/// <summary>Checks the enemy footprint at grid nodes and along their connecting edges.</summary>
public sealed class StealthNavigationClearance
{
    private static readonly Unity.Profiling.ProfilerMarker rebuildMarker =
        new Unity.Profiling.ProfilerMarker("Stealth Navigation.Rebuild Clearance");
    public const float NodeSize = 0.25f;
    public const string GraphName = "Stealth Enemy Navigation";

    private Vector2 footprintSize = new Vector2(0.6f, 0.7f);
    private Vector2 footprintOffset = new Vector2(0f, -0.1f);
    private float clearancePadding = 0.03f;
    private LayerMask obstacleLayers;
    private readonly Collider2D[] overlaps = new Collider2D[1];
    private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
    private static readonly HashSet<AstarPath> pendingRefreshes = new HashSet<AstarPath>();

    public void Configure(Vector2 size, Vector2 offset, float padding, LayerMask layers)
    {
        footprintSize = size;
        footprintOffset = offset;
        clearancePadding = padding;
        obstacleLayers = layers;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    public static void RegisterCallbacks()
    {
        AstarPath.OnPostScan -= RebuildSceneClearance;
        AstarPath.OnPostScan += RebuildSceneClearance;
        AstarPath.OnGraphsUpdated -= QueueRefresh;
        AstarPath.OnGraphsUpdated += QueueRefresh;
    }

    public static void QueueRefresh(AstarPath astar)
    {
        if (astar == null || astar.isScanning || astar.graphs == null ||
            !System.Array.Exists(astar.graphs, graph => graph is GridGraph grid && grid.name == GraphName && grid.nodes != null) ||
            !pendingRefreshes.Add(astar))
            return;
        // Some post-update callbacks run after area calculation. Use a safe work
        // item to refresh both footprint clearance and connectivity before new paths.
        astar.AddWorkItem(context =>
        {
            pendingRefreshes.Remove(astar);
            if (astar == null)
                return;
            RebuildSceneClearance(astar);
            context.EnsureValidFloodFill();
        });
    }

    private static void RebuildSceneClearance(AstarPath astar)
    {
        if (astar == null || astar.graphs == null)
            return;
        var clearance = new StealthNavigationClearance();
        var bounds = new Bounds();
        bool hasFootprint = false;
        float padding = 0f;
        foreach (var enemy in Object.FindObjectsByType<StealthEnemyAI>(FindObjectsSortMode.None))
        {
            var collider = enemy.GetComponent<Collider2D>();
            if (collider == null || !collider.enabled || collider.isTrigger)
                continue;
            var relative = new Bounds(collider.bounds.center - enemy.transform.position, collider.bounds.size);
            if (hasFootprint)
                bounds.Encapsulate(relative);
            else
                bounds = relative;
            hasFootprint = true;
            padding = Mathf.Max(padding, enemy.NavigationPadding);
        }
        foreach (var graph in astar.graphs)
            if (graph is GridGraph grid && graph.name == GraphName)
            {
                if (hasFootprint)
                    clearance.Configure(bounds.size, bounds.center, padding, grid.collision.mask);
                else
                    clearance.Configure(new Vector2(0.6f, 0.7f), new Vector2(0f, -0.1f), 0.03f, grid.collision.mask);
                clearance.RebuildGrid(grid);
            }
    }

    public void RebuildGrid(GridGraph grid)
    {
        if (grid == null || grid.nodes == null)
            return;
        using var marker = rebuildMarker.Auto();
        Physics2D.SyncTransforms();
        Vector2 size = new Vector2(Mathf.Max(0.01f, footprintSize.x), Mathf.Max(0.01f, footprintSize.y))
            + Vector2.one * (Mathf.Max(0f, clearancePadding) * 2f);
        var filter = new ContactFilter2D();
        filter.SetLayerMask(obstacleLayers);
        filter.useTriggers = false;
        foreach (var node in grid.nodes)
        {
            Vector2 center = (Vector3)node.position;
            bool clear = Physics2D.OverlapBox(center + footprintOffset, size, 0f, filter, overlaps) == 0;
            node.Walkable = clear;
            node.WalkableErosion = clear;
        }
        for (int z = 0; z < grid.depth; z++)
            for (int x = 0; x < grid.width; x++)
                grid.CalculateConnections(x, z);

        // Sweep each undirected edge once. This replaces the old half-cell
        // inflation, preserving narrow passages without allowing corner clipping.
        for (int z = 0; z < grid.depth; z++)
            for (int x = 0; x < grid.width; x++)
            {
                var node = grid.nodes[z * grid.width + x];
                if (!node.Walkable)
                    continue;
                for (int direction = 0; direction < 8; direction++)
                {
                    if (!node.HasConnectionInDirection(direction))
                        continue;
                    int nx = x + grid.neighbourXOffsets[direction];
                    int nz = z + grid.neighbourZOffsets[direction];
                    int otherIndex = nz * grid.width + nx;
                    if (otherIndex <= z * grid.width + x)
                        continue;
                    var other = grid.nodes[otherIndex];
                    Vector2 start = (Vector3)node.position;
                    Vector2 delta = (Vector3)other.position - (Vector3)node.position;
                    if (Physics2D.BoxCast(start + footprintOffset, size, 0f, delta.normalized,
                        filter, hits, delta.magnitude) == 0)
                        continue;
                    node.SetConnectionInternal(direction, false);
                    int reverse = direction < 4 ? (direction + 2) % 4 : (direction - 2) % 4 + 4;
                    other.SetConnectionInternal(reverse, false);
                }
            }
    }
}
