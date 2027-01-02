using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(PlayerInput), typeof(Animator))]
[RequireComponent(typeof(PlayerCarry))]
public class Movement : MonoBehaviour
{
    [SerializeField, Min(0f)] private float walkSpeed = 3f;
    [SerializeField, Min(1f)] private float sprintMultiplier = 1.75f;
    [SerializeField, Min(1f)] private float sprintAnimationMultiplier = 1.75f;
    [SerializeField, Range(0f, 0.95f)] private float movementDeadzone = 0.1f;
    [Tooltip("Fraction of the remaining walk and sprint speed lost per unit of carried weight.")]
    [SerializeField, Range(0f, 0.5f)] private float slowdownPerFrog = 0.12f;

    [Header("Run particles")]
    [SerializeField] private ParticleSystem runParticlePrefab;
    [SerializeField] private Transform runParticleFeet;
    private CharacterRunParticles runParticles;

    [Header("Footsteps")]
    [SerializeField] private FootstepSounds footstepSounds;
    private CharacterFootsteps footsteps;

    [Header("Attack sounds")]
    [SerializeField] private GameplaySounds gameplaySounds;
    private NearbyAudio attackAudio;

    [Header("Rear takedown")]
    [SerializeField, Min(0.1f)] private float attackRange = 1f;
    [SerializeField, Range(1f, 180f)] private float takedownRearAngle = 180f;
    [Tooltip("Seconds a previously in-range enemy remains eligible after leaving attack range.")]
    [SerializeField, Min(0f)] private float takedownRangeGracePeriod = 0.3f;
    [Tooltip("Maximum extra reach during the grace period. Rear position, walls, and enemy state are still checked.")]
    [SerializeField, Min(0f)] private float takedownGraceDistance = 0.5f;
    [SerializeField, Min(0.1f)] private float attackDuration = 0.4f;
    [SerializeField, Min(0f)] private float attackHitDelay = 0.15f;
    [SerializeField, Min(0f)] private float attackCooldown = 0.6f;

    [Header("Hit reaction")]
    [Tooltip("Initial knockback speed when an enemy dive connects.")]
    [SerializeField, Min(0f)] private float hitJoltSpeed = 4.5f;
    [Tooltip("Time for the initial knockback to slow to a stop.")]
    [SerializeField, Min(0f)] private float hitJoltDuration = 0.18f;
    [Tooltip("Seconds without movement, attacks, pickup, or drop after a hit.")]
    [SerializeField, Min(0f)] private float hitStunDuration = 1f;
    [SerializeField, Min(0f)] private float hitWobbleDuration = 0.75f;
    [SerializeField, Range(0f, 30f)] private float hitWobbleDegrees = 8f;
    [SerializeField, Min(1)] private int hitWobbleVibrato = 4;

    private static readonly int FacingX = Animator.StringToHash("FacingX");
    private static readonly int FacingY = Animator.StringToHash("FacingY");
    private static readonly int Moving = Animator.StringToHash("IsMoving");
    private static readonly int AnimationSpeed = Animator.StringToHash("AnimationSpeed");

    private Rigidbody2D body;
    private PlayerInput playerInput;
    private Animator animator;
    private PlayerCarry carry;
    private Carryable carryable;
    private InputAction moveAction;
    private InputAction sprintAction;
    private InputAction attackAction;
    private float attackRemaining;
    private float nextAttackTime;
    private bool attackHitApplied;
    private bool attackSucceeded;
    private bool attackAnimationLastFrameReached;
    private bool attackHitSoundPlayed;
    private readonly Dictionary<StealthEnemyAI, float> takedownLastInRange = new Dictionary<StealthEnemyAI, float>();
    private static readonly int Attacking = Animator.StringToHash("IsAttacking");
    private static readonly int AttackState = Animator.StringToHash("Base Layer.Attack");
    private Vector2 facing = Vector2.down;
    private Vector2 hitJoltDirection;
    private float hitJoltRemaining;
    private float hitStunRemaining;
    private Tween hitShakeTween;
    private SpriteRenderer playerSprite;
    private SpriteRenderer shakeSprite;
    private bool spriteWasHidden;
    private bool usingShakeSprite;
    private Tween throwPose;
    private float animatorSpeedBeforeThrow;

