using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Interact to hop into cover, then interact again to hop onto clear ground.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Collider2D))]
public sealed class BushHideout : MonoBehaviour
{
    [SerializeField] private Transform visual;
    [SerializeField] private bool canShare = true;
    [SerializeField, Min(0.1f)] private float interactionRange = 1.5f;
    [SerializeField] private Vector2 hidingOffset = new Vector2(0f, 0.25f);
    [SerializeField, Min(0.1f)] private float exitDistance = 1.1f;
    [SerializeField, Min(0.05f)] private float hopDuration = 0.36f;
    [SerializeField, Min(0f)] private float hopHeight = 0.5f;
    [SerializeField] private GameplaySounds gameplaySounds;

    private static readonly List<BushHideout> Active = new();
    private static readonly Dictionary<PlayerInput, Occupant> Occupants = new();
    private static readonly int JumpState = Animator.StringToHash("Base Layer.Jump");
    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private readonly List<Occupant> occupants = new();
    private readonly List<Collider2D> overlaps = new();
    private readonly List<RaycastHit2D> hits = new();
    private Collider2D bushCollider;
    private Vector3 restScale;
    private Quaternion restRotation;
    private SpriteRenderer bushSprite;
    private Tween squash;
    private NearbyAudio rustleAudio;

    private sealed class Occupant
    {
        internal BushHideout Bush;
        internal PlayerInput Player;
        internal Movement Movement;
        internal Rigidbody2D Body;
        internal Animator Animator;
        internal Vector3 EntryPosition;
        internal Vector2 Footprint, ColliderOffset, ExitPosition;
        internal bool WasSimulated, MovementWasEnabled, Hidden, Transitioning, Exiting;
        internal Sequence Hop;
        internal readonly List<(Renderer renderer, bool enabled)> Renderers = new();
    }

    public bool CanShare => canShare;
    public int OccupantCount => occupants.Count;
    public Vector2 InvestigationPosition => (Vector2)transform.position + hidingOffset;
    public float GroundRadius => bushCollider.bounds.extents.magnitude;
    internal Vector3 StrugglePromptPosition => new Vector3(visual.position.x,
        bushSprite != null ? bushSprite.bounds.max.y : bushCollider.bounds.max.y, visual.position.z);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry()
    {
        Active.Clear();
        Occupants.Clear();
    }

    private void Awake()
    {
        bushCollider = GetComponent<Collider2D>();
        if (visual == null) visual = transform.Find("Visual");
        if (visual == null) visual = transform;
        restScale = visual.localScale;
        restRotation = visual.localRotation;
        bushSprite = visual.GetComponent<SpriteRenderer>();
        rustleAudio = new NearbyAudio(transform, gameplaySounds != null ? gameplaySounds.Output : null);
    }

    private void OnEnable() => Active.Add(this);

    internal static BushHideout Current(PlayerInput player) =>
        player != null && Occupants.TryGetValue(player, out var occupant) ? occupant.Bush : null;

    internal static bool IsTransitioning(PlayerInput player) =>
        player != null && Occupants.TryGetValue(player, out var occupant) && occupant.Transitioning;

    public static bool IsHidden(Transform target)
    {
        var player = target != null ? target.GetComponentInParent<PlayerInput>() : null;
        return player != null && Occupants.TryGetValue(player, out var occupant) && occupant.Hidden;
    }

    internal static bool IsExiting(Transform target)
    {
        var player = target != null ? target.GetComponentInParent<PlayerInput>() : null;
        return player != null && Occupants.TryGetValue(player, out var occupant) && occupant.Exiting && !occupant.Hidden;
    }

    private void RecordEntryWitnesses(Occupant occupant, bool starting = false)
    {
        if (occupant.Player == null) return;
        foreach (var enemy in StealthEnemyAI.ActiveEnemies)
            if (enemy != null)
            {
                if (starting) enemy.BeginWitnessingBushEntry(occupant.Player.transform, this);
                else enemy.WitnessBushEntry(occupant.Player.transform, this);
            }
    }

    private void NotifyHidden(Occupant occupant)
    {
        if (occupant.Player == null) return;
        foreach (var enemy in StealthEnemyAI.ActiveEnemies)
            if (enemy != null) enemy.PlayerHiddenInBush(occupant.Player.transform, this);
    }

    private void NotifyExit(Occupant occupant)
    {
        if (occupant.Player == null) return;
        foreach (var enemy in StealthEnemyAI.ActiveEnemies)
            if (enemy != null) enemy.PlayerExitingBush(occupant.Player.transform, this);
    }

