using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public partial class StealthEnemyAI
{
    [Header("Dive attack")]
    [Tooltip("Chasing enemies dive at a visible player within this distance. Zero disables dives.")]
    [SerializeField, Min(0f)] private float diveRange = 2.5f;
    [Tooltip("Time spent chasing before a dive is allowed. Resets whenever pursuit ends.")]
    [SerializeField, Min(0f)] private float divePursuitDelay = 0.35f;
    [SerializeField, Min(0f)] private float diveSpeed = 6f;
    [SerializeField, Min(0f)] private float diveSlideSpeed = 3f;
    [SerializeField, Min(0f)] private float diveSlideDuration = 0.3f;
    [Tooltip("Seconds holding the faceplant after the landing slide, before standing up.")]
    [SerializeField, Min(0f)] private float diveRecoveryDuration = 0.8f;
    [Tooltip("Minimum chase time after getting up before another dive.")]
    [SerializeField, Min(0f)] private float diveCooldown = 1.5f;

    private readonly HashSet<PlayerFrogCarry> diveVictims = new HashSet<PlayerFrogCarry>();
    private readonly List<RaycastHit2D> diveHits = new List<RaycastHit2D>();
    private Vector2 diveDirection;
    private float diveElapsed;
    private float diveFlightDuration;
    private float diveClipLength;
    private float diveCooldownRemaining;
    private float pursuitElapsed;
    private int diveAnimationState;
    private bool diveBlocked;

    public bool IsDiving => CurrentState == State.Diving || CurrentState == State.Sliding ||
        CurrentState == State.RecoveringFromDive;

    private bool TryBeginDive()
    {
        if (CurrentState != State.Chasing || pursuitElapsed <= 0f || pursuitElapsed < divePursuitDelay ||
            diveRange <= 0f || diveCooldownRemaining > 0f || !CanSee(trackedPlayer))
            return false;
        Vector2 delta = (Vector2)trackedPlayer.position - body.position;
        if (delta.sqrMagnitude > diveRange * diveRange)
            return false;

        diveDirection = delta.sqrMagnitude > 0.0001f ? delta.normalized : facing;
        facing = Mathf.Abs(diveDirection.x) > Mathf.Abs(diveDirection.y)
            ? new Vector2(Mathf.Sign(diveDirection.x), 0f)
            : new Vector2(0f, Mathf.Sign(diveDirection.y));
        string clipName = facing.x > 0f ? "EnemyDiveRight" : facing.x < 0f ? "EnemyDiveLeft"
            : facing.y > 0f ? "EnemyDiveBack" : "EnemyDiveForward";
        diveAnimationState = Animator.StringToHash("Base Layer." + clipName);
        if (animator.runtimeAnimatorController == null || !animator.HasState(0, diveAnimationState))
            return false;
        AnimationClip clip = null;
        foreach (var candidate in animator.runtimeAnimatorController.animationClips)
            if (candidate.name == clipName)
            {
                clip = candidate;
                break;
            }
        if (clip == null)
            return false;

        diveClipLength = Mathf.Max(0.01f, clip.length);
        // Landing begins on frame six, rather than waiting an extra frame after the faceplant.
        diveFlightDuration = Mathf.Max(0.01f, diveClipLength - 1f / Mathf.Max(1f, clip.frameRate));
        diveElapsed = 0f;
        diveBlocked = false;
        diveVictims.Clear();
        ClearRoute();
        HideReaction();
        CurrentState = State.Diving;
        UpdateAnimator(Vector2.zero);
        SampleDiveAnimation(0f);
        footsteps.PlayNearby(2f, footsteps.Position, Random.Range(1.22f, 1.42f));
        return true;
    }

    private void UpdateDive(float deltaTime)
    {
        // Preserve sightings while committed, but never steer the dive toward new positions.
        if (CanSee(trackedPlayer))
        {
            Suspicion = 1f;
            ObservePlayer(trackedPlayer);
            unseenTime = 0f;
        }
        else if (HasWitnessedBushExit(trackedPlayer))
        {
            Suspicion = 1f;
            unseenTime = 0f;
        }
        else
        {
            DecaySuspicion(deltaTime);
            unseenTime += deltaTime;
        }

        float slideEnd = diveFlightDuration + diveSlideDuration;
        float recoveryEnd = slideEnd + diveRecoveryDuration;
        float nextTime = Mathf.Min(diveElapsed + deltaTime, recoveryEnd);
        float flightTime = Mathf.Max(0f, Mathf.Min(nextTime, diveFlightDuration) - diveElapsed);
        float slideStart = Mathf.Clamp(diveElapsed - diveFlightDuration, 0f, diveSlideDuration);
        float slideStop = Mathf.Clamp(nextTime - diveFlightDuration, 0f, diveSlideDuration);
        // Integrate a linearly decelerating slide, including a tick that straddles landing.
        float slideTravel = diveSlideDuration > 0f
            ? diveSlideSpeed * (slideStop - slideStart) * (1f - (slideStart + slideStop) / (2f * diveSlideDuration)) : 0f;
        float travel = diveBlocked ? 0f : (diveSpeed * flightTime + slideTravel) * EnemySpeedMultiplier;
        Vector2 displacement = SweepMovement(diveDirection, travel);
        bool wasBlocked = diveBlocked;
        if (displacement.magnitude + 0.0001f < travel)
            diveBlocked = true;
        if (!wasBlocked && diveElapsed < slideEnd)
            displacement = diveDirection * HitPlayersDuringDive(displacement.magnitude);
        body.linearVelocity = displacement / deltaTime;

        if (diveElapsed < diveFlightDuration && nextTime >= diveFlightDuration && diveSlideDuration > 0f)
            reactionAudio.PlayNearby(gameplaySounds?.SlideLand, 0.17f, body.position + displacement);

        diveElapsed = nextTime;
        SampleDiveAnimation(Mathf.Min(diveElapsed, diveFlightDuration));
        CurrentState = diveElapsed < diveFlightDuration ? State.Diving
            : diveElapsed < slideEnd ? State.Sliding : State.RecoveringFromDive;
        if (diveElapsed < recoveryEnd)
            return;

        body.linearVelocity = Vector2.zero;
        EndDiveAnimation();
        diveCooldownRemaining = diveCooldown;
        CurrentState = State.Chasing;
        // Give pursuit its full grace window after the committed attack and recovery.
        unseenTime = 0f;
        if (trackedPlayer == null || !trackedPlayer.gameObject.activeInHierarchy)
            BeginSearch();
        UpdateAnimator(Vector2.zero);
    }

    private float HitPlayersDuringDive(float travel)
    {
        // Shape queries also detect players whose physical collisions with enemies are ignored.
        Bounds bounds = groundCollider.bounds;
        var filter = new ContactFilter2D { useTriggers = false };
        Physics2D.BoxCast(bounds.center, bounds.size, 0f, diveDirection, filter, diveHits, travel);
        PlayerFrogCarry victim = null;
        float contactDistance = travel;
        foreach (var hit in diveHits)
        {
            var carry = hit.collider.GetComponentInParent<PlayerFrogCarry>();
            if (carry != null && carry.isActiveAndEnabled && !diveVictims.Contains(carry) &&
                hit.distance <= contactDistance)
            {
                victim = carry;
                contactDistance = hit.distance;
            }
        }
        if (victim == null)
            return travel;

        // Clamp this very physics step to the first contact, then cancel all remaining travel.
        // The landing/recovery animation still finishes while the enemy stays at the impact.
        diveBlocked = true;
        diveVictims.Add(victim);
        Vector2 hitPosition = body.position + diveDirection * contactDistance;
        reactionAudio.PlayNearby(gameplaySounds?.PlayerHit, 0.2f, hitPosition);
        reactionAudio.PlayNearby(gameplaySounds?.AttackHit, 0.1f, hitPosition);
        var movement = victim.GetComponent<Movement>();
        if (movement != null)
            movement.ApplyHitJolt(diveDirection);
        victim.DropHalfFromHit(diveDirection);
        GameSession.instance?.RecordPlayerTackle(victim.GetComponent<PlayerInput>()?.playerIndex ?? -1);
        return Mathf.Max(0f, contactDistance - obstaclePadding);
    }

    private void SampleDiveAnimation(float seconds)
    {
        // Dive states have zero playback speed: the physics clock samples all six frames,
        // then keeps the final sprite throughout sliding and recovery.
        animator.Play(diveAnimationState, 0, seconds / diveClipLength);
        animator.Update(0f);
    }

    private void EndDiveAnimation()
    {
        diveVictims.Clear();
        if (animator != null && animator.runtimeAnimatorController != null && animator.HasState(0, AwakeIdleState))
        {
            animator.Play(AwakeIdleState, 0, 0f);
            animator.Update(0f);
        }
    }
}
