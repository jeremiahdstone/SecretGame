using UnityEngine;
using UnityEngine.Audio;

public sealed class FootstepSounds : ScriptableObject
{
    [SerializeField] private AudioMixerGroup output;
    [SerializeField] private AudioClip[] grass;
    [SerializeField] private AudioClip[] softSurface;
    [SerializeField] private AudioClip[] wood;

    internal AudioMixerGroup Output => output;

    internal AudioClip PickClip(FootstepSurface surface)
    {
        var clips = surface == FootstepSurface.Wood ? wood : surface == FootstepSurface.Path ? softSurface : grass;
        return clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;
    }
}

internal sealed class CharacterFootsteps
{
    private const float PlaybackGain = 0.16f;

    private readonly Transform character;
    private readonly Transform feet;
    private readonly FootstepSounds sounds;
    private readonly NearbyAudio audio;
    private int lastFrame = -1;
    private int stepsThisFrame;

    internal CharacterFootsteps(Transform character, Transform feet, FootstepSounds sounds)
    {
        this.character = character;
        this.feet = feet;
        this.sounds = sounds;
        audio = new NearbyAudio(character, sounds != null ? sounds.Output : null);
    }

    internal Vector2 Position => feet != null ? feet.position : character.position;

    internal bool ShouldPlay(AnimationEvent step)
    {
        if (!NearbyAudio.CanPlay || !step.isFiredByAnimator || step.animatorClipInfo.weight < 0.5f)
            return false;

        // Blend trees and transitions can send the same contact from two clips.
        if (lastFrame != Time.frameCount)
        {
            lastFrame = Time.frameCount;
            stepsThisFrame = 0;
        }
        int contact = 1 << step.intParameter;
        if ((stepsThisFrame & contact) != 0)
            return false;
        stepsThisFrame |= contact;
        return true;
    }

    internal void Play(float volume) => Play(volume, Position, null);

    internal void PlayNearby(float volume, Vector2 position, float? pitch = null, FootstepSurface? surface = null)
    {
        Play(volume * audio.GainAt(position), position, pitch, surface);
    }

    private void Play(float volume, Vector2 position, float? pitch, FootstepSurface? surface = null)
    {
        if (!NearbyAudio.CanPlay || sounds == null || volume <= 0f)
            return;
        var clip = sounds.PickClip(surface ?? FootstepSurfaceMap.At(character.gameObject.scene, position));
        audio.Play(clip, volume * PlaybackGain, pitch);
    }
}
