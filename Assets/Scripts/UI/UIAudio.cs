using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public sealed class UIAudio : ScriptableObject
{
    [SerializeField] private AudioMixerGroup output;
    [SerializeField] private AudioClip press;
    [SerializeField] private AudioClip bigPress;
    [SerializeField] private AudioClip menuOpen;
    [SerializeField] private AudioClip menuClose;
    [SerializeField] private AudioClip pause;
    [SerializeField] private AudioClip unpause;
    [SerializeField] private AudioClip clockTick;
    [SerializeField] private AudioClip roundStartWhistle;
    [SerializeField] private AudioClip success;
    [SerializeField] private AudioClip sell;
    [SerializeField] private AudioClip cancel;
    [SerializeField] private AudioClip purchase;

    private static UIAudio sounds;
    private static GameObject soundPlayer;
    private static readonly List<AudioSource> sources = new();

    private static UIAudio Sounds => sounds != null ? sounds : sounds = Resources.Load<UIAudio>("UIAudio");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        sounds = null;
        soundPlayer = null;
        sources.Clear();
    }

    internal static void PlayPress(float minPitch = 0.9f, float maxPitch = 1.1f)
    {
        var audio = Sounds;
        if (audio != null)
            audio.Play(audio.press, 0.2f, Random.Range(minPitch, maxPitch));
    }

    internal static void PlayBigPress(float minPitch = 0.8f, float maxPitch = 1f)
    {
        var audio = Sounds;
        if (audio != null)
            audio.Play(audio.bigPress, 0.14f, Random.Range(minPitch, maxPitch));
    }

    internal static void PlayMenu(bool opening, bool pauseMenu = false)
    {
        var audio = Sounds;
        if (audio == null)
            return;
        var clip = pauseMenu ? (opening ? audio.pause : audio.unpause) : (opening ? audio.menuOpen : audio.menuClose);
        audio.Play(clip, 0.22f, Random.Range(0.9f, 1.1f));
    }

    internal static void PlayManholeExit()
    {
        var audio = Sounds;
        if (audio != null)
            audio.Play(audio.menuClose, 0.14f, 0.5f);
    }

    internal static void PlayClockTick()
    {
        var audio = Sounds;
        if (audio != null)
            audio.Play(audio.clockTick, 0.2f, 1f);
    }

    internal static void PlayRoundWhistle(float pitch)
    {
        var audio = Sounds;
        if (audio != null)
            audio.Play(audio.roundStartWhistle, 0.2f, pitch);
    }

    internal static void PlaySuccess(float pitch = 1f)
    {
        var audio = Sounds;
        if (audio != null)
            audio.Play(audio.success, 0.3f, pitch);
    }

    internal static void PlaySell(float pitch)
    {
        var audio = Sounds;
        if (audio != null)
            audio.Play(audio.sell, 0.12f, pitch);
    }

    internal static void PlayCancel()
    {
        var audio = Sounds;
        if (audio != null) audio.Play(audio.cancel, 0.3f, 1f);
    }

    internal static void PlayPurchase()
    {
        var audio = Sounds;
        if (audio != null) audio.Play(audio.purchase, 0.3f, 1f);
    }

    private void Play(AudioClip clip, float volume, float pitch)
    {
        if (clip == null || !Application.isPlaying)
            return;
        if (soundPlayer == null)
        {
            soundPlayer = new GameObject("UI Audio");
            DontDestroyOnLoad(soundPlayer);
            sources.Clear();
        }

        // A press and a menu transition can start together and need independent pitches.
        var source = sources.Find(voice => voice != null && !voice.isPlaying);
        if (source == null)
        {
            source = soundPlayer.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.ignoreListenerPause = true;
            source.outputAudioMixerGroup = output;
            sources.Add(source);
        }
        source.pitch = pitch;
        source.clip = clip;
        source.volume = volume;
        source.Play();
    }
}
