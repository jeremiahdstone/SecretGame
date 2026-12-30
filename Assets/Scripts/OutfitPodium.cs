using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Per-player outfit inspection without opening a shop or pausing other players.</summary>
[DefaultExecutionOrder(-200), DisallowMultipleComponent, RequireComponent(typeof(Collider2D))]
public sealed class OutfitPodium : MonoBehaviour
{
    [SerializeField] private SpriteRenderer outfit;
    [SerializeField] private bool showLockedOutfit;
    [SerializeField] private CharacterId displayCharacter;
    [SerializeField, Min(0.1f)] private float interactionRange = 0.9f;
    [SerializeField, Min(0.1f)] private float inspectionOrthographicSize = 1.35f;
    [SerializeField, Min(0f)] private float maximumStepBack = 1.5f;
    [SerializeField, Min(0f)] private float outfitClearance = 0.125f;

    private static readonly List<OutfitPodium> Active = new();
    private static readonly Dictionary<PlayerInput, Inspection> Inspections = new();
    private static readonly Dictionary<PlayerInput, int> ClosedFrames = new();
    private readonly List<Inspection> viewers = new();
    private readonly List<RaycastHit2D> hits = new();
    private Collider2D podiumCollider;
    private Transform focusPoint;

    private sealed class Inspection
    {
        internal OutfitPodium Podium;
        internal PlayerInput Player;
        internal Movement Movement;
        internal LevelCameraRig Cameras;
        internal InputAction Cancel, Interact;
        internal bool CancelWasEnabled, AcceptingCancel;
        internal int OpenedFrame;
        internal Vector2 WalkDestination;
        internal float WalkDeadline;
    }

    public static bool IsInspecting(PlayerInput player) => player != null && Inspections.ContainsKey(player);

    // Cancel can share a binding with Drop, Attack, Pause, or Map. Consume its closing frame.
    internal static bool BlocksGameplay(PlayerInput player) => IsInspecting(player) ||
        (player != null && ClosedFrames.TryGetValue(player, out int frame) && frame == Time.frameCount);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry()
    {
        Active.Clear();
        Inspections.Clear();
        ClosedFrames.Clear();
    }

    private void Awake()
    {
        podiumCollider = GetComponent<Collider2D>();
        if (outfit == null) outfit = transform.Find("Outfit")?.GetComponent<SpriteRenderer>();
        focusPoint = new GameObject("Outfit Camera Focus").transform;
        focusPoint.SetParent(transform, false);
        UpdateFocusPoint();
    }

    private void UpdateFocusPoint()
    {
        Vector3 center = outfit != null ? outfit.bounds.center : transform.position;
        center.z = transform.position.z;
        focusPoint.position = center;
    }

    private void Start()
    {
        if (!showLockedOutfit || outfit == null) return;
        var manager = PlayerInputManager.instance;
        if (manager == null || !manager.playerPrefab.TryGetComponent<PlayerCharacter>(out var catalog)) return;
        outfit.sprite = catalog.PickLockedOutfit(displayCharacter);
        outfit.sharedMaterial = catalog.PaletteFor(displayCharacter);
        UpdateFocusPoint();
    }

    private void OnEnable() => Active.Add(this);

    internal static OutfitPodium FindTarget(PlayerInput player, Vector2 origin)
    {
        if (player == null || BlocksGameplay(player) || GameMenu.BlocksGameplay || FadeHandler.IsTransitioning ||
            LocalMultiplayer.IsChoosingCharacter || PlayerMapOverlay.BlocksGameplay(player) || BushHideout.Current(player) != null)
            return null;
        OutfitPodium nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (var podium in Active)
        {
            if (podium.gameObject.scene != player.gameObject.scene || !podium.podiumCollider.enabled ||
                (podium.showLockedOutfit && (podium.outfit == null || podium.outfit.sprite == null))) continue;
            Vector2 point = podium.podiumCollider.ClosestPoint(origin);
            float distance = (point - origin).sqrMagnitude;
            if (distance >= nearestDistance || distance > podium.interactionRange * podium.interactionRange ||
                !FrogPlacement.CanReach(origin, point, Physics2D.DefaultRaycastLayers, podium.podiumCollider)) continue;
            nearest = podium;
            nearestDistance = distance;
        }
        return nearest;
    }

    internal void Interact(PlayerInput player)
    {
        if (player == null || !player.isActiveAndEnabled || !player.inputIsActive || player.hasMissingRequiredDevices) return;
        var movement = player.GetComponent<Movement>();
        var body = player.GetComponent<Rigidbody2D>();
        var cancel = player.actions?.FindAction("UI/Cancel");
        if (movement == null || !movement.isActiveAndEnabled || movement.IsHitReacting || movement.IsAttacking ||
            body == null || cancel == null || FindTarget(player, body.position) != this) return;
        LevelCameraRig cameras = null;
        foreach (var rig in FindObjectsByType<LevelCameraRig>(FindObjectsSortMode.None))
            if (rig.gameObject.scene == player.gameObject.scene) { cameras = rig; break; }
        UpdateFocusPoint();
        if (cameras == null || !cameras.FocusOn(player, focusPoint, inspectionOrthographicSize)) return;

        var inspection = new Inspection
        {
            Podium = this, Player = player, Movement = movement, Cameras = cameras, Cancel = cancel,
            Interact = player.actions.FindAction("Player/Interact"), CancelWasEnabled = cancel.enabled,
            OpenedFrame = Time.frameCount, WalkDestination = FindViewingPosition(player, body),
            WalkDeadline = Time.time + 1.25f
        };
        Inspections.Add(player, inspection);
        viewers.Add(inspection);
        body.linearVelocity = Vector2.zero;
        movement.FaceDirection((Vector2)focusPoint.position - body.position);
        cancel.Enable();
    }

