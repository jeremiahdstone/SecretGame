using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInput), typeof(PlayerCarry), typeof(Movement))]
[DefaultExecutionOrder(110)]
public sealed class PlayerThrow : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float maxThrowDistance = 3f;
    [SerializeField, Min(0.05f)] private float throwDuration = 0.52f;
    [SerializeField, Min(0f)] private float arcHeight = 1.1f;
    [SerializeField] private float spinDegrees = 360f;
    [SerializeField, Range(0f, 0.4f)] private float squashIntensity = 0.14f;
    [SerializeField, Min(0.01f)] private float throwPoseDuration = 0.15f;

    private PlayerCarry carry;
    private Movement movement;
    private InputAction throwAction;

    private void Awake()
    {
        carry = GetComponent<PlayerCarry>();
        movement = GetComponent<Movement>();
    }

    private void Start() => throwAction = GetComponent<PlayerInput>().actions?.FindAction("Player/Throw");

    private void LateUpdate()
    {
        if (throwAction?.WasPressedThisFrame() != true || !carry.CanThrow)
            return;

        Vector2 direction = movement.MoveInput != Vector2.zero ? movement.MoveInput.normalized : movement.FacingDirection;
        var item = carry.Bottom;
        Physics2D.SyncTransforms();
        if (CarryPlacement.TryFindThrowLanding(item, carry.Self, carry.Position, direction, maxThrowDistance, out var landing) &&
            carry.TryThrowBottom(item, landing, throwDuration, arcHeight, spinDegrees, squashIntensity))
            movement.PlayThrow(direction, squashIntensity, throwPoseDuration);
    }
}
