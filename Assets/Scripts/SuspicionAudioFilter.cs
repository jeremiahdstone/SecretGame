using UnityEngine;

/// <summary>Processes only the dedicated suspicion source, leaving the guard's other sounds alone.</summary>
public sealed class SuspicionAudioFilter : MonoBehaviour
{
    internal volatile SuspicionPlayback Playback;

    private void OnAudioFilterRead(float[] data, int channels) => Playback?.Read(data, channels);
}
