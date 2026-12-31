using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

public partial class StealthEnemyAI
{
    [Header("Footsteps")]
    [SerializeField] private FootstepSounds footstepSounds;
    private CharacterFootsteps footsteps;

    [Header("Reaction and tackle sounds")]
    [SerializeField] private GameplaySounds gameplaySounds;
    private NearbyAudio reactionAudio;
    private AudioSource suspicionSource;
    private SuspicionPlayback suspicionPlayback;
    private float suspicionGainRate;

    [Header("Detection bar")]
    [SerializeField] private bool showDetectionBar = true;
    [SerializeField] private Vector3 detectionBarOffset = new Vector3(0f, 1.1f, -0.1f);
    [SerializeField] private Vector2 detectionBarSize = new Vector2(0.75f, 0.25f);
    [SerializeField] private Color detectionBarBackground = new Color(0.16f, 0.12f, 0.1f, 0.9f);
    [SerializeField] private Color detectionBarLowColor = new Color(1f, 0.85f, 0.25f);
    [SerializeField] private Color detectionBarHighColor = new Color(1f, 0.25f, 0.2f);
    [SerializeField, Min(0f)] private float detectionBarPopupDuration = 0.08f;
    [SerializeField, Range(1f, 1.5f)] private float detectionBarPopupPeakScale = 1.15f;

    private Transform detectionBarRoot;
    private SpriteRenderer detectionBarTrack;
    private SpriteRenderer detectionBarFill;
    private Sprite detectionBarSprite;
    private SpriteRenderer detectionBarOwnerSprite;
    private Sequence detectionBarPopupTween;
    private SpriteRenderer impactSprite;
    private Sequence impactTween;

    private void LateUpdate()
    {
        runParticles?.Update(IsRunning);
        UpdateDetectionBar();
        UpdateSuspicionAudio();
        if (activeReaction != null)
            PositionReaction();
        if (impactTween != null && bodySprite != null)
        {
            impactSprite.sprite = bodySprite.sprite;
            impactSprite.color = bodySprite.color;
            impactSprite.flipX = bodySprite.flipX;
            impactSprite.flipY = bodySprite.flipY;
            impactSprite.enabled = bodySprite.enabled;
        }
    }

    private void OnFootstep(AnimationEvent step)
    {
        if (!isActiveAndEnabled || IsDiving || CurrentState == State.Incapacitated ||
            body.linearVelocity.sqrMagnitude <= 0.0001f || !footsteps.ShouldPlay(step))
            return;

        footsteps.PlayNearby(0.45f, footsteps.Position);
    }

    private void ShowPlayerDetected()
    {
        if (trackedPlayer != null && trackedPlayer.GetComponentInParent<PlayerInput>() is PlayerInput player)
            GameSession.instance?.CurrentRun?.RecordDetection(player.playerIndex);

        suspicionGainRate = 0f;
        ShowReaction(shockedReaction);
        reactionAudio.PlayNearby(gameplaySounds?.Detected, 0.2f, body.position);
    }

    private void UpdateSuspicionAudio()
    {
        const float volume = 0.025f;
        const float fadeInTime = 0.1f;
        const float fadeOutTime = 0.1f;
        float targetVolume = 0f;
        if (suspicionGainRate > 0f && Suspicion < 1f && !IsPursuing &&
            CurrentState != State.Incapacitated && NearbyAudio.CanPlay && gameplaySounds?.SuspicionBuildup != null)
        {
            // This cue warns a player already in the guard's sight, including at the edge of vision.
            targetVolume = volume * Mathf.Lerp(0.65f, 1f, reactionAudio.GainAt(body.position));
            if (targetVolume > 0f)
            {
                if (suspicionSource == null)
                    suspicionSource = CreateSuspicionSource();
                bool starting = !suspicionSource.isPlaying;
                if (starting && suspicionPlayback == null)
                    PrepareSuspicionFilter();
                float speed = Mathf.Clamp(suspicionGainRate * farDetectionTime, 1f, 3f);
                float pitch = Mathf.Lerp(1.2f, 2f, Suspicion);
                if (suspicionPlayback != null)
                    suspicionPlayback.SetMotion(speed, pitch);
                else
                    suspicionSource.pitch = pitch;
                if (starting)
                {
                    suspicionPlayback?.Restart();
                    suspicionSource.Play();
                }
            }
        }
        if (suspicionSource == null)
            return;

        float fadeTime = targetVolume > 0f ? fadeInTime : fadeOutTime;
        suspicionSource.volume = Mathf.MoveTowards(suspicionSource.volume, targetVolume, volume * Time.unscaledDeltaTime / fadeTime);
        if (suspicionSource.volume <= 0f && targetVolume <= 0f)
            suspicionSource.Stop();
    }