    public Vector2 MoveInput { get; private set; }
    public Vector2 FacingDirection => facing;
    public bool IsSprinting { get; private set; }
    public bool IsStunned => hitStunRemaining > 0f;
    public bool IsHitReacting => IsStunned || hitJoltRemaining > 0f;
    public bool IsAttacking => attackRemaining > 0f;
    public bool CanStartAttack => isActiveAndEnabled && !IsHitReacting && !IsTransported && throwPose == null &&
        (attackRemaining > 0f || Time.time >= nextAttackTime);
    public float HitWobbleAngle => usingShakeSprite && shakeSprite != null
        ? Mathf.DeltaAngle(0f, shakeSprite.transform.localEulerAngles.z) : 0f;
    internal bool IsTransported => carryable != null && !carryable.IsGrounded;
    private float CarrySpeedMultiplier => carry == null ? 1f : Mathf.Pow(1f - slowdownPerFrog,
        carry.StackWeight(GameSession.instance?.CurrentRun?.IgnoreToadCarrySlowdown == true));
    public float CurrentSpeed => walkSpeed * (IsSprinting ? sprintMultiplier : 1f) * CarrySpeedMultiplier;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        playerInput = GetComponent<PlayerInput>();
        animator = GetComponent<Animator>();
        playerSprite = GetComponent<SpriteRenderer>();
        runParticles = new CharacterRunParticles(transform, playerSprite, runParticlePrefab, runParticleFeet);
        footsteps = new CharacterFootsteps(transform, runParticleFeet, footstepSounds);
        attackAudio = new NearbyAudio(transform, gameplaySounds != null ? gameplaySounds.Output : null);
        body.gravityScale = 0f;
        body.constraints |= RigidbodyConstraints2D.FreezeRotation;
        carry = GetComponent<PlayerCarry>();
        carryable = GetComponent<Carryable>();
        if (carryable != null)
            carryable.StateChanged += OnCarryStateChanged;
        FrogCollisionRules.RegisterCharacter(this);
    }

    private void OnEnable() => FrogCollisionRules.RegisterCharacter(this);
    private void OnDestroy()
    {
        if (carryable != null)
            carryable.StateChanged -= OnCarryStateChanged;
        FrogCollisionRules.UnregisterCharacter(this);
    }

    private void Start()
    {
        // Resolve after PlayerInput.OnEnable has created this player's private action copy.
        if (playerInput.actions == null)
        {
            Debug.LogError("Assign an input action asset to this player's PlayerInput.", this);
            enabled = false;
            return;
        }

        moveAction = playerInput.actions.FindAction("Player/Move", true);
        sprintAction = playerInput.actions.FindAction("Player/Sprint", true);
        attackAction = playerInput.actions.FindAction("Player/Attack");
        UpdateAnimator();
    }

    private void Update()
    {
        if (DeveloperConsole.BlocksInput || IsTransported || IsHitReacting || FadeHandler.IsTransitioning || (GameMenu.BlocksGameplay || CustomizeMenu.BlocksGameplay(playerInput)) || PlayerMapOverlay.BlocksGameplay(playerInput))
        {
            MoveInput = Vector2.zero;
            IsSprinting = false;
            UpdateAnimator();
            return;
        }
        // PlayerInput owns action maps and device pairing. Never enable the shared asset here.
        if (OutfitPodium.BlocksGameplay(playerInput))
        {
            IsSprinting = false;
            attackRemaining = 0f;
            MoveInput = OutfitPodium.WalkInput(playerInput, body.position, CurrentSpeed, Time.deltaTime);
            UpdateAnimator();
            return;
        }
        MoveInput = ReadMoveInput();

        IsSprinting = MoveInput != Vector2.zero && sprintAction.IsPressed();
        if (MoveInput != Vector2.zero)
        {
            FaceDirection(MoveInput);
        }

        // Remember opportunities every frame, including during the attack wind-up,
        // even when this player has no interaction-prompt component.
        FindTakedownTarget();

        if (throwPose == null && playerInput.inputIsActive && !playerInput.hasMissingRequiredDevices &&
            attackAction != null && attackAction.WasPressedThisFrame() &&
            (attackRemaining > 0f || Time.time >= nextAttackTime))
        {
            attackRemaining = attackDuration;
            nextAttackTime = Time.time + Mathf.Max(attackDuration, attackCooldown);
            attackHitApplied = false;
            attackSucceeded = false;
            attackAnimationLastFrameReached = false;
            attackHitSoundPlayed = false;
            attackAudio.Play(gameplaySounds?.AttackWhoosh, 0.05f, Random.Range(0.8f, 1.3f));
            UpdateAnimator();
            if (animator.runtimeAnimatorController != null && animator.HasState(0, AttackState))
            {
                // Explicitly replay only on a new press; the bool transition must not loop itself.
                animator.Play(AttackState, 0, 0f);
                animator.Update(0f);
            }
        }
        else if (attackRemaining > 0f)
        {
            attackRemaining = Mathf.Max(0f, attackRemaining - Time.deltaTime);
            if (!attackHitApplied && attackRemaining <= Mathf.Max(0f, attackDuration - attackHitDelay))
            {
                attackHitApplied = true;
                if (playerInput.inputIsActive && !playerInput.hasMissingRequiredDevices)
                    ApplyTakedown();
            }
        }
        UpdateAnimator();
    }

    // Also used while Movement is disabled inside a bush. PlayerInput still owns
    // the action and paired devices; reading it never enables or remaps bindings.
    internal Vector2 ReadMoveInput()
    {
        if (DeveloperConsole.BlocksInput || IsTransported || !playerInput.inputIsActive || playerInput.hasMissingRequiredDevices || (GameMenu.BlocksGameplay || CustomizeMenu.BlocksGameplay(playerInput)) ||
            PlayerMapOverlay.BlocksGameplay(playerInput) || OutfitPodium.BlocksGameplay(playerInput)) return Vector2.zero;
        var action = moveAction ?? playerInput.actions?.FindAction("Player/Move");
        Vector2 value = action != null ? Vector2.ClampMagnitude(action.ReadValue<Vector2>(), 1f) : Vector2.zero;
        return value.sqrMagnitude > movementDeadzone * movementDeadzone ? value : Vector2.zero;
    }

    internal void FaceDirection(Vector2 direction)
    {
        if (direction == Vector2.zero) return;
        float x = Mathf.Abs(direction.x);
        float y = Mathf.Abs(direction.y);
        bool horizontal = x > y || (Mathf.Approximately(x, y) && facing.x != 0f);
        facing = horizontal ? new Vector2(Mathf.Sign(direction.x), 0f) : new Vector2(0f, Mathf.Sign(direction.y));
        UpdateAnimator();
    }

    private void ApplyTakedown()
    {
        var nearest = FindTakedownTarget();
        if (nearest == null || !nearest.isActiveAndEnabled ||
            nearest.CurrentState == StealthEnemyAI.State.Incapacitated)
            return;

        nearest.Incapacitate();
        attackSucceeded = nearest.isActiveAndEnabled &&
            nearest.CurrentState == StealthEnemyAI.State.Incapacitated;
        TryPlayAttackHitSound();
    }

    private void OnAttackAnimationLastFrame()
    {
        if (!isActiveAndEnabled || attackRemaining <= 0f)
            return;

        attackAnimationLastFrameReached = true;
        TryPlayAttackHitSound();
    }

    private void TryPlayAttackHitSound()
    {
        if (!attackSucceeded || !attackAnimationLastFrameReached || attackHitSoundPlayed)
            return;

        attackHitSoundPlayed = true;
        attackAudio.Play(gameplaySounds?.AttackHit, 0.1f);
    }

    /// <summary>The same eligible target used by attacks and their button prompt.</summary>
    public StealthEnemyAI FindTakedownTarget()
    {
        if (!isActiveAndEnabled || IsHitReacting || IsTransported)
            return null;
        StealthEnemyAI nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (var enemy in StealthEnemyAI.ActiveEnemies)
        {
            if (enemy == null)
                continue;
            if (enemy.CanBeTakenDown(body.position, facing, attackRange, takedownRearAngle, transform))
                takedownLastInRange[enemy] = Time.time;
            else if (!takedownLastInRange.TryGetValue(enemy, out float lastInRange) ||
                Time.time - lastInRange > takedownRangeGracePeriod ||
                !enemy.CanBeTakenDown(body.position, facing, attackRange + takedownGraceDistance, takedownRearAngle, transform))
            {
                takedownLastInRange.Remove(enemy);
                continue;
            }
            float distance = ((Vector2)enemy.transform.position - body.position).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearest = enemy;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    /// <summary>Recoils, wobbles, and briefly stuns the player, cancelling the current attack.</summary>
    public void ApplyHitJolt(Vector2 direction)
    {
        if (!isActiveAndEnabled || IsTransported)
            return;
        StopThrowPose();
        carryable?.CancelSquash();
        hitJoltDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : -facing;
        hitJoltRemaining = hitJoltSpeed > 0f ? hitJoltDuration : 0f;
        hitStunRemaining = Mathf.Max(hitStunRemaining, hitStunDuration);
        attackRemaining = 0f;
        MoveInput = Vector2.zero;
        IsSprinting = false;
        body.linearVelocity = hitJoltRemaining > 0f ? hitJoltDirection * hitJoltSpeed : Vector2.zero;
        UpdateAnimator();
        StartHitShake();
    }

    public Vector3 HitVisualPosition(Vector3 position)
    {
        Vector3 local = transform.InverseTransformPoint(position);
        return transform.TransformPoint(Quaternion.Euler(0f, 0f, HitWobbleAngle) * local);
    }

    private void OnCarryStateChanged(CarryState state)
    {
        if (state == CarryState.Grounded)
        {
            FrogCollisionRules.RegisterCharacter(this);
            return;
        }
        MoveInput = Vector2.zero;
        IsSprinting = false;
        attackRemaining = 0f;
        hitJoltRemaining = 0f;
        hitStunRemaining = 0f;
        StopThrowPose();
        StopHitShake();
        UpdateAnimator();
    }

    internal void PlayThrow(Vector2 direction, float intensity, float poseDuration)
    {
        StopHitShake();
        FaceDirection(direction);
        attackAudio.Play(gameplaySounds?.AttackWhoosh, 0.05f, 0.8f);
        carryable?.PlaySquash(intensity);
        if (animator.runtimeAnimatorController == null || !animator.HasState(0, AttackState))
            return;
        StopThrowPose();
        animator.SetBool(Attacking, true);
        animator.Play(AttackState, 0, 0f);
        animator.Update(0f);
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length > 0)
        {
            var attackClip = clips[0].clip;
            animator.Play(AttackState, 0, 1f / (attackClip.length * attackClip.frameRate));
            animator.Update(0f);
        }
        animatorSpeedBeforeThrow = animator.speed;
        animator.speed = 0f;
        throwPose = DOVirtual.DelayedCall(poseDuration, StopThrowPose, ignoreTimeScale: false).SetTarget(this);
    }

    private void StopThrowPose()
    {
        if (throwPose == null)
            return;
        throwPose.Kill();
        throwPose = null;
        if (animator != null)
            animator.speed = animatorSpeedBeforeThrow;
        UpdateAnimator();
    }

    private void StartHitShake()
    {
        StopHitShake();
        if (playerSprite == null || hitWobbleDuration <= 0f || hitWobbleDegrees <= 0f)
            return;
        if (shakeSprite == null)
        {
            // The animator and Rigidbody2D share the root. Render a temporary copy so
            // the shake can move the art without disturbing physics or animated sprites.
            var visual = new GameObject("Hit Wobble Visual");
            visual.layer = gameObject.layer;
            visual.transform.SetParent(transform, false);
            shakeSprite = visual.AddComponent<SpriteRenderer>();
        }
        spriteWasHidden = playerSprite.forceRenderingOff;
        usingShakeSprite = true;
        playerSprite.forceRenderingOff = true;
        SyncShakeSprite();
        hitShakeTween = shakeSprite.transform.DOPunchRotation(new Vector3(0f, 0f, hitWobbleDegrees),
                hitWobbleDuration, hitWobbleVibrato, 0.8f)
            .SetEase(Ease.Linear)
            .SetTarget(this)
            .OnComplete(() =>
            {
                hitShakeTween = null;
                StopHitShake();
            });
    }

    private void LateUpdate()
    {
        runParticles?.Update(IsSprinting && !IsHitReacting);
        if (hitShakeTween != null)
            SyncShakeSprite();
    }

    private void OnFootstep(AnimationEvent step)
    {
        if (!isActiveAndEnabled || IsTransported || throwPose != null || IsHitReacting || IsAttacking || MoveInput == Vector2.zero ||
            body.linearVelocity.sqrMagnitude <= 0.0001f || !footsteps.ShouldPlay(step))
            return;

        footsteps.Play(IsSprinting ? 0.65f : 0.45f);
        if (IsSprinting)
            StealthEnemyAI.NotifyNearbySound(gameObject.scene, footsteps.Position);
    }

    private void SyncShakeSprite()
    {
        // Animator sprite changes remain authoritative while the visual copy is shaking.
        shakeSprite.sprite = playerSprite.sprite;
        shakeSprite.color = playerSprite.color;
        shakeSprite.flipX = playerSprite.flipX;
        shakeSprite.flipY = playerSprite.flipY;
        shakeSprite.sharedMaterials = playerSprite.sharedMaterials;
        shakeSprite.sortingLayerID = playerSprite.sortingLayerID;
        shakeSprite.sortingOrder = playerSprite.sortingOrder;
        shakeSprite.spriteSortPoint = playerSprite.spriteSortPoint;
        shakeSprite.maskInteraction = playerSprite.maskInteraction;
        shakeSprite.drawMode = playerSprite.drawMode;
        shakeSprite.size = playerSprite.size;
        shakeSprite.enabled = playerSprite.enabled && !spriteWasHidden;
    }

    private void StopHitShake()
    {
        if (hitShakeTween != null)
            hitShakeTween.Kill(false);
        hitShakeTween = null;
        if (shakeSprite != null)
        {
            shakeSprite.enabled = false;
            shakeSprite.transform.localPosition = Vector3.zero;
            shakeSprite.transform.localRotation = Quaternion.identity;
            if (usingShakeSprite && playerSprite != null)
                playerSprite.forceRenderingOff = spriteWasHidden;
        }
        usingShakeSprite = false;
    }

    private void FixedUpdate()
    {
        if (IsTransported)
            return;
        if (DeveloperConsole.BlocksInput || FadeHandler.IsTransitioning || (GameMenu.BlocksGameplay || CustomizeMenu.BlocksGameplay(playerInput)))
        {
            body.linearVelocity = Vector2.zero;
            return;
        }
        hitStunRemaining = Mathf.Max(0f, hitStunRemaining - Time.fixedDeltaTime);
        if (hitJoltRemaining > 0f)
        {
            float remaining = Mathf.Max(0f, hitJoltRemaining - Time.fixedDeltaTime);
            // Average the decaying speed over this tick, including a partial final tick.
            float travel = hitJoltSpeed * (hitJoltRemaining * hitJoltRemaining - remaining * remaining)
                / (2f * hitJoltDuration);
            body.linearVelocity = hitJoltDirection * (travel / Time.fixedDeltaTime);
            hitJoltRemaining = remaining;
            return;
        }
        if (!IsStunned && OutfitPodium.BlocksGameplay(playerInput))
        {
            IsSprinting = false;
            MoveInput = OutfitPodium.WalkInput(playerInput, body.position, CurrentSpeed, Time.fixedDeltaTime);
            UpdateAnimator();
        }
        body.linearVelocity = IsStunned || PlayerMapOverlay.BlocksGameplay(playerInput) ? Vector2.zero : MoveInput * CurrentSpeed;
    }

    private void OnDisable()
    {
        runParticles?.Clear();
        takedownLastInRange.Clear();
        StopThrowPose();
        StopHitShake();
        attackRemaining = 0f;
        hitJoltRemaining = 0f;
        hitStunRemaining = 0f;
        MoveInput = Vector2.zero;
        IsSprinting = false;
        if (body != null)
            body.linearVelocity = Vector2.zero;
        UpdateAnimator();
    }

    private void UpdateAnimator()
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return;

        animator.SetFloat(FacingX, facing.x);
        animator.SetFloat(FacingY, facing.y);
        animator.SetBool(Moving, MoveInput != Vector2.zero);
        animator.SetBool(Attacking, attackRemaining > 0f || throwPose != null);
        // Only locomotion uses this parameter, so sprint never accelerates idle animations.
        animator.SetFloat(AnimationSpeed, (IsSprinting ? sprintAnimationMultiplier : 1f) * CarrySpeedMultiplier);
    }
}

