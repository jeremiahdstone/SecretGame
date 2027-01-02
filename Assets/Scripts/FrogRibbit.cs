using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public partial class FrogWander
{
    [Header("Animal Call")]
    [SerializeField] private AudioClip ribbitSound;
    [SerializeField] private AnimationClip ribbitReaction;
    [SerializeField] private Vector2 ribbitInterval = new Vector2(10f, 20f);
    [SerializeField] private Vector2 ribbitPitch = new Vector2(0.9f, 1.1f);
    [SerializeField, Range(0f, 1f)] private float ribbitVolume = 0.18f;

    private float ribbitRemaining;
    private float reactionRemaining;
    private float reactionPitch;
    private AudioSource ribbitSource;
    private SpriteRenderer ribbitRenderer;
    private Animator ribbitAnimator;
    private PlayableGraph ribbitGraph;

    private void ScheduleRibbit(bool staggerStart = false) =>
        ribbitRemaining = Random.Range(staggerStart ? 0f : ribbitInterval.x, ribbitInterval.y);

    private void UpdateRibbit()
    {
        if (ribbitSound == null || ribbitReaction == null || sprite == null)
            return;
        if (ribbitGraph.IsValid())
        {
            // The clip's sprite keys use time in the original recording.
            float reactionDelta = Time.unscaledDeltaTime * reactionPitch;
            reactionRemaining -= reactionDelta;
            if (reactionRemaining <= 0f)
                HideRibbitReaction();
            else
            {
                ribbitGraph.Evaluate(reactionDelta);
                PositionRibbitReaction();
            }
        }

        if (Time.deltaTime <= 0f || FadeHandler.IsTransitioning || GameMenu.BlocksGameplay)
            return;

        ribbitRemaining -= Time.deltaTime;
        if (ribbitRemaining > 0f || IsHopping || Carry.IsInFlight || Carry.State == CarryState.Transferring || ribbitGraph.IsValid())
            return;
        ScheduleRibbit();

        var scene = gameObject.scene;
        Vector2 position = Carry.GroundPosition;
        bool heardByGuard = !IsDuck && !IsInsideHabitat(position) && StealthEnemyAI.NotifyNearbySound(scene, position);
        float distance = LocalMultiplayer.NearestPlayerDistance(scene, position, 11f);
        float volume = ribbitVolume * (1f - Mathf.InverseLerp(2f, 11f, distance));
        if (volume > 0f || heardByGuard)
            PlayRibbit(volume);
    }

    private bool IsInsideHabitat(Vector2 position)
    {
        foreach (var area in FrogWanderArea.ActiveAreas)
            if (area != null && area.gameObject.scene == gameObject.scene && area.Contains(position))
                return true;
        return false;
    }

    private void PlayRibbit(float volume)
    {
        if (ribbitRenderer == null)
        {
            var reaction = new GameObject("Ribbit Reaction");
            reaction.transform.SetParent(transform, false);
            ribbitRenderer = reaction.AddComponent<SpriteRenderer>();
            ribbitAnimator = reaction.AddComponent<Animator>();
            ribbitAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        ribbitRenderer.sortingLayerID = sprite.sortingLayerID;
        ribbitRenderer.sortingOrder = sprite.sortingOrder + 12;
        ribbitRenderer.gameObject.SetActive(true);
        ribbitGraph = PlayableGraph.Create("Animal Call Reaction");
        ribbitGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        var playable = AnimationClipPlayable.Create(ribbitGraph, ribbitReaction);
        var output = AnimationPlayableOutput.Create(ribbitGraph, "Sprite", ribbitAnimator);
        output.SetSourcePlayable(playable);
        ribbitGraph.Play();
        ribbitGraph.Evaluate(0f);
        reactionRemaining = ribbitReaction.length;
        reactionPitch = IsDuck
            ? Random.Range(duck.QuackPitch - 0.1f, duck.QuackPitch + 0.1f)
            : Random.Range(ribbitPitch.x, ribbitPitch.y);
        PositionRibbitReaction();

        if (volume <= 0f)
            return;
        if (ribbitSource == null)
        {
            ribbitSource = gameObject.AddComponent<AudioSource>();
            ribbitSource.playOnAwake = false;
            if (footstepSounds != null)
                ribbitSource.outputAudioMixerGroup = footstepSounds.Output;
            else if (IsDuck)
                ribbitSource.outputAudioMixerGroup = Carry.SoundOutput;
        }
        ribbitSource.pitch = reactionPitch;
        ribbitSource.PlayOneShot(ribbitSound, volume);
    }

    private void PositionRibbitReaction()
    {
        ribbitRenderer.flipX = sprite.flipX;
        var frogSprite = sprite.sprite;
        var scale = sprite.transform.lossyScale;
        float facing = sprite.flipX ? -1f : 1f;
        Vector3 offset = frogSprite != null
            ? new Vector3(4f * facing * Mathf.Abs(scale.x), 3f * Mathf.Abs(scale.y), 0f) / frogSprite.pixelsPerUnit
            : Vector3.zero;
        ribbitRenderer.transform.position = sprite.bounds.center + offset;
    }

    private void HideRibbitReaction()
    {
        if (ribbitGraph.IsValid())
            ribbitGraph.Destroy();
        if (ribbitRenderer != null)
            ribbitRenderer.gameObject.SetActive(false);
    }

    private void StopRibbit()
    {
        HideRibbitReaction();
        if (ribbitSource != null)
            ribbitSource.Stop();
    }
}
