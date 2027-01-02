using System.Collections.Generic;
using UnityEngine;

/// <summary>Random ground-plane hops with a separate visual arc and pauses between hops.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(Carryable))]
public partial class FrogWander : MonoBehaviour
{
    private const float HopSoundVolume = 0.25f;
    private const float TakeoffPitch = 1.5f;
    private const float LandingPitch = 1f;

    [SerializeField] private FrogWanderArea wanderArea;
    [SerializeField] private Transform visual;
    [SerializeField] private Vector2 hopDistance = new Vector2(0.5f, 1f);
    [SerializeField] private Vector2 hopDuration = new Vector2(0.25f, 0.4f);
    [SerializeField] private Vector2 idleDuration = new Vector2(0.6f, 1.8f);
    [SerializeField, Min(0f)] private float hopHeight = 0.2f;
    [SerializeField] private LayerMask obstacleLayers = ~0;
    [SerializeField, Min(0.001f)] private float obstaclePadding = 0.03f;
    [SerializeField] private FootstepSounds footstepSounds;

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
    public Carryable Carry { get; private set; }
    public bool IsHopping { get; private set; }
    public FrogWanderArea WanderArea { get => wanderArea; set => wanderArea = value; }
    public static IReadOnlyList<FrogWander> ActiveFrogs => activeFrogs;
    public bool IsDuck => duck != null;
    public bool IsOutsideAssignedHabitat => wanderArea != null && Carry.IsGrounded &&
        !wanderArea.Contains(body.position);

    private void LateUpdate() => UpdateRibbit();

    private void CarryStateChanged(CarryState state)
    {
        if (state == CarryState.Held || state == CarryState.Thrown)
            HideRibbitReaction();
        if (state == CarryState.Held)
            FinishHop();
        else if (state == CarryState.Grounded)
        {
            idleRemaining = Random.Range(idleDuration.x, idleDuration.y);
            FrogCollisionRules.RegisterFrog(this);
        }
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        duck = GetComponent<Duck>();
        if (duck != null) duck.ApplyAppearance();
        Carry = GetComponent<Carryable>();
        Carry.CatchableInFlight = duck == null;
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
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name.EndsWith(duck != null ? "Walk" : "Jump", System.StringComparison.OrdinalIgnoreCase))
                    jumpClipLength = Mathf.Max(clip.length, 0.001f);
        }
    }

    private void OnEnable()
    {
        Carry.StateChanged += CarryStateChanged;
        if (!IsDuck) activeFrogs.Add(this);
        FrogCollisionRules.RegisterFrog(this);
        idleRemaining = Random.Range(idleDuration.x, idleDuration.y);
        if (ribbitSound != null && ribbitReaction != null)
            ScheduleRibbit(staggerStart: true);
    }

    private void FixedUpdate()
    {
        if (!Carry.IsGrounded || GameSession.BlocksRoundGameplay)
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
        Carry.StateChanged -= CarryStateChanged;
        activeFrogs.Remove(this);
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
