using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.InputSystem;
using UnityEngine.Playables;

/// <summary>Per-player outfit inspection and purchasing without pausing other players.</summary>
[DefaultExecutionOrder(-200), DisallowMultipleComponent, RequireComponent(typeof(Collider2D))]
public sealed class OutfitPodium : MonoBehaviour
{
    [SerializeField] private SpriteRenderer outfit;
    [SerializeField] private bool showLockedOutfit;
    [SerializeField] private CharacterId displayCharacter;
    [SerializeField] private OutfitPurchasePopup purchasePopup;
    [SerializeField] private AnimationClip bigSmokePuff;
    [SerializeField, Min(0.1f)] private float interactionRange = 0.9f;
    [SerializeField, Min(0.1f)] private float inspectionOrthographicSize = 1.35f;
    [SerializeField, Min(0f)] private float maximumStepBack = 1.5f;
    [SerializeField, Min(0f)] private float outfitClearance = 0.125f;
    [SerializeField] private Vector2 cameraOffset;

    private static readonly List<OutfitPodium> Active = new();
    private static readonly Dictionary<PlayerInput, Inspection> Inspections = new();
    private static readonly Dictionary<PlayerInput, int> ClosedFrames = new();
    private readonly List<Inspection> viewers = new();
    private readonly List<RaycastHit2D> hits = new();
    private Collider2D podiumCollider;
    private Transform focusPoint;
    private Transform cameraFocusPoint;
    private PlayerCharacter catalog;
    private OutfitData stock;
    private int Price => stock != null ? Mathf.Max(0, stock.price) : 0;
    private Coroutine restock;
    private GameObject smoke;
    private PlayableGraph smokeGraph;

    private sealed class Inspection
    {
        internal OutfitPodium Podium;
        internal PlayerInput Player;
        internal Movement Movement;
        internal LevelCameraRig Cameras;
        internal InputAction Cancel, Interact, Purchase;
        internal OutfitPurchasePopup Popup;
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
        cameraFocusPoint = new GameObject("Outfit Camera Focus Offset").transform;
        cameraFocusPoint.SetParent(transform, false);
        UpdateFocusPoint();
    }

    private void UpdateFocusPoint()
    {
        Vector3 center = outfit == null ? transform.position : outfit.sprite == null ? outfit.transform.position : outfit.bounds.center;
        center.z = transform.position.z;
        focusPoint.position = center;
        cameraFocusPoint.position = center + (Vector3)cameraOffset;
    }

    private void Start()
    {
        if (!showLockedOutfit || outfit == null) return;
        var manager = PlayerInputManager.instance;
        if (manager != null && manager.playerPrefab != null)
            catalog = manager.playerPrefab.GetComponent<PlayerCharacter>();
        if (catalog != null) outfit.sharedMaterial = catalog.PaletteFor(displayCharacter);
        SelectStock();
    }

    private void SelectStock()
    {
        stock = catalog != null ? catalog.PickLockedOutfit(displayCharacter) : null;
        outfit.sprite = stock?.podiumSprite;
        UpdateFocusPoint();
    }

    private void OnEnable()
    {
        Active.Add(this);
        PlayerCharacter.OutfitCollectionOverridden += RefreshOverrideStock;
    }

