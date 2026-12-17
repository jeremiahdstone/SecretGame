using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(PlayerInput), typeof(Animator))]
[RequireComponent(typeof(PlayerFrogCarry))]
public class Movement : MonoBehaviour
{
    [SerializeField, Min(0f)] private float walkSpeed = 3f;
    [SerializeField, Min(1f)] private float sprintMultiplier = 1.75f;
    [SerializeField, Min(1f)] private float sprintAnimationMultiplier = 1.75f;
    [SerializeField, Range(0f, 0.95f)] private float movementDeadzone = 0.1f;
    [Header("Rear takedown")]
    [SerializeField, Min(0.1f)] private float attackRange = 1f;
    [SerializeField, Range(1f, 180f)] private float takedownRearAngle = 120f;
    [SerializeField, Min(0.1f)] private float attackDuration = 0.4f;
    [SerializeField, Min(0f)] private float attackHitDelay = 0.15f;
    [SerializeField, Min(0f)] private float attackCooldown = 0.6f;

    private static readonly int FacingX = Animator.StringToHash("FacingX");
    private static readonly int FacingY = Animator.StringToHash("FacingY");
    private static readonly int Moving = Animator.StringToHash("IsMoving");
    private static readonly int AnimationSpeed = Animator.StringToHash("AnimationSpeed");

    private Rigidbody2D body;
    private PlayerInput playerInput;
    private Animator animator;
    private InputAction moveAction;
    private InputAction sprintAction;
    private InputAction attackAction;
    private float attackRemaining;
    private float nextAttackTime;
    private bool attackHitApplied;
    private static readonly int Attacking = Animator.StringToHash("IsAttacking");
    private Vector2 facing = Vector2.down;

    public Vector2 MoveInput { get; private set; }
    public Vector2 FacingDirection => facing;
    public bool IsSprinting { get; private set; }
    public float CurrentSpeed => walkSpeed * (IsSprinting ? sprintMultiplier : 1f);

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        playerInput = GetComponent<PlayerInput>();
        animator = GetComponent<Animator>();
        body.gravityScale = 0f;
        body.constraints |= RigidbodyConstraints2D.FreezeRotation;
        if (GetComponent<PlayerFrogCarry>() == null)
            gameObject.AddComponent<PlayerFrogCarry>();
        FrogCollisionRules.RegisterCharacter(this);
    }

    private void OnEnable() => FrogCollisionRules.RegisterCharacter(this);
    private void OnDestroy() => FrogCollisionRules.UnregisterCharacter(this);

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
        if (attackRemaining > 0f)
        {
            attackRemaining = Mathf.Max(0f, attackRemaining - Time.deltaTime);
            if (!attackHitApplied && attackRemaining <= Mathf.Max(0f, attackDuration - attackHitDelay))
            {
                attackHitApplied = true;
                if (playerInput.inputIsActive && !playerInput.hasMissingRequiredDevices)
                    ApplyTakedown();
            }
            MoveInput = Vector2.zero;
            IsSprinting = false;
            UpdateAnimator();
            return;
        }
        // PlayerInput owns action maps and device pairing. Never enable the shared asset here.
        MoveInput = playerInput.inputIsActive && !playerInput.hasMissingRequiredDevices
            ? Vector2.ClampMagnitude(moveAction.ReadValue<Vector2>(), 1f)
            : Vector2.zero;

        if (MoveInput.sqrMagnitude <= movementDeadzone * movementDeadzone)
            MoveInput = Vector2.zero;

        IsSprinting = MoveInput != Vector2.zero && sprintAction.IsPressed();
        if (MoveInput != Vector2.zero)
        {
            // Cardinal facing prevents diagonal animation blends; ties keep the previous axis.
            float x = Mathf.Abs(MoveInput.x);
            float y = Mathf.Abs(MoveInput.y);
            bool horizontal = x > y || (Mathf.Approximately(x, y) && facing.x != 0f);
            facing = horizontal
                ? new Vector2(Mathf.Sign(MoveInput.x), 0f)
                : new Vector2(0f, Mathf.Sign(MoveInput.y));
        }

        if (playerInput.inputIsActive && !playerInput.hasMissingRequiredDevices &&
            attackAction != null && attackAction.WasPressedThisFrame() && Time.time >= nextAttackTime)
        {
            attackRemaining = attackDuration;
            nextAttackTime = Time.time + Mathf.Max(attackDuration, attackCooldown);
            attackHitApplied = false;
            MoveInput = Vector2.zero;
            IsSprinting = false;
        }
        UpdateAnimator();
    }

    private void ApplyTakedown()
    {
        StealthEnemyAI nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (var enemy in StealthEnemyAI.ActiveEnemies)
        {
            if (enemy == null || !enemy.CanBeTakenDown(body.position, facing, attackRange, takedownRearAngle))
                continue;
            float distance = ((Vector2)enemy.transform.position - body.position).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearest = enemy;
                nearestDistance = distance;
            }
        }
        if (nearest != null)
            nearest.Incapacitate();
    }

    private void FixedUpdate()
    {
        body.linearVelocity = MoveInput * CurrentSpeed;
    }

    private void OnDisable()
    {
        attackRemaining = 0f;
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
        animator.SetBool(Attacking, attackRemaining > 0f);
        // Only locomotion uses this parameter, so sprint never accelerates idle animations.
        animator.SetFloat(AnimationSpeed, IsSprinting ? sprintAnimationMultiplier : 1f);
    }
}
