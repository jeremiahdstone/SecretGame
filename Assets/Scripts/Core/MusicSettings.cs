using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Serialization;

internal enum HubMusicArea { Main, Customization, Shop }

[CreateAssetMenu(menuName = "Secret Game/Music Settings")]
public sealed class MusicSettings : ScriptableObject
{
    [Serializable]
    public sealed class HubTrack
    {
        public AudioClip clip;
        public bool loop = true;
    }

    [Serializable]
    public sealed class LevelTrack
    {
        [FormerlySerializedAs("undetectedTrack")] public AudioClip track;
        [SerializeField, HideInInspector] private AudioClip detectedTrack;
        internal AudioClip Clip => track != null ? track : detectedTrack;
        public AudioClip winningSting;
        public AudioClip losingSting;
        public AudioClip timesUpSting;
        [Tooltip("Slow the music while it fades at the start of the ending sting.")]
        public bool slowDownMusicOnEnding;
    }

    [Header("Menus")]
    [SerializeField, Tooltip("Loops while the main menu is open.")]
    private AudioClip mainMenuMusic;
    [SerializeField, Tooltip("Loops while paused. Leave empty to slow down the current music instead.")]
    private AudioClip pauseMenuMusic;

    [Header("Hub")]
    [SerializeField] private List<HubTrack> hubTracks = new();
    [SerializeField] private HubTrack customizationMusic = new();
    [SerializeField] private HubTrack shopMusic = new();
    [SerializeField, Min(0f)] private float hubFadeOut = 0.35f;

    [Header("Level")]
    [SerializeField] private List<LevelTrack> levelTracks = new();
    [SerializeField, Tooltip("For runs started outside the level setup menu. When disabled, plays the first configured level track.")]
    private bool randomizeLevelTracks = true;
    [FormerlySerializedAs("detectionCrossfade")]
    [SerializeField, Min(0f)] private float chaseSpeedTransition = 1f;
    [SerializeField, Min(0f)] private float fadeOutWithoutSting = 0.45f;
    [SerializeField, Min(0f)] private float endingSlowdown = 1f;

    [Header("Mix")]
    [SerializeField] private AudioMixerGroup output;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.6f;
    [SerializeField, Range(0f, 1f)] private float stingVolume = 0.8f;

    internal AudioClip MainMenuMusic => mainMenuMusic;
    internal AudioClip PauseMenuMusic => pauseMenuMusic;
    internal IReadOnlyList<HubTrack> HubTracks => hubTracks;
    internal HubTrack CustomizationMusic => customizationMusic;
    internal HubTrack ShopMusic => shopMusic;
    internal IReadOnlyList<LevelTrack> LevelTracks => levelTracks;
    internal bool RandomizeLevelTracks => randomizeLevelTracks;
    internal AudioMixerGroup Output => output;
    internal float HubFadeOut => hubFadeOut;
    internal float ChaseSpeedTransition => chaseSpeedTransition;
    internal float FadeOutWithoutSting => fadeOutWithoutSting;
    internal float EndingSlowdown => endingSlowdown;
    internal float MusicVolume => musicVolume;
    internal float StingVolume => stingVolume;
}