    private void RefreshOverrideStock()
    {
        if (catalog != null && restock == null && (stock == null || PlayerCharacter.IsUnlocked(stock)))
            RefreshStock();
    }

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
                !CarryPlacement.CanReach(origin, point, Physics2D.DefaultRaycastLayers, podium.podiumCollider)) continue;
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
        if (cameras == null || !cameras.FocusOn(player, cameraFocusPoint, inspectionOrthographicSize)) return;

        var inspection = new Inspection
        {
            Podium = this, Player = player, Movement = movement, Cameras = cameras, Cancel = cancel,
            Interact = player.actions.FindAction("Player/Interact"), CancelWasEnabled = cancel.enabled,
            Purchase = player.actions.FindAction("Player/Jump"),
            OpenedFrame = Time.frameCount, WalkDestination = FindViewingPosition(player, body),
            WalkDeadline = Time.time + 1.25f
        };
        Inspections.Add(player, inspection);
        viewers.Add(inspection);
        body.linearVelocity = Vector2.zero;
        movement.FaceDirection((Vector2)focusPoint.position - body.position);
        cancel.Enable();
        ShowOffer(inspection);
    }

    private void Update()
    {
        UpdateFocusPoint();
        // A shared collection can invalidate a display if another podium sells the same outfit.
        if (restock == null && PlayerCharacter.IsUnlocked(stock))
            RefreshStock();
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
            if (DeveloperConsole.BlocksInput)
            {
                if (view.Popup != null && stock != null)
                    view.Popup.SetPrice(Price, GameSession.BankedMoney >= Price);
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
            if (view.Cancel.WasPressedThisFrame())
            {
                Close(view);
                continue;
            }
            if (view.Popup == null || !FitPopup(view) || restock != null || stock == null) continue;
            view.Popup.SetPrice(Price, GameSession.BankedMoney >= Price);
            if (view.Popup.Ready && view.Purchase?.WasPressedThisFrame() == true && TryPurchase(view)) break;
        }
    }

    private void ShowOffer(Inspection view)
    {
        if (stock == null || restock != null || purchasePopup == null ||
            view.Player == null || view.Cameras == null || view.Cameras.SharedHud == null || view.Purchase == null) return;
        if (view.Popup == null) view.Popup = OutfitPurchasePopup.Create(purchasePopup, view.Cameras.SharedHud);
        if (FitPopup(view))
        {
            view.Popup.Show(stock, Price, GameSession.BankedMoney >= Price,
                view.Player.GetComponent<PlayerInteractionPrompts>(), view.Purchase);
            FitPopup(view);
        }
    }

    private static bool FitPopup(Inspection view)
    {
        for (int i = 0; i < LevelCameraRig.ViewCount; i++)
            if (view.Cameras.TryGetPlayerView(i, out var camera, out var owner) && owner == view.Player)
            {
                view.Popup.FitViewport(camera.rect);
                return true;
            }
        return false;
    }

    private bool TryPurchase(Inspection view)
    {
        if (restock != null || stock == null) return false;
        if (!PlayerCharacter.TryPurchaseOutfit(stock))
        {
            view.Popup.Reject();
            UIAudio.PlayCancel();
            return false;
        }

        UIAudio.PlayPurchase();
        foreach (var viewer in viewers)
            if (viewer.Popup != null) viewer.Popup.Hide();

        if (bigSmokePuff != null && bigSmokePuff.length > 0f)
            restock = StartCoroutine(PlaySmokeAndRestock());
        else RefreshStock();
        return true;
    }

    private IEnumerator PlaySmokeAndRestock()
    {
        smoke = new GameObject("Big Smoke Puff", typeof(SpriteRenderer), typeof(Animator));
        smoke.transform.position = outfit.bounds.center;
        smoke.transform.localScale = Vector3.one * 1.5f;
        smoke.transform.SetParent(transform, true);
        var renderer = smoke.GetComponent<SpriteRenderer>();
        renderer.sortingLayerID = outfit.sortingLayerID;
        renderer.sortingOrder = outfit.sortingOrder + 1;

        smokeGraph = PlayableGraph.Create("Outfit Purchase Smoke");
        smokeGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        var playable = AnimationClipPlayable.Create(smokeGraph, bigSmokePuff);
        var output = AnimationPlayableOutput.Create(smokeGraph, "Smoke", smoke.GetComponent<Animator>());
        output.SetSourcePlayable(playable);
        smokeGraph.Play();
        smokeGraph.Evaluate(0f);

        float elapsed = 0f;
        float duration = bigSmokePuff.length;
        bool swapped = false;
        while (elapsed < duration)
        {
            yield return null;
            float step = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            smokeGraph.Evaluate(step);
            elapsed += step;
            // The smoke's first expanded frame covers the outfit before it starts breaking apart.
            if (!swapped && elapsed >= duration * 0.2f)
            {
                SelectStock();
                swapped = true;
            }
        }
        ClearSmoke();
        restock = null;
        UpdateViewersForStock();
    }

    private void RefreshStock()
    {
        SelectStock();
        UpdateViewersForStock();
    }

    private void UpdateViewersForStock()
    {
        if (stock != null)
            foreach (var viewer in viewers) ShowOffer(viewer);
        else
            for (int i = viewers.Count - 1; i >= 0; i--) Close(viewers[i]);
    }

    private void ClearSmoke()
    {
        if (smokeGraph.IsValid()) smokeGraph.Destroy();
        if (smoke != null) Destroy(smoke);
        smoke = null;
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
        if (view.Popup != null) view.Popup.Hide(remove: true);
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
        PlayerCharacter.OutfitCollectionOverridden -= RefreshOverrideStock;
        Active.Remove(this);
        for (int i = viewers.Count - 1; i >= 0; i--) Close(viewers[i]);
        if (restock == null) return;
        StopCoroutine(restock);
        restock = null;
        ClearSmoke();
        if (outfit != null && PlayerCharacter.IsUnlocked(stock)) SelectStock();
    }
}
