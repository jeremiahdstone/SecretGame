using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent, RequireComponent(typeof(Carryable))]
public sealed class MailboxDeposit : MonoBehaviour
{
    [SerializeField] private Frog frog;
    [SerializeField] private Duck duck;

    private static readonly HashSet<MailboxDeposit> pending = new();
    private Carryable carryable;
    private RunData pendingRun;

    private void Awake() => carryable = GetComponent<Carryable>();
    private void OnEnable() => carryable.StateChanged += OnCarryStateChanged;

    private void OnDisable()
    {
        carryable.StateChanged -= OnCarryStateChanged;
        ClearPending();
    }

    public bool TryDeposit(Mailbox mailbox, PlayerCarry owner)
    {
        if (!isActiveAndEnabled || mailbox == null || !mailbox.isActiveAndEnabled ||
            !carryable.IsHeld || carryable.ReservationOwner != owner || (frog == null && duck == null) ||
            (duck != null && duck.IsHubResident))
            return false;

        var run = GameSession.instance?.CurrentRun;
        var depositor = owner.GetComponent<PlayerInput>();
        if (!carryable.BeginTransfer(owner, mailbox.ScheduleLanding(),
                () => isActiveAndEnabled && mailbox != null && mailbox.isActiveAndEnabled
                    ? mailbox.LandingPosition : (Vector3?)null,
                () =>
                {
                    if (duck != null)
                        mailbox.ReceiveDuck(duck, run, depositor);
                    else
                        mailbox.ReceiveFrog(frog, run, depositor);
                    gameObject.SetActive(false);
                    Destroy(gameObject);
                }))
            return false;
        pendingRun = run;
        pending.Add(this);
        return true;
    }

    internal static void CompletePending(RunData run)
    {
        foreach (var deposit in new List<MailboxDeposit>(pending))
            if (deposit != null && deposit.pendingRun == run)
                deposit.carryable.FinishTransfer();
    }

    private void OnCarryStateChanged(CarryState state)
    {
        if (state == CarryState.Grounded)
            ClearPending();
    }

    private void ClearPending()
    {
        pendingRun = null;
        pending.Remove(this);
    }
}
