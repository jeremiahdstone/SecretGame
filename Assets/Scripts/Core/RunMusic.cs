using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

internal sealed class RunMusic
{
    private const float PausedPlaybackSpeed = 0.75f;
    private const float PauseSpeedTransition = 1f;
    private const float TimerSpeedResponse = 3f;
    private const float MaxTimerSpeedBoost = 0.3f;
    private const float ChaseSpeedBoost = 0.1f;
    private const float StingFadeOut = 0.1f;

    private readonly GameObject owner;
    private readonly MusicSettings settings;
    private readonly System.Random random = new();
    private AudioSource hub, level, sting, menu;
    private Tween hubFade;
    private Sequence ending;
    private MusicSettings.LevelTrack levelTrack;
    private MusicSettings.HubTrack mainHubTrack;
    private HubMusicArea hubArea;
    private HubMusicArea previousShopArea;
    private AudioClip previousShopClip;
    private int previousShopPosition;
    private bool hubRequested;
    private bool gameplayMuted;
    private float urgencyStartsAt;
    private float timerSpeed;
    private float chaseBoost;
    private float pauseProgress;
    private float levelGain;

    internal RunMusic(GameObject owner, MusicSettings settings)
    {
        this.owner = owner;
        this.settings = settings;
    }

    internal bool HasLevelMusic => levelTrack != null && levelTrack.Clip != null;

    internal void EnterMainMenu() => PlayMenuTrack(settings.MainMenuMusic, "Main Menu Music");

    internal void EnterHub()
    {
        levelTrack = null;
        StopLevelSource();
        hubRequested = true;
        hubArea = HubMusicArea.Main;
        mainHubTrack = Pick(settings.HubTracks, entry => entry != null && entry.clip != null);
        if (ending == null)
            PlayHub();
    }

    internal void SetHubArea(HubMusicArea area)
    {
        if (!hubRequested || hubArea == area) return;
        hubArea = area;
        if (ending == null)
            PlayHub();
    }

    internal void EnterShop()
    {
        previousShopArea = hubArea;
        previousShopClip = hub != null ? hub.clip : null;
        previousShopPosition = hub != null ? hub.timeSamples : 0;
        SetHubArea(HubMusicArea.Shop);
    }

    internal void ExitShop()
    {
        bool restorePosition = hub != null && hub.clip != previousShopClip;
        SetHubArea(previousShopArea);
        if (restorePosition && hub != null && previousShopClip != null && hub.clip == previousShopClip)
            hub.timeSamples = Mathf.Clamp(previousShopPosition, 0, previousShopClip.samples - 1);
        previousShopClip = null;
    }

    private void PlayHub()
    {
        var track = hubArea switch
        {
            HubMusicArea.Customization => settings.CustomizationMusic,
            HubMusicArea.Shop => settings.ShopMusic,
            _ => mainHubTrack
        };
        if (track == null || track.clip == null)
            track = mainHubTrack;
        hubFade?.Kill();
        hubFade = null;
        if (track == null || track.clip == null)
        {
            if (hub != null) hub.Stop();
            return;
        }
        hub ??= CreateSource("Hub Music");
        if (hub.clip == track.clip && hub.isPlaying)
        {
            hub.loop = track.loop;
            hub.volume = settings.MusicVolume;
            return;
        }
        hub.clip = track.clip;
        hub.loop = track.loop;
        hub.volume = settings.MusicVolume;
        hub.Play();
    }

    internal void FadeHubForRoundStart()
    {
        hubRequested = false;
        if (hub == null || !hub.isPlaying) return;
        hubFade?.Kill();
        hubFade = DOTween.To(() => hub.volume, volume => hub.volume = volume, 0f, settings.HubFadeOut)
            .SetUpdate(true).SetRecyclable(false).OnComplete(() =>
            {
                hub.Stop();
                hubFade = null;
            });
    }

    internal void BeginLevel(float duration, int? trackNumber)
    {
        if (hubRequested) FadeHubForRoundStart();
        ending?.Kill();
        ending = null;
        if (sting != null) sting.Stop();
        StopLevelSource();
        var tracks = settings.LevelTracks;
        if (trackNumber is > 0)
        {
            int index = trackNumber.Value - 1;
            levelTrack = index < tracks.Count ? tracks[index] : null;
        }
        else
        {
            levelTrack = Pick(tracks, entry => entry != null &&
                (entry.Clip != null ||
                 entry.winningSting != null || entry.losingSting != null || entry.timesUpSting != null),
                trackNumber == 0 || settings.RandomizeLevelTracks);
        }
        if (!HasLevelMusic) return;

        level ??= CreateSource("Level Music");
        level.clip = levelTrack.Clip;
        level.loop = true;
        level.pitch = 1f;
        urgencyStartsAt = Mathf.Min(60f, duration);
        timerSpeed = 1f;
        chaseBoost = 0f;
        SetLevelGain(1f);
        level.Play();
    }

