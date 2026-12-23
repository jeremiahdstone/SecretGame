using System.Collections.Generic;
using Pathfinding;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public partial class StealthEnemyAI
{
    public enum FrogRetrievalPhase { None, Shocked, Pursuing, Carrying, ReturningToPickup, CheckingPickup }

    [Header("Sound investigation")]
    [SerializeField, Min(0.1f)] private float soundLookDuration = 2f;

    [Header("Reaction animations")]
    [SerializeField] private AnimationClip shockedReaction;
    [SerializeField] private AnimationClip questionReaction;
    [Tooltip("Offset above the visible detection meter or the enemy's head when the meter is hidden.")]
    [SerializeField] private Vector3 reactionOffset = new Vector3(0f, 0f, -0.02f);

    [Header("Escaped frogs")]
    [SerializeField] private bool retrieveEscapedFrogs = true;
    [SerializeField, Min(0f)] private float frogShockDuration = 1f;
    [SerializeField, Min(0.1f)] private float frogRecheckDuration = 3f;
    [SerializeField, Min(0f)] private float frogChaseSpeed = 3f;
    [SerializeField, Min(0f)] private float frogCarrySpeed = 1.6f;
    [SerializeField, Min(0.1f)] private float frogPickupDistance = 0.9f;
    [SerializeField, Min(0.1f)] private float frogTaskTimeout = 30f;
    [SerializeField] private Transform frogCarryPoint;
    [SerializeField] private Vector3 frogCarryOffset = new Vector3(0f, 0.85f, -0.05f);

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

    /// <summary>The future sound system calls this after deciding that a sound is audible.</summary>
    public bool HearSound(Vector2 position)
    {
        if (!isActiveAndEnabled || !Finite(position.x) || !Finite(position.y))
            return false;
        InitializeRoutine();
        if (CurrentState == State.Incapacitated || CurrentState == State.Chasing || CurrentState == State.Suspicious || IsDiving)
            return false;
        ReleaseRescueTask();
        ReleaseFrogTask();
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

    private void TryNoticeEscapedFrog()
    {
        if (!retrieveEscapedFrogs)
            return;
        FrogWander closest = null;
        float closestDistance = float.PositiveInfinity;
        foreach (var frog in FrogWander.ActiveFrogs)
        {
            if (frog == null || !frog.IsOutsideAssignedHabitat ||
                (frog.ReservationOwner != null && frog.ReservationOwner != this))
                continue;
            float distance = ((Vector2)frog.transform.position - body.position).sqrMagnitude;
            if (distance < closestDistance && CanSee(frog.transform))
            {
                closest = frog;
                closestDistance = distance;
            }
        }
        if (closest == null || !closest.TryReserve(this))
            return;
        taskFrog = closest;
        frogLastSeenPosition = closest.transform.position;
        frogShockRemaining = frogShockDuration;
        frogTaskRemaining = frogTaskTimeout;
        FrogPhase = FrogRetrievalPhase.Shocked;
        CurrentState = State.RetrievingFrog;
        waitingAtWaypoint = false;
        pauseRemaining = 0f;
        ClearRoute();
        FacePoint(frogLastSeenPosition);
        ShowFrogSurprise();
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
            taskFrog.ReservationOwner != this || frogTaskRemaining <= 0f)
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
                if (!taskFrog.TryCarry(frogCarryPoint, this))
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
            return MoveToward(frogLastSeenPosition, frogChaseSpeed,
                visible ? frogPickupDistance : arrivalDistance);
        }

        if (!taskFrog.IsCarried)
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
                taskFrog.PutDown(frogReturnPosition, this);
                taskFrog = null;
                frogReturnArea = null;
                frogReturnPlanned = false;
                FrogPhase = FrogRetrievalPhase.ReturningToPickup;
                frogTaskRemaining = frogTaskTimeout;
                ClearRoute();
                return Vector2.zero;
            }
            frogReturnPlanned = false;
            ClearRoute();
            return Vector2.zero;
        }
        return MoveToward(frogStandPosition, frogCarrySpeed, arrivalDistance);
    }

    private bool TryPlanFrogReturn()
    {
        var astar = AstarPath.active;
        if (astar == null || astar.isScanning || !taskFrog.WanderArea.TryGetPlacementBounds(
            taskFrog.GroundExtents + new Vector2(Mathf.Abs(taskFrog.GroundColliderOffset.x), Mathf.Abs(taskFrog.GroundColliderOffset.y)),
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
        Vector2 frogCenter = position + taskFrog.GroundColliderOffset;
        Vector2 frogExtents = taskFrog.GroundExtents + Vector2.one * obstaclePadding;
        Vector2 guardOffset = (Vector2)groundCollider.bounds.center - body.position;
        Vector2 separation = frogCenter - (guardPosition + guardOffset);
        Vector2 combined = frogExtents + (Vector2)groundCollider.bounds.extents;
        if (Mathf.Abs(separation.x) < combined.x && Mathf.Abs(separation.y) < combined.y)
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
        ReleaseFrogTask();
        ResumeRoutine();
        return Vector2.zero;
    }

    private void ReleaseFrogTask()
    {
        if (taskFrog != null)
        {
            if (taskFrog.IsCarried && taskFrog.ReservationOwner == this)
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
                taskFrog.PutDown(drop, this, false);
            }
            taskFrog.ReleaseReservation(this);
        }
        taskFrog = null;
        frogReturnArea = null;
        frogReturnPlanned = false;
        FrogPhase = FrogRetrievalPhase.None;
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

    public bool CanBeTakenDown(Vector2 attackerPosition, Vector2 attackerFacing, float range, float rearAngle)
    {
        // Pursuit includes committed dives and recovery; dodging behind is not a stealth takedown.
        if (!isActiveAndEnabled || CurrentState == State.Incapacitated ||
            CurrentState == State.Chasing || IsDiving || body == null)
            return false;
        Vector2 toAttacker = attackerPosition - body.position;
        if (toAttacker.sqrMagnitude > range * range || toAttacker.sqrMagnitude < 0.0001f)
            return false;
        Vector2 direction = toAttacker.normalized;
        if (Vector2.Dot(facing, direction) > -Mathf.Cos(rearAngle * 0.5f * Mathf.Deg2Rad) ||
            Vector2.Dot(attackerFacing, -direction) < 0.5f)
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