    internal static BushHideout FindTarget(PlayerInput player, Vector2 origin)
    {
        if (player == null || FadeHandler.IsTransitioning) return null;
        if (Occupants.TryGetValue(player, out var occupant))
            return occupant.Transitioning ? null : occupant.Bush;
        BushHideout nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (var bush in Active)
        {
            if (bush.gameObject.scene != player.gameObject.scene || (!bush.canShare && bush.occupants.Count > 0))
                continue;
            float distance = ((Vector2)bush.transform.position - origin).sqrMagnitude;
            if (distance >= nearestDistance || distance > bush.interactionRange * bush.interactionRange ||
                !CarryPlacement.CanReach(origin, bush.transform.position, Physics2D.DefaultRaycastLayers, bush.bushCollider))
                continue;
            nearest = bush;
            nearestDistance = distance;
        }
        return nearest;
    }

    internal void Interact(PlayerInput player, PlayerCarry carry)
    {
        if (player == null || !player.inputIsActive || FadeHandler.IsTransitioning) return;
        if (Occupants.TryGetValue(player, out var occupant))
        {
            if (occupant.Bush == this && !occupant.Transitioning) Exit(occupant);
            return;
        }
        var movement = player.GetComponent<Movement>();
        var body = player.GetComponent<Rigidbody2D>();
        var collider = player.GetComponent<Collider2D>();
        if (movement == null || !movement.enabled || movement.IsHitReacting || body == null || collider == null ||
            FindTarget(player, body.position) != this)
            return;

        occupant = new Occupant
        {
            Bush = this, Player = player, Movement = movement, Body = body,
            Animator = player.GetComponent<Animator>(), EntryPosition = player.transform.position,
            WasSimulated = body.simulated, MovementWasEnabled = movement.enabled,
            Footprint = (Vector2)collider.bounds.size + Vector2.one * 0.06f,
            ColliderOffset = (Vector2)collider.bounds.center - body.position, Transitioning = true
        };
        occupants.Add(occupant);
        Occupants.Add(player, occupant); // Reserve capacity before starting the hop.
        RecordEntryWitnesses(occupant, starting: true);
        movement.enabled = false;
        SaveRenderers(player, occupant);
        SaveStackRenderers(carry, occupant);
        body.linearVelocity = Vector2.zero;
        body.simulated = false;
        PlayState(occupant, JumpState);
        Vector3 landing = transform.position + (Vector3)hidingOffset;
        landing.z = occupant.EntryPosition.z;
        occupant.Hop = DOTween.Sequence()
            .Append(Hop(occupant, occupant.EntryPosition, landing, entering: true))
            .OnComplete(() =>
            {
                occupant.Hop = null;
                occupant.Hidden = true;
                occupant.Transitioning = false;
                PlayState(occupant, IdleState);
                SetVisible(occupant, false);
                Pulse();
                rustleAudio.PlayNearby(gameplaySounds?.BushEnter, 0.15f, InvestigationPosition);
                NotifyHidden(occupant);
            });
    }

    private static void SaveStackRenderers(PlayerCarry carry, Occupant occupant)
    {
        // Carried items stay outside the carrier's Transform hierarchy.
        foreach (var item in carry.Items)
        {
            if (item == null)
                continue;
            SaveRenderers(item, occupant);
            if (item.NestedStack != null)
                SaveStackRenderers(item.NestedStack, occupant);
        }
    }

    private static void SaveRenderers(Component source, Occupant occupant)
    {
        var prompts = source.GetComponent<PlayerInteractionPrompts>();
        var item = source.GetComponent<Carryable>();
        foreach (var renderer in source.GetComponentsInChildren<Renderer>(true))
            if ((prompts == null || !prompts.OwnsRenderer(renderer)) &&
                (item == null || !item.IsMotionRenderer(renderer)))
                occupant.Renderers.Add((renderer, renderer.enabled));
    }

    internal bool TryReleasePassenger(PlayerInput hidingCarrier, Carryable passenger, PlayerCarry owner, Vector2 direction)
    {
        if (!Occupants.TryGetValue(hidingCarrier, out var occupant) || occupant.Bush != this)
            return false;
        Vector2 footprint = passenger.GroundExtents * 2f + Vector2.one * 0.06f;
        if (!TryFindExit(footprint, passenger.GroundColliderOffset, direction, passenger.GetComponent<Rigidbody2D>(),
                passenger, out var destination) ||
            !passenger.PutDown(destination, owner, animate: true, duration: hopDuration, height: hopHeight))
            return false;

        owner.RemoveReleased(passenger);
        RestorePassengerRenderers(occupant, passenger);
        ForestPaletteShadow.MarkDirty();
        rustleAudio.PlayNearby(gameplaySounds?.BushExit, 0.15f, InvestigationPosition);
        return true;
    }

