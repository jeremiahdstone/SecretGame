using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent, RequireComponent(typeof(Collider2D))]
public sealed class Mailbox : MonoBehaviour
{
    [SerializeField] private Transform visual;
    [SerializeField] private Transform landingPoint;
    [SerializeField, Min(0.1f)] private float interactionRange = 0.8f;
    [SerializeField, Min(0.05f)] private float flightDuration = 0.36f;
    [SerializeField, Min(0.05f)] private float landingInterval = 0.12f;

    private static readonly List<Mailbox> active = new List<Mailbox>();
    internal static IReadOnlyList<Mailbox> ActiveMailboxes => active;
    private Collider2D mailboxCollider;
    private Vector3 restPosition;
    private Vector3 restScale;
    private Tween bounce;
    private float nextLandingTime;

    internal Transform Visual => visual != null ? visual : transform;
    internal Vector3 LandingPosition => landingPoint != null ? landingPoint.position : transform.position;
    internal float ScheduleLanding()
    {
        float now = Time.time;
        float landingTime = Mathf.Max(now + flightDuration, nextLandingTime);
        nextLandingTime = landingTime + landingInterval;
        return landingTime - now;
    }

    private void Awake()
    {
        mailboxCollider = GetComponent<Collider2D>();
        if (visual == null) return;
        restPosition = visual.localPosition;
        restScale = visual.localScale;
    }

    private void OnEnable() => active.Add(this);

    private void OnDisable()
    {
        active.Remove(this);
        bounce?.Kill();
        bounce = null;
        nextLandingTime = 0f;
        if (visual == null) return;
        visual.localPosition = restPosition;
        visual.localScale = restScale;
    }

    internal static Mailbox FindNearest(Vector2 origin)
    {
        Mailbox nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (var mailbox in active)
        {
            Vector2 target = mailbox.mailboxCollider.ClosestPoint(origin);
            float distance = (target - origin).sqrMagnitude;
            if (distance > mailbox.interactionRange * mailbox.interactionRange || distance >= nearestDistance ||
                !CarryPlacement.CanReach(origin, target, Physics2D.DefaultRaycastLayers, mailbox.mailboxCollider))
                continue;
            nearest = mailbox;
            nearestDistance = distance;
        }
        return nearest;
    }

    internal void ReceiveFrog(Frog frog, RunData run, PlayerInput depositor = null)
    {
        run?.RecordDeposit(frog, depositor != null ? depositor.playerIndex : -1);
        if (run != null && run == GameSession.instance?.CurrentRun && GameSession.RecordFrogCapture(frog))
            NewToadNotifications.Notify(depositor, frog);
        Bounce();
    }

    internal void Interact(PlayerCarry carrier)
    {
        UIAudio.PlayBigPress();
        bool launched = false;
        for (int i = carrier.Count - 1; i >= 0; i--)
        {
            var item = carrier.Items[i];
            if (item == null || !item.TryGetComponent<MailboxDeposit>(out var deposit) ||
                !deposit.TryDeposit(this, carrier))
                continue;
            carrier.RemoveReleased(item);
            launched = true;
        }
        if (!launched)
            Bounce();
    }

    internal void ReceiveDuck(Duck duck, RunData run, PlayerInput depositor)
    {
        if (duck != null && !duck.IsHubResident && run == GameSession.instance?.CurrentRun &&
            run?.Result == null && DuckCatalog.Discover(duck))
            NewToadNotifications.Notify(depositor, duck);
        Bounce();
    }

    internal void Bounce()
    {
        if (visual == null) return;
        bounce?.Kill();
        bounce = DOTween.Sequence()
            .Append(visual.DOScale(Vector3.Scale(restScale, new Vector3(1.15f, 0.83f, 1f)), 0.045f))
            .Join(visual.DOLocalMoveY(restPosition.y, 0.045f))
            .Append(visual.DOScale(Vector3.Scale(restScale, new Vector3(0.92f, 1.14f, 1f)), 0.075f))
            .Join(visual.DOLocalMoveY(restPosition.y + 0.10f, 0.075f).SetEase(Ease.OutQuad))
            .Append(visual.DOScale(restScale, 0.13f).SetEase(Ease.OutQuad))
            .Join(visual.DOLocalMoveY(restPosition.y, 0.13f).SetEase(Ease.InQuad))
            .OnComplete(() => bounce = null);
    }
}