    internal void UpdateLevelSpeed(float remainingTime, bool pursuing)
    {
        float urgency = urgencyStartsAt > 0f ? 1f - Mathf.Clamp01(remainingTime / urgencyStartsAt) : 0f;
        // Reach about 95% of a sudden timer-speed change in one second.
        float timerBlend = 1f - Mathf.Exp(-TimerSpeedResponse * Time.unscaledDeltaTime);
        timerSpeed = Mathf.Lerp(timerSpeed, 1f + MaxTimerSpeedBoost * urgency, timerBlend);
        float targetBoost = pursuing ? ChaseSpeedBoost : 0f;
        chaseBoost = settings.ChaseSpeedTransition > 0f
            ? Mathf.MoveTowards(chaseBoost, targetBoost, ChaseSpeedBoost * Time.unscaledDeltaTime / settings.ChaseSpeedTransition)
            : targetBoost;
    }

    internal void UpdatePause(bool paused)
    {
        bool usePauseTrack = paused && settings.PauseMenuMusic != null;
        if (gameplayMuted != usePauseTrack)
        {
            gameplayMuted = usePauseTrack;
            if (hub != null) hub.mute = gameplayMuted;
            if (level != null) level.mute = gameplayMuted;
            if (sting != null) sting.mute = gameplayMuted;

            if (usePauseTrack) PlayMenuTrack(settings.PauseMenuMusic, "Pause Menu Music");
            else if (menu != null) menu.Stop();
        }

        pauseProgress = Mathf.MoveTowards(pauseProgress, paused && !usePauseTrack ? 1f : 0f,
            Time.unscaledDeltaTime / PauseSpeedTransition);
        float blend = Mathf.SmoothStep(0f, 1f, pauseProgress);
        if (hub != null)
            hub.pitch = Mathf.Lerp(1f, PausedPlaybackSpeed, blend);
        if (HasLevelMusic)
            level.pitch = Mathf.Lerp(timerSpeed + chaseBoost, PausedPlaybackSpeed, blend);
    }

    internal void EndLevel(bool timedOut, bool quotaMet)
    {
        if (levelTrack == null) return;
        bool hasMusic = HasLevelMusic;
        var track = levelTrack;
        levelTrack = null;
        var clip = timedOut ? track.timesUpSting : quotaMet ? track.winningSting : track.losingSting;
        if (clip == null && !hasMusic) return;

        float stingDuration = 0f;
        if (clip != null)
        {
            sting ??= CreateSource("Run Ending Sting");
            sting.clip = clip;
            sting.volume = settings.StingVolume;
            sting.Play();
            stingDuration = clip.length;
        }

        ending = DOTween.Sequence().SetUpdate(true).SetRecyclable(false);
        float fadeDuration = 0f;
        if (hasMusic)
        {
            bool slowDown = clip != null && track.slowDownMusicOnEnding;
            fadeDuration = clip == null ? settings.FadeOutWithoutSting :
                Mathf.Min(stingDuration, slowDown ? settings.EndingSlowdown : StingFadeOut);
            ending.Append(DOTween.To(() => levelGain, SetLevelGain, 0f, fadeDuration).SetEase(Ease.OutQuint));
            if (slowDown)
                ending.Join(DOTween.To(() => level.pitch, pitch => level.pitch = pitch, 0.05f, fadeDuration)
                    .SetEase(Ease.InOutSine));
            ending.AppendCallback(StopLevelSource);
        }
        if (stingDuration > fadeDuration)
            ending.AppendInterval(stingDuration - fadeDuration);

        ending.OnComplete(() =>
        {
            ending = null;
            if (hubRequested) PlayHub();
        });
    }

    private void SetLevelGain(float gain)
    {
        levelGain = gain;
        if (level != null) level.volume = settings.MusicVolume * gain;
    }

    private void StopLevelSource()
    {
        if (level == null) return;
        level.Stop();
        level.clip = null;
    }

    private void PlayMenuTrack(AudioClip clip, string name)
    {
        if (clip == null) return;
        menu ??= CreateSource(name);
        menu.mute = false;
        menu.clip = clip;
        menu.loop = true;
        menu.volume = settings.MusicVolume;
        menu.Play();
    }

    private AudioSource CreateSource(string name)
    {
        var emitter = new GameObject(name);
        emitter.transform.SetParent(owner.transform, false);
        var source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.mute = gameplayMuted;
        source.outputAudioMixerGroup = settings.Output;
        return source;
    }

    private T Pick<T>(IReadOnlyList<T> tracks, System.Predicate<T> usable, bool randomize = true) where T : class
    {
        T selected = null;
        int count = 0;
        foreach (var track in tracks)
        {
            if (!usable(track)) continue;
            if (!randomize) return track;
            if (random.Next(++count) == 0) selected = track;
        }
        return selected;
    }

    internal void Dispose()
    {
        hubFade?.Kill();
        ending?.Kill();
    }
}
