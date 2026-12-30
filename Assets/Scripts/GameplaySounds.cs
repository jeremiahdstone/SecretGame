using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public sealed class GameplaySounds : ScriptableObject
{
    [SerializeField] private AudioMixerGroup output;
    [SerializeField] private AudioClip[] curious;
    [SerializeField] private AudioClip[] detected;
    [SerializeField] private AudioClip suspicionBuildup;
    [SerializeField] private AudioClip playerHit;
    [SerializeField] private AudioClip attackWhoosh;
    [SerializeField] private AudioClip attackHit;
    [SerializeField] private AudioClip slideLand;
    [SerializeField] private AudioClip bushEnter;
    [SerializeField] private AudioClip bushExit;

    private float[] suspicionSamples;

    internal AudioMixerGroup Output => output;
    internal AudioClip Curious => Pick(curious);
    internal AudioClip Detected => Pick(detected);
    internal AudioClip SuspicionBuildup => suspicionBuildup;
    internal AudioClip PlayerHit => playerHit;
    internal AudioClip AttackWhoosh => attackWhoosh;
    internal AudioClip AttackHit => attackHit;
    internal AudioClip SlideLand => slideLand;
    internal AudioClip BushEnter => bushEnter;
    internal AudioClip BushExit => bushExit;

    internal float[] SuspicionSamples
    {
        get
        {
            if (suspicionSamples == null && suspicionBuildup != null)
            {
                if (suspicionBuildup.loadState == AudioDataLoadState.Unloaded)
                    suspicionBuildup.LoadAudioData();
                if (suspicionBuildup.loadState == AudioDataLoadState.Loaded)
                {
                    int sampleCount = suspicionBuildup.samples * suspicionBuildup.channels;
                    if (sampleCount <= 0)
                        return null;
                    var samples = new float[sampleCount];
                    if (suspicionBuildup.GetData(samples, 0))
                        suspicionSamples = samples;
                }
            }
            return suspicionSamples;
        }
    }

    private static AudioClip Pick(AudioClip[] clips) =>
        clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;
}

internal sealed class NearbyAudio
{
    private readonly Transform emitter;
    private readonly AudioMixerGroup output;
    private readonly List<AudioSource> sources = new();

    internal NearbyAudio(Transform emitter, AudioMixerGroup output)
    {
        this.emitter = emitter;
        this.output = output;
    }

    internal static bool CanPlay => Time.deltaTime > 0f && !FadeHandler.IsTransitioning && !GameMenu.BlocksGameplay;

    internal float GainAt(Vector2 position)
    {
        // The shared audio listener can sit between widely separated local players.
        float distance = LocalMultiplayer.NearestPlayerDistance(emitter.gameObject.scene, position, 9f);
        return 1f - Mathf.InverseLerp(2f, 9f, distance);
    }

    internal void PlayNearby(AudioClip clip, float volume, Vector2 position) =>
        Play(clip, volume * GainAt(position));

    internal void Play(AudioClip clip, float volume, float? pitch = null)
    {
        if (!CanPlay || clip == null || volume <= 0f)
            return;

        // Each overlapping clip keeps its own pitch.
        var source = sources.Find(voice => !voice.isPlaying);
        if (source == null)
        {
            source = emitter.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = output;
            sources.Add(source);
        }
        source.pitch = pitch ?? Random.Range(0.9f, 1.1f);
        source.PlayOneShot(clip, volume);
    }
}
