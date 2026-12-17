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
    public enum State { Guarding, Patrolling, Chasing, Searching, Returning, InvestigatingSound, RetrievingFrog, Incapacitated, RescuingAlly }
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

    [Header("A* navigation")]
    [SerializeField, Min(0.05f)] private float repathInterval = 0.25f;
    [SerializeField, Min(0.01f)] private float destinationChangeDistance = 0.5f;
    [SerializeField, Min(0.01f)] private float pathWaypointDistance = 0.06f;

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
    [SerializeField, Min(0.05f)] private float nearDetectionTime = 0.6f;
    [Tooltip("Seconds of uninterrupted sight to detect a player at maximum range.")]
    [SerializeField, Min(0.05f)] private float farDetectionTime = 3f;
    [Tooltip("Suspicion lost per second when the player is out of sight.")]
    [SerializeField, Min(0.01f)] private float suspicionDecay = 0.5f;

    [Header("Alerted perception")]
    [SerializeField, Range(1f, 179f)] private float alertedVisionAngle = 150f;
    [SerializeField, Min(1f)] private float alertedVisionRangeMultiplier = 1.2f;
    [SerializeField, Min(0.05f)] private float alertedDetectionTime = 0.3f;
    [Tooltip("Brief interruptions keep the chase active, but never reveal hidden player movement.")]
    [SerializeField, Min(0f)] private float lostSightGracePeriod = 0.4f;
    [Tooltip("Extra vigilance after returning to the guard post or patrol.")]
    [SerializeField, Min(0f)] private float alertCooldown = 15f;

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
    private Seeker seeker;
    private Pathfinding.Path pendingPath;
    private Vector2 routeDestination;
    private int routeIndex;
    private float nextRepathTime;
    private bool hasDestination;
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
    public bool IsAlerted => CurrentState == State.Chasing || CurrentState == State.Searching || CurrentState == State.InvestigatingSound ||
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
    public IReadOnlyList<Vector2> SearchDestinations => searchPoints;
    public Vector2 SearchOrigin => searchOrigin;
    public Transform PlayerTarget { get => playerTarget; set => playerTarget = value; }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        groundCollider = GetComponent<Collider2D>();
        animator = GetComponent<Animator>();
        // RequireComponent also covers new enemies; this migrates existing scene instances.
        seeker = GetComponent<Seeker>();
        if (seeker == null)
            seeker = gameObject.AddComponent<Seeker>();
        // AI owns translation; dynamic player bodies must not shove the enemy off its route.
        // MoveToward's collider sweep still stops movement against the obstacle layers.
        body.bodyType = RigidbodyType2D.Kinematic;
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
        if (!activeEnemies.Contains(this))
            activeEnemies.Add(this);
        FrogCollisionRules.RegisterCharacter(this);
    }
    private void OnDestroy()
    {
        activeEnemies.Remove(this);
        FrogCollisionRules.UnregisterCharacter(this);
    }

    private void Start()
    {
        InitializeRoutine();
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
        float deltaTime = Time.fixedDeltaTime;
        if (CurrentState == State.Incapacitated)
        {
            UpdateIncapacitation(deltaTime);
            return;
        }
        alertRemaining = Mathf.Max(0f, alertRemaining - deltaTime);
        if (CurrentState == State.Chasing)
        {
            if (CanSee(trackedPlayer))
            {
                ObservePlayer(trackedPlayer);
                unseenTime = 0f;
            }
            else
            {
                unseenTime += deltaTime;
                if (unseenTime >= lostSightGracePeriod)
                    BeginSearch();
            }
        }
        else
        {
            UpdateSuspicion(deltaTime);
        }

        if (CurrentState != State.Chasing && CurrentState != State.RescuingAlly && Suspicion == 0f)
            TryNoticeDownedAlly();

        bool canNoticeFrog = CurrentState == State.Searching ||
            ((CurrentState == State.Guarding || CurrentState == State.Patrolling) && !IsAlerted);
        if (canNoticeFrog && Suspicion == 0f)
            TryNoticeEscapedFrog();

        Vector2 velocity;
        switch (CurrentState)
        {
            case State.Chasing:
                velocity = MoveToward(lastKnownPosition, chaseSpeed, chaseStopDistance);
                break;
            case State.Searching:
                velocity = Search(deltaTime);
                break;
            case State.Returning:
                velocity = ReturnToRoutine();
                break;
            case State.InvestigatingSound:
                velocity = InvestigateHeardSound(deltaTime);
                break;
            case State.RetrievingFrog:
                velocity = RetrieveFrog(deltaTime);
                break;
            case State.RescuingAlly:
                velocity = RescueAlly(deltaTime);
                break;
            case State.Patrolling:
                velocity = Patrol(deltaTime);
                break;
            default:
                velocity = MoveToward(guardPosition, patrolSpeed, arrivalDistance);
                if (Vector2.Distance(body.position, guardPosition) <= arrivalDistance + ArrivalTolerance)
                    facing = DirectionVector(guardDirection);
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
            Suspicion = Mathf.MoveTowards(Suspicion, 0f, suspicionDecay * deltaTime);
            if (Suspicion == 0f && CurrentState != State.Searching)
                trackedPlayer = null;
            return;
        }

        // Awareness belongs to one player; several players cannot combine their suspicion.
        if (trackedPlayer != visiblePlayer)
            Suspicion = 0f;
        float distance = Vector2.Distance(EyePosition, visiblePlayer.position);
        Suspicion = Mathf.Clamp01(Suspicion + deltaTime / DetectionTimeAtDistance(distance));
        ObservePlayer(visiblePlayer);
        if (Suspicion >= 1f)
        {
            ReleaseRescueTask();
            ReleaseFrogTask();
            ClearRoute();
            CurrentState = State.Chasing;
            ShowReaction(shockedReaction);
            alertRemaining = alertCooldown;
            unseenTime = 0f;
            waitingAtWaypoint = false;
            pauseRemaining = 0f;
            searchTimerStarted = false;
            searchPoints.Clear();
        }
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

    private Transform FindVisiblePlayer()
    {
        if (playerTarget != null)
            return CanSee(playerTarget) ? playerTarget : null;

        // Keep the suspected player while visible, avoiding resets when players cross paths.
        if (CanSee(trackedPlayer))
            return trackedPlayer;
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

    private Vector2 EyePosition => body != null
        ? body.position + eyeOffset : (Vector2)transform.position + eyeOffset;

    /// <summary>Tests range, the cardinal-facing cone, and solid line-of-sight blockers.</summary>
    public bool CanSee(Transform target)
    {
        if (target == null || !target.gameObject.activeInHierarchy ||
            target == transform || target.IsChildOf(transform))
            return false;
        Vector2 delta = (Vector2)target.position - EyePosition;
        float distance = delta.magnitude;
        Vector2 look = facing == Vector2.zero ? DirectionVector(guardDirection) : facing;
        float alignment = distance > 0.0001f ? Vector2.Dot(look, delta / distance) : 1f;
        bool inMainCone = distance <= EffectiveVisionRange &&
            alignment >= Mathf.Cos(EffectiveVisionAngle * 0.5f * Mathf.Deg2Rad);
        bool inCloseCone = closeVisionRange > 0f && distance <= closeVisionRange &&
            alignment >= Mathf.Cos(closeVisionAngle * 0.5f * Mathf.Deg2Rad);
        if (!inMainCone && !inCloseCone)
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
        if (IsAlerted)
            return alertedDetectionTime;
        return Mathf.Lerp(nearDetectionTime, farDetectionTime, Mathf.Clamp01(distance / visionRange));
    }

    private void BeginSearch()
    {
        BeginSearchAt(lastKnownPosition, lastKnownMovementDirection, searchDuration, searchRadius);
    }

    private void BeginSearchAt(Vector2 origin, Vector2 direction, float duration, float radius)
    {
        ClearRoute();
        CurrentState = State.Searching;
        Suspicion = 0f;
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
            if (Vector2.Distance(body.position, searchOrigin) <= arrivalDistance + ArrivalTolerance)
            {
                ClearRoute();
                searchTimerStarted = true;
                ChooseSearchPoints();
                BeginSearchPause();
                return Vector2.zero;
            }
            investigationRemaining -= deltaTime;
            if (investigationRemaining <= 0f)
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
        if (Vector2.Distance(body.position, destination) <= arrivalDistance + ArrivalTolerance || pointTravelRemaining <= 0f)
        {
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
        var originNode = astar.GetNearest(searchOrigin, constraint).node;
        if (originNode == null || !originNode.Walkable)
            return;
        Vector2 forward = searchDirection == Vector2.zero ? facing : searchDirection;
        for (int attempt = 0; attempt < searchPointCount * 24 && searchPoints.Count < searchPointCount; attempt++)
        {
            // Search the observed escape direction first; subsequent guesses fan out nearby.
            float angle = attempt == 0 ? 0f : Random.Range(-150f, 150f);
            Vector2 direction = Quaternion.Euler(0f, 0f, angle) * forward;
            float radius = currentSearchRadius * (attempt == 0 ? 0.7f : Random.Range(0.4f, 1f));
            var candidate = astar.GetNearest(searchOrigin + direction * radius, constraint).node;
            if (candidate == null || !candidate.Walkable || !PathUtilities.IsPathPossible(originNode, candidate))
                continue;
            Vector2 point = (Vector3)candidate.position;
            float anchorDistance = Vector2.Distance(point, searchOrigin);
            if (anchorDistance < Mathf.Min(0.5f, currentSearchRadius * 0.5f) || anchorDistance > currentSearchRadius)
                continue;
            bool alreadyChecked = false;
            foreach (var existing in searchPoints)
                if (Vector2.Distance(existing, point) < Mathf.Min(0.75f, currentSearchRadius * 0.5f))
                    alreadyChecked = true;
            if (!alreadyChecked)
                searchPoints.Add(point);
        }
    }

    private void FinishSearch()
    {
        ClearRoute();
        SelectClosestPatrolPoint();
        CurrentState = State.Returning;
        trackedPlayer = null;
        Suspicion = 0f;
        alertRemaining = alertCooldown;
        searchPoints.Clear();
    }

    private Vector2 ReturnToRoutine()
    {
        Vector2 destination = guardPosition;
        if (routine == Routine.Patrolling)
        {
            if (!EnsurePatrolPointSelected())
                return Vector2.zero;
            TryGetPatrolDestination(out destination);
        }
        if (Vector2.Distance(body.position, destination) <= arrivalDistance + ArrivalTolerance)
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
        int bestIndex = -1;
        float shortestLength = float.PositiveInfinity;
        Vector2 origin = body.position;
        // Queue independent queries: using the movement Seeker would cancel earlier candidates.
        for (int i = 0; i < patrolPoints.Length; i++)
            if (patrolPoints[i] != null)
                pendingPatrolCandidates++;
        for (int i = 0; i < patrolPoints.Length; i++)
        {
            if (patrolPoints[i] == null)
                continue;
            int index = i;
            Transform point = patrolPoints[i];
            Vector2 destination = point.position;
            var request = ABPath.Construct(origin, destination, path =>
            {
                if (this == null || version != patrolSelectionVersion)
                    return;
                // Reject failures and endpoints snapped away from the actual waypoint.
                var result = (ABPath)path;
                if (!path.error && path.CompleteState == PathCompleteState.Complete &&
                    point != null && patrolPoints != null && index < patrolPoints.Length &&
                    patrolPoints[index] == point &&
                    Vector2.Distance(result.endPoint, point.position) <= arrivalDistance + ArrivalTolerance)
                {
                    float length = path.GetTotalLength();
                    if (length < shortestLength || (length == shortestLength && index < bestIndex))
                    {
                        shortestLength = length;
                        bestIndex = index;
                    }
                }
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
            if (patrolPoints[patrolIndex] != null)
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
            return Vector2.zero;
        if (!TryGetPatrolDestination(out Vector2 destination))
        {
            CurrentState = State.Guarding;
            return Vector2.zero;
        }

        if (waitingAtWaypoint)
        {
            pauseRemaining -= deltaTime;
            if (pauseRemaining > 0f)
                return Vector2.zero;
            waitingAtWaypoint = false;
            patrolIndex = (patrolIndex + 1) % patrolPoints.Length;
            return Vector2.zero;
        }
        if (Vector2.Distance(body.position, destination) <= arrivalDistance + ArrivalTolerance)
        {
            waitingAtWaypoint = true;
            pauseRemaining = waypointPause;
            return Vector2.zero;
        }
        return MoveToward(destination, patrolSpeed, arrivalDistance);
    }

    private Vector2 MoveToward(Vector2 destination, float speed, float stoppingDistance)
    {
        Vector2 delta = destination - body.position;
        float distance = delta.magnitude;
        if (distance <= stoppingDistance + ArrivalTolerance)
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
        float travel = Mathf.Min(speed * Time.fixedDeltaTime, waypointDistance);
        if (finalWaypoint)
            travel = Mathf.Min(travel, Mathf.Max(0f, distance - stoppingDistance));
        var filter = new ContactFilter2D();
        filter.SetLayerMask(obstacleLayers);
        filter.useTriggers = false;
        groundCollider.Cast(direction, filter, movementHits, travel + obstaclePadding);
        foreach (var hit in movementHits)
        {
            if (FrogCollisionRules.IsFrog(hit.collider) || FrogCollisionRules.IsCharacter(hit.collider))
                continue;
            if (Vector2.Dot(hit.normal, direction) < 0f)
                travel = Mathf.Min(travel, Mathf.Max(0f, hit.distance - obstaclePadding));
        }
        return direction * (travel / Time.fixedDeltaTime);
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
        foreach (var graph in astar.graphs)
            if (graph != null && graph.name == "Stealth Enemy Navigation")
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
        if (path.error || path.vectorPath == null || path.vectorPath.Count == 0)
            return;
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
        nextRepathTime = 0f;
    }

    private void ResumeRoutine(bool selectPatrolPoint = true)
    {
        ClearRoute();
        if (selectPatrolPoint)
            SelectClosestPatrolPoint();
        waitingAtWaypoint = false;
        pauseRemaining = 0f;
        CurrentState = routine == Routine.Patrolling && patrolPoints != null && patrolPoints.Length > 0
            ? State.Patrolling : State.Guarding;
        Suspicion = 0f;
        trackedPlayer = null;
        unseenTime = 0f;
        searchTimerStarted = false;
        searchPoints.Clear();
    }

    private void UpdateAnimator(Vector2 velocity)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return;
        animator.SetFloat(FacingX, facing.x);
        animator.SetFloat(FacingY, facing.y);
        animator.SetBool(Moving, velocity.sqrMagnitude > 0.0001f);
        animator.SetBool(HoldingFrog, taskFrog != null && taskFrog.IsCarried && taskFrog.ReservationOwner == this);
        float speed = CurrentState == State.Chasing ? chaseSpeed
            : CurrentState == State.Searching || CurrentState == State.InvestigatingSound || CurrentState == State.RescuingAlly ? searchSpeed
            : CurrentState == State.RetrievingFrog ? (FrogPhase == FrogRetrievalPhase.Carrying ? frogCarrySpeed
                : FrogPhase == FrogRetrievalPhase.ReturningToPickup ? patrolSpeed : frogChaseSpeed)
            : patrolSpeed;
        animator.SetFloat(AnimationSpeed, patrolSpeed > 0f ? speed / patrolSpeed : 1f);
    }

    private void OnDisable()
    {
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