    private static void RestorePassengerRenderers(Occupant occupant, Carryable passenger)
    {
        for (int i = occupant.Renderers.Count - 1; i >= 0; i--)
        {
            var (renderer, enabled) = occupant.Renderers[i];
            if (renderer == null || !renderer.transform.IsChildOf(passenger.transform))
                continue;
            renderer.enabled = enabled;
            occupant.Renderers.RemoveAt(i);
        }
        if (passenger.NestedStack != null)
            foreach (var item in passenger.NestedStack.Items)
                if (item != null)
                    RestorePassengerRenderers(occupant, item);
    }

    private Tween Hop(Occupant occupant, Vector3 start, Vector3 end, bool entering = false) =>
        DOVirtual.Float(0f, 1f, hopDuration, progress =>
        {
            if (occupant.Player != null)
            {
                occupant.Player.transform.position = CarryPlacement.HopPosition(start, end, progress, hopHeight);
                if (entering) RecordEntryWitnesses(occupant);
            }
        }).SetEase(Ease.Linear);

    internal bool CanBeInvestigatedFrom(Vector2 origin, LayerMask layers) =>
        CarryPlacement.CanReach(origin, InvestigationPosition, layers, bushCollider);

    internal bool TryForceOut(Transform player, Vector2 enemyPosition)
    {
        var input = player != null ? player.GetComponentInParent<PlayerInput>() : null;
        if (!isActiveAndEnabled || FadeHandler.IsTransitioning || input == null ||
            !Occupants.TryGetValue(input, out var occupant) || occupant.Bush != this ||
            !occupant.Hidden || occupant.Transitioning)
            return false;
        // Prefer a safe hop away from the guard. Held Move input still lets the
        // player choose another clear direction, just like a voluntary exit.
        return Exit(occupant, InvestigationPosition - enemyPosition);
    }

    private bool Exit(Occupant occupant, Vector2 preferredDirection = default)
    {
        Pulse();
        if (!TryFindExit(occupant, preferredDirection, out Vector2 destination)) return false;
        rustleAudio.PlayNearby(gameplaySounds?.BushExit, 0.15f, InvestigationPosition);
        occupant.ExitPosition = destination;
        occupant.Exiting = occupant.Transitioning = true;
        Vector3 start = occupant.Player.transform.position;
        Vector3 end = new Vector3(destination.x, destination.y, occupant.EntryPosition.z);
        occupant.Hop = DOTween.Sequence()
            .AppendInterval(0.075f)
            .AppendCallback(() =>
            {
                occupant.Hidden = false;
                SetVisible(occupant, true);
                occupant.Movement.FaceDirection(end - start);
                PlayState(occupant, JumpState);
                NotifyExit(occupant);
            })
            .Append(Hop(occupant, start, end))
            .OnComplete(() =>
            {
                occupant.Hop = null;
                Release(occupant, destination);
            });
        return true;
    }

    private bool TryFindExit(Occupant occupant, Vector2 preferredDirection, out Vector2 destination)
    {
        Vector2 direction = (Vector2)occupant.EntryPosition - InvestigationPosition;
        if (preferredDirection != Vector2.zero) direction = preferredDirection;
        Vector2 inputDirection = occupant.Movement.ReadMoveInput();
        if (inputDirection != Vector2.zero) direction = inputDirection;
        return TryFindExit(occupant.Footprint, occupant.ColliderOffset, direction, occupant.Body,
            occupant.Player.GetComponent<Carryable>(), out destination);
    }

    private bool TryFindExit(Vector2 footprint, Vector2 colliderOffset, Vector2 direction, Rigidbody2D body,
        Carryable item, out Vector2 destination)
    {
        Vector2 center = InvestigationPosition;
        direction = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.down;
        for (int i = 0; i < 16; i++)
        {
            int step = i / 2;
            float angle = step == 0 ? 0f : (step + 1) / 2 * 45f * (step % 2 == 0 ? -1f : 1f);
            Vector2 candidate = center + (Vector2)(Quaternion.Euler(0f, 0f, angle) * direction) *
                (Mathf.Max(exitDistance, bushCollider.bounds.extents.magnitude + footprint.magnitude * 0.5f + 0.1f) + i % 2 * 0.4f);
            if (!CanLand(footprint, colliderOffset, body, item, center, candidate)) continue;
            destination = candidate;
            return true;
        }
        destination = default;
        return false;
    }