/// <summary>Foot dust shared by the existing player and NPC components.</summary>
internal sealed class CharacterRunParticles
{
    private readonly Transform character;
    private readonly SpriteRenderer characterSprite;
    private readonly ParticleSystem prefab;
    private readonly Transform feet;
    private ParticleSystem effect;
    private ParticleSystemRenderer[] renderers;
    private Vector3 previousPosition;
    private bool emitting;

    internal CharacterRunParticles(Transform character, SpriteRenderer sprite, ParticleSystem prefab, Transform feet)
    {
        this.character = character;
        characterSprite = sprite;
        this.prefab = prefab;
        this.feet = feet;
        previousPosition = character.position;
    }

    internal void Update(bool running)
    {
        Vector2 travel = character.position - previousPosition;
        previousPosition = character.position;
        bool shouldEmit = running && Time.deltaTime > 0f && travel.sqrMagnitude > 0.000001f &&
            !FadeHandler.IsTransitioning && !GameMenu.BlocksGameplay;
        if (shouldEmit && effect == null && prefab != null)
        {
            effect = Object.Instantiate(prefab, character, false);
            effect.name = "Run Particles";
            foreach (var system in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = system.main;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.useUnscaledTime = false;
                main.stopAction = ParticleSystemStopAction.None;
            }
            renderers = effect.GetComponentsInChildren<ParticleSystemRenderer>(true);
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        if (effect == null) return;
        effect.transform.position = feet != null ? feet.position : character.position;
        if (characterSprite != null)
            foreach (var renderer in renderers)
            {
                renderer.sortingLayerID = characterSprite.sortingLayerID;
                renderer.sortingOrder = characterSprite.sortingOrder - 1;
            }
        if (shouldEmit == emitting) return;
        emitting = shouldEmit;
        if (emitting) effect.Play(true);
        else effect.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    internal void Clear()
    {
        emitting = false;
        previousPosition = character.position;
        if (effect != null) effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }
}