    private AudioSource CreateSuspicionSource()
    {
        var clip = gameplaySounds.SuspicionBuildup;
        var emitter = new GameObject("Suspicion Audio");
        emitter.transform.SetParent(transform, false);
        var source = emitter.AddComponent<AudioSource>();
        source.clip = clip;
        source.outputAudioMixerGroup = gameplaySounds.Output;
        source.playOnAwake = false;
        source.loop = true;
        source.volume = 0f;
        return source;
    }

    private void PrepareSuspicionFilter()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        var samples = gameplaySounds.SuspicionSamples;
        var clip = suspicionSource.clip;
        int outputFrequency = AudioSettings.outputSampleRate;
        if (samples != null && clip.channels > 0 && samples.Length >= clip.channels && clip.frequency > 0 && outputFrequency > 0)
        {
            suspicionPlayback = new SuspicionPlayback(samples, clip.channels, clip.frequency, outputFrequency);
            suspicionSource.pitch = 1f;
            suspicionSource.gameObject.AddComponent<SuspicionAudioFilter>().Playback = suspicionPlayback;
        }
#endif
    }

    private void StopSuspicionAudio()
    {
        suspicionGainRate = 0f;
        if (suspicionSource == null)
            return;
        suspicionSource.Stop();
        suspicionSource.volume = 0f;
    }

    private void PlayImpactSquash()
    {
        if (bodySprite == null || bodySprite.sprite == null || !bodySprite.enabled || bodySprite.forceRenderingOff)
            return;

        // Keep the animator on the root and scale only the temporary visual.
        if (impactSprite == null)
        {
            var visual = new GameObject("Incapacitation Impact Visual");
            visual.transform.SetParent(bodySprite.transform, false);
            impactSprite = visual.AddComponent<SpriteRenderer>();
        }
        impactSprite.gameObject.layer = bodySprite.gameObject.layer;
        impactSprite.sharedMaterials = bodySprite.sharedMaterials;
        impactSprite.sortingLayerID = bodySprite.sortingLayerID;
        impactSprite.sortingOrder = bodySprite.sortingOrder;
        impactSprite.spriteSortPoint = bodySprite.spriteSortPoint;
        impactSprite.maskInteraction = bodySprite.maskInteraction;
        impactSprite.sprite = bodySprite.sprite;
        impactSprite.color = bodySprite.color;
        impactSprite.flipX = bodySprite.flipX;
        impactSprite.flipY = bodySprite.flipY;
        impactSprite.enabled = true;
        bodySprite.forceRenderingOff = true;

        var visualTransform = impactSprite.transform;
        visualTransform.localScale = new Vector3(1.18f, 0.82f, 1f);
        impactTween = DOTween.Sequence()
            .Append(visualTransform.DOScale(new Vector3(0.95f, 1.07f, 1f), 0.09f).SetEase(Ease.OutQuad))
            .Append(visualTransform.DOScale(Vector3.one, 0.11f).SetEase(Ease.OutQuad))
            .OnComplete(() =>
            {
                StopImpactSquash();
            });
    }

    private void StopImpactSquash()
    {
        if (impactTween == null)
            return;

        var tween = impactTween;
        impactTween = null;
        tween.Kill();
        impactSprite.enabled = false;
        if (bodySprite != null)
            bodySprite.forceRenderingOff = false;
    }

    private void UpdateDetectionBar()
    {
        bool visible = showDetectionBar && Suspicion > 0f && CurrentState != State.Incapacitated;
        if (!visible)
        {
            if (detectionBarRoot != null && detectionBarRoot.gameObject.activeSelf)
            {
                detectionBarPopupTween?.Kill();
                detectionBarPopupTween = null;
                detectionBarRoot.gameObject.SetActive(false);
            }
            return;
        }
        bool appearing = detectionBarRoot == null || !detectionBarRoot.gameObject.activeSelf;
        EnsureDetectionBar();
        detectionBarRoot.gameObject.SetActive(true);
        if (appearing)
            PlayDetectionBarPopup();
        detectionBarRoot.localPosition = detectionBarOffset;
        float pixelsPerUnit = detectionBarOwnerSprite != null && detectionBarOwnerSprite.sprite != null
            ? detectionBarOwnerSprite.sprite.pixelsPerUnit : 16f;
        float border = 1f / Mathf.Max(1f, pixelsPerUnit);
        // Size the frame in whole art pixels, with two pixels of interior height.
        float width = Mathf.Max(3f, Mathf.Round(detectionBarSize.x / border)) * border;
        float height = Mathf.Max(4f, Mathf.Round(detectionBarSize.y / border)) * border;
        float innerWidth = width - border * 2f;
        float fillWidth = innerWidth * Mathf.Clamp01(Suspicion);
        detectionBarTrack.transform.localScale = new Vector3(width, height, 1f);
        detectionBarTrack.color = detectionBarBackground;
        detectionBarFill.transform.localScale = new Vector3(fillWidth, height - border * 2f, 1f);
        detectionBarFill.transform.localPosition = new Vector3((fillWidth - innerWidth) * 0.5f, 0f, -0.01f);
        detectionBarFill.color = Color.Lerp(detectionBarLowColor, detectionBarHighColor, Suspicion);
        if (detectionBarOwnerSprite != null)
        {
            detectionBarTrack.sortingLayerID = detectionBarOwnerSprite.sortingLayerID;
            detectionBarFill.sortingLayerID = detectionBarOwnerSprite.sortingLayerID;
            detectionBarTrack.sortingOrder = detectionBarOwnerSprite.sortingOrder + 10;
            detectionBarFill.sortingOrder = detectionBarOwnerSprite.sortingOrder + 11;
        }
    }

    private void PlayDetectionBarPopup()
    {
        detectionBarPopupTween?.Kill();
        detectionBarRoot.localScale = Vector3.zero;
        float duration = detectionBarPopupDuration;
        if (duration <= 0f)
        {
            detectionBarRoot.localScale = Vector3.one;
            return;
        }
        detectionBarPopupTween = DOTween.Sequence()
            .SetTarget(detectionBarRoot)
            .Append(detectionBarRoot.DOScale(detectionBarPopupPeakScale, duration * 0.4f).SetEase(Ease.OutCubic))
            .Append(detectionBarRoot.DOScale(Vector3.one, duration * 0.6f).SetEase(Ease.OutCubic))
            .OnComplete(() => detectionBarPopupTween = null);
    }

    private void EnsureDetectionBar()
    {
        if (detectionBarRoot != null)
            return;
        // A tiny runtime sprite keeps this temporary display independent of Canvas/UI setup.
        detectionBarSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f),
            new Vector2(0.5f, 0.5f), 1f);
        detectionBarSprite.name = "Enemy Detection Bar";
        detectionBarOwnerSprite = GetComponent<SpriteRenderer>();
        detectionBarRoot = new GameObject("Detection Bar").transform;
        detectionBarRoot.SetParent(transform, false);
        detectionBarTrack = CreateDetectionBarPart("Background");
        detectionBarFill = CreateDetectionBarPart("Fill");
    }

    private SpriteRenderer CreateDetectionBarPart(string partName)
    {
        var part = new GameObject(partName);
        part.layer = gameObject.layer;
        part.transform.SetParent(detectionBarRoot, false);
        var renderer = part.AddComponent<SpriteRenderer>();
        renderer.sprite = detectionBarSprite;
        return renderer;
    }
}