    private void Update()
    {
        UpdateFocusPoint();
        for (int i = viewers.Count - 1; i >= 0; i--)
        {
            var view = viewers[i];
            if (view.Player == null || !view.Player.isActiveAndEnabled || !view.Player.inputIsActive ||
                view.Player.hasMissingRequiredDevices || view.Movement == null || !view.Movement.isActiveAndEnabled ||
                view.Movement.IsHitReacting || view.Cameras == null || !view.Cameras.isActiveAndEnabled ||
                FadeHandler.IsTransitioning || LocalMultiplayer.IsChoosingCharacter)
            {
                Close(view);
                continue;
            }
            if (GameMenu.BlocksGameplay) continue;
            if (!view.AcceptingCancel)
            {
                // Opening and cancelling may share a control; wait for the opening press to release.
                view.AcceptingCancel = Time.frameCount > view.OpenedFrame &&
                    !view.Cancel.IsPressed() && view.Interact?.IsPressed() != true;
                continue;
            }
            if (view.Cancel.WasPressedThisFrame()) Close(view);
        }
    }

    internal static Vector2 WalkInput(PlayerInput player, Vector2 position, float speed, float deltaTime)
    {
        if (player == null || !Inspections.TryGetValue(player, out var view)) return Vector2.zero;
        view.Movement.FaceDirection((Vector2)view.Podium.focusPoint.position - position);
        Vector2 delta = view.WalkDestination - position;
        return Time.time >= view.WalkDeadline || delta.sqrMagnitude < 0.0016f || speed <= 0f || deltaTime <= 0f
            ? Vector2.zero : Vector2.ClampMagnitude(delta / (speed * deltaTime), 1f);
    }

    private Vector2 FindViewingPosition(PlayerInput player, Rigidbody2D body)
    {
        var sprite = player.GetComponent<SpriteRenderer>();
        if (outfit == null || sprite == null || maximumStepBack <= 0f) return body.position;
        Bounds display = outfit.bounds;
        Bounds person = sprite.bounds;
        // Only move a player whose sprite covers the outfit from the front.
        if (body.position.y > transform.position.y || person.max.x < display.min.x || person.min.x > display.max.x ||
            person.max.y < display.min.y || person.min.y > display.max.y) return body.position;

        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(Physics2D.GetLayerCollisionMask(player.gameObject.layer));
        Vector2 best = body.position;
        float bestClearance = 0f;
        // Step back first, with side steps available when scenery blocks the way.
        for (int i = 0; i < 3; i++)
        {
            Vector2 direction = i == 0 ? Vector2.down : i == 1 ? Vector2.left : Vector2.right;
            float needed = (i == 0 ? person.max.y - display.min.y : i == 1
                ? person.max.x - display.min.x : display.max.x - person.min.x) + outfitClearance;
            float distance = Mathf.Min(needed, maximumStepBack);
            body.Cast(direction, filter, hits, distance);
            foreach (var hit in hits)
                if (!hit.collider.transform.IsChildOf(player.transform) && Vector2.Dot(hit.normal, direction) < -0.01f)
                    distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - 0.03f));
            if (distance >= needed - 0.01f) return body.position + direction * distance;
            if (distance / needed <= bestClearance) continue;
            bestClearance = distance / needed;
            best = body.position + direction * distance;
        }
        return best;
    }

    internal static void ReleasePlayer(PlayerInput player)
    {
        if (player == null) return;
        if (Inspections.TryGetValue(player, out var view)) view.Podium.Close(view);
        ClosedFrames.Remove(player);
    }

    private void Close(Inspection view)
    {
        Inspections.Remove(view.Player);
        viewers.Remove(view);
        if (view.Player != null)
        {
            ClosedFrames[view.Player] = Time.frameCount;
            if (view.Cameras != null) view.Cameras.RestorePlayerFocus(view.Player);
            if (view.Player.TryGetComponent<Rigidbody2D>(out var body)) body.linearVelocity = Vector2.zero;
            // A pause menu may currently own the same action; let it restore that map itself.
            if (!view.CancelWasEnabled && !GameMenu.IsOpen && !PauseMenu.IsOpen) view.Cancel.Disable();
        }
        else ClosedFrames.Remove(view.Player);
    }

    private void OnDisable()
    {
        Active.Remove(this);
        for (int i = viewers.Count - 1; i >= 0; i--) Close(viewers[i]);
    }
}