    private bool CanLand(Vector2 footprint, Vector2 colliderOffset, Rigidbody2D body, Carryable item,
        Vector2 origin, Vector2 destination)
    {
        Vector2 center = destination + colliderOffset;
        if (item != null && CarryPlacement.LandingIsReserved(item, center, footprint * 0.5f))
            return false;
        foreach (var other in Occupants.Values)
        {
            if (other.Body == body || !other.Exiting) continue;
            Vector2 delta = center - other.ExitPosition - other.ColliderOffset;
            Vector2 size = (footprint + other.Footprint) * 0.5f;
            if (Mathf.Abs(delta.x) < size.x && Mathf.Abs(delta.y) < size.y) return false;
        }
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(Physics2D.DefaultRaycastLayers);
        Physics2D.OverlapBox(center, footprint, 0f, filter, overlaps);
        foreach (var hit in overlaps)
            if (!FrogCollisionRules.IsFrog(hit) && hit.attachedRigidbody != body)
                return false;
        Vector2 travel = destination - origin;
        Physics2D.BoxCast(origin + colliderOffset, footprint, 0f,
            travel.normalized, filter, hits, travel.magnitude);
        foreach (var hit in hits)
            if (hit.collider != bushCollider && !FrogCollisionRules.IsCharacter(hit.collider) &&
                !FrogCollisionRules.IsFrog(hit.collider))
                return false;
        return true;
    }

    internal void PlayStruggleFeedback(float degrees)
    {
        Pulse(degrees);
        rustleAudio.PlayNearby(gameplaySounds?.BushEnter, 0.15f, InvestigationPosition);
    }

    private void Pulse(float degrees = 0f)
    {
        squash?.Kill();
        visual.localScale = restScale;
        if (visual != transform)
            visual.localRotation = restRotation;
        var pulse = DOTween.Sequence()
            .Append(visual.DOScale(Vector3.Scale(restScale, new Vector3(1.13f, 0.83f, 1f)), 0.075f).SetEase(Ease.OutQuad))
            .Append(visual.DOScale(Vector3.Scale(restScale, new Vector3(0.96f, 1.08f, 1f)), 0.1f).SetEase(Ease.OutQuad))
            .Append(visual.DOScale(restScale, 0.12f).SetEase(Ease.OutCubic));
        if (visual != transform && degrees != 0f)
            pulse.Insert(0f, visual.DOPunchRotation(Vector3.forward * degrees, 0.295f, 4));
        squash = pulse;
    }

    private static void SetVisible(Occupant occupant, bool visible)
    {
        foreach (var (renderer, enabled) in occupant.Renderers)
            if (renderer != null) renderer.enabled = visible && enabled;
        ForestPaletteShadow.MarkDirty();
    }

    private static void PlayState(Occupant occupant, int state)
    {
        if (occupant.Animator == null || !occupant.Animator.isActiveAndEnabled || !occupant.Animator.HasState(0, state)) return;
        occupant.Animator.Play(state, 0, 0f);
        occupant.Animator.Update(0f);
    }

    internal static void ReleasePlayer(PlayerInput player)
    {
        if (player != null && Occupants.TryGetValue(player, out var occupant))
            occupant.Bush.Release(occupant, occupant.EntryPosition);
    }

    private void Release(Occupant occupant, Vector2 position)
    {
        occupant.Hop?.Kill();
        occupant.Hop = null;
        occupants.Remove(occupant);
        Occupants.Remove(occupant.Player);
        SetVisible(occupant, true);
        if (occupant.Player == null) return;
        occupant.Player.transform.position = new Vector3(position.x, position.y, occupant.EntryPosition.z);
        if (occupant.Body != null)
        {
            occupant.Body.position = position;
            occupant.Body.simulated = occupant.WasSimulated;
            occupant.Body.linearVelocity = Vector2.zero;
        }
        PlayState(occupant, IdleState);
        if (occupant.Movement != null)
        {
            occupant.Movement.enabled = occupant.MovementWasEnabled;
            FrogCollisionRules.RegisterCharacter(occupant.Movement);
        }
        NotifyExit(occupant);
    }

    private void LateUpdate()
    {
        for (int i = occupants.Count - 1; i >= 0; i--)
        {
            var occupant = occupants[i];
            if (occupant.Player == null || !occupant.Player.isActiveAndEnabled)
                Release(occupant, occupant.EntryPosition);
        }
    }

    private void OnDisable()
    {
        Active.Remove(this);
        squash?.Kill();
        if (visual != null) visual.localScale = restScale;
        if (visual != null && visual != transform) visual.localRotation = restRotation;
        while (occupants.Count > 0)
        {
            var occupant = occupants[occupants.Count - 1];
            Release(occupant, occupant.EntryPosition);
        }
    }
}
