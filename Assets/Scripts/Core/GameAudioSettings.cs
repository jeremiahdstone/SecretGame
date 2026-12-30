using UnityEngine;
using UnityEngine.Audio;

/// <summary>Shared, saved volume levels for the Music and Sound mixer groups.</summary>
public sealed class GameAudioSettings : MonoBehaviour
{
    private const float MaxMusicGain = 0.5f;

    [SerializeField] private AudioMixer mixer;
    public int MusicPercent { get; private set; }
    public int SoundPercent { get; private set; }

    private void Awake()
    {
        MusicPercent = ReadPercent("audio.music");
        SoundPercent = ReadPercent("audio.sound");
    }

    // Mixer parameters must be applied after Awake, once the audio engine is ready.
    private void Start() => Apply();

    public void Adjust(bool music, int direction)
    {
        int value = Mathf.Clamp((music ? MusicPercent : SoundPercent) + System.Math.Sign(direction) * 5, 0, 100);
        if (music) MusicPercent = value;
        else SoundPercent = value;
        PlayerPrefs.SetInt(music ? "audio.music" : "audio.sound", value);
        PlayerPrefs.Save();
        Apply();
    }

    private static int ReadPercent(string key) =>
        Mathf.Clamp(Mathf.RoundToInt(PlayerPrefs.GetInt(key, 100) / 5f) * 5, 0, 100);

    private void Apply()
    {
        if (mixer == null) return;
        mixer.SetFloat("MusicVolume", Decibels(MusicPercent * MaxMusicGain));
        mixer.SetFloat("SoundVolume", Decibels(SoundPercent));
    }

    private static float Decibels(float percent) => percent == 0f ? -80f : 20f * Mathf.Log10(percent / 100f);
}
