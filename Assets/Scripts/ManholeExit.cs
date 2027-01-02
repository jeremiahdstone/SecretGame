using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class ManholeExit : MonoBehaviour
{
    [SerializeField] private Transform opening;
    [SerializeField] private Transform lid;
    [SerializeField] private Vector2 lidSlide = new Vector2(0.875f, 0.125f);
    [SerializeField, Min(0.1f)] private float interactionRange = 1.5f;
    [SerializeField] private string hubScene = "Assets/Scenes/Hub.unity";

    private static readonly List<ManholeExit> Active = new List<ManholeExit>();
    internal static IReadOnlyList<ManholeExit> ActiveExits => Active;
    private static readonly int JumpState = Animator.StringToHash("Base Layer.Jump");
    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private static ManholeExit exiting;
    internal static bool IsExtracting => exiting != null;
    private Tween interactionFeedback;
    private Sequence escape;
    private Vector3 restScale;
    private Vector3 openingScale;
    private Vector3 lidPosition;
    private Collider2D interactionCollider;

    private PlayerInput player;
    private Rigidbody2D body;
    private Movement movement;
    private SpriteRenderer playerSprite;
    private SpriteRenderer playerShadow;
    private Animator animator;
    private Vector3 playerPosition;
    private bool wasSimulated;
    private bool movementWasEnabled;
    private bool spriteWasHidden;
    private bool shadowWasEnabled;

    private void Awake()
    {
        interactionCollider = GetComponent<Collider2D>();
        restScale = transform.localScale;
        openingScale = opening.localScale;
        lidPosition = lid.localPosition;
    }

    private void OnEnable() => Active.Add(this);

    internal static ManholeExit FindTarget(PlayerInput player, Vector2 origin)
    {
        if (exiting != null || FadeHandler.IsTransitioning) return null;
        ManholeExit nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (var exit in Active)
        {
            if (exit.gameObject.scene != player.gameObject.scene) continue;
            Vector2 center = exit.opening.position;
            float distance = (center - origin).sqrMagnitude;
            if (distance > exit.interactionRange * exit.interactionRange || distance >= nearestDistance ||
                !CarryPlacement.CanReach(origin, center, Physics2D.DefaultRaycastLayers, exit.interactionCollider))
                continue;
            nearest = exit;
            nearestDistance = distance;
        }
        return nearest;
    }

    internal void Interact(PlayerInput input, PlayerCarry carry)
    {
        if (exiting != null || FadeHandler.IsTransitioning || GameMenu.BlocksGameplay) return;

        if (carry.Count > 0)
        {
            PlayInteractionFeedback();
            return;
        }

        foreach (var menu in FindObjectsByType<PauseMenu>(FindObjectsSortMode.None))
            if (menu.IsExtractionMenu && menu.gameObject.scene == gameObject.scene)
            {
                if (menu.OpenExtraction(input, this))
                    PlayInteractionFeedback();
                return;
            }
        Debug.LogError("Level exits need the ExtractionMenu prefab in their scene to confirm extraction.", this);
    }

    private void PlayInteractionFeedback()
    {
        UIAudio.PlayBigPress();
        interactionFeedback?.Kill();
        transform.localScale = restScale;
        // The extraction menu pauses gameplay as soon as it opens.
        interactionFeedback = Squash(transform, restScale).SetUpdate(true).OnKill(() => interactionFeedback = null);
    }

    internal void ConfirmExtraction(PlayerInput input)
    {
        if (!isActiveAndEnabled || exiting != null || FadeHandler.IsTransitioning || input == null || !input.inputIsActive ||
            input.hasMissingRequiredDevices || input.gameObject.scene != gameObject.scene ||
            !input.TryGetComponent<PlayerCarry>(out var carry) || carry.Count > 0 ||
            (carry.Self != null && !carry.Self.IsGrounded)) return;

        interactionFeedback?.Kill();
        transform.localScale = restScale;
        exiting = this;
        player = input;
        body = input.GetComponent<Rigidbody2D>();
        movement = input.GetComponent<Movement>();
        playerSprite = input.GetComponent<SpriteRenderer>();
        animator = input.GetComponent<Animator>();
        var shadow = input.GetComponentInChildren<ShadowMaker>();
        playerShadow = shadow != null ? shadow.GetComponent<SpriteRenderer>() : null;
        playerPosition = input.transform.position;
        wasSimulated = body.simulated;
        movementWasEnabled = movement.enabled;
        spriteWasHidden = playerSprite.forceRenderingOff;
        shadowWasEnabled = playerShadow != null && playerShadow.enabled;
        movement.enabled = false;
        player.DeactivateInput();
        body.simulated = false;

        Vector3 landing = new Vector3(opening.position.x, opening.position.y, playerPosition.z);
        escape = DOTween.Sequence()
            .Append(lid.DOLocalMove(lidPosition + (Vector3)lidSlide, 0.26f).SetEase(Ease.OutCubic))
            .AppendCallback(() => PlayState(JumpState))
            .Append(DOVirtual.Float(0f, 1f, 0.36f, progress =>
            {
                if (player != null)
                    player.transform.position = CarryPlacement.HopPosition(playerPosition, landing, progress, 0.5f);
            }).SetEase(Ease.Linear))
            .AppendCallback(() =>
            {
                UIAudio.PlayManholeExit();
                if (playerSprite != null) playerSprite.forceRenderingOff = true;
                if (playerShadow != null) playerShadow.enabled = false;
            })
            .Append(Squash(opening, openingScale))
            .OnComplete(() =>
            {
                escape = null;
                if (FadeHandler.IsTransitioning) return;
                var session = GameSession.instance;
                bool returning = session != null && session.CurrentRun != null
                    ? session.TryReturnToHub(hubScene)
                    : LocalMultiplayer.TryLoadWithPlayers(hubScene, gameObject.scene);
                if (!returning)
                    ResetExit();
            });
    }

    private void PlayState(int state)
    {
        if (animator != null && animator.isActiveAndEnabled && animator.HasState(0, state))
        {
            animator.Play(state, 0, 0f);
            animator.Update(0f);
        }
    }

    private static Sequence Squash(Transform visual, Vector3 scale) => DOTween.Sequence()
        .Append(visual.DOScale(Vector3.Scale(scale, new Vector3(1.13f, 0.83f, 1f)), 0.075f).SetEase(Ease.OutQuad))
        .Append(visual.DOScale(Vector3.Scale(scale, new Vector3(0.96f, 1.08f, 1f)), 0.1f).SetEase(Ease.OutQuad))
        .Append(visual.DOScale(scale, 0.12f).SetEase(Ease.OutCubic));

    private void OnDisable()
    {
        Active.Remove(this);
        interactionFeedback?.Kill();
        escape?.Kill();
        escape = null;
        ResetExit();
    }

    private void ResetExit()
    {
        transform.localScale = restScale;
        opening.localScale = openingScale;
        lid.localPosition = lidPosition;
        if (exiting == this) exiting = null;
        if (player == null) return;

        player.transform.position = playerPosition;
        body.position = playerPosition;
        body.simulated = wasSimulated;
        playerSprite.forceRenderingOff = spriteWasHidden;
        if (playerShadow != null) playerShadow.enabled = shadowWasEnabled;
        PlayState(IdleState);
        movement.enabled = movementWasEnabled;
        if (player.isActiveAndEnabled) player.ActivateInput();
        player = null;
    }
}
