using System;
using System.Threading;

/// <summary>Crossfades short sections of the buildup clip so tempo and pitch can change independently.</summary>
internal sealed class SuspicionPlayback
{
    private readonly float[] samples;
    private readonly int channels;
    private readonly int sampleFrames;
    private readonly int hopFrames;
    private readonly int alignmentRange;
    private readonly int alignmentStride;
    private readonly float sourceFramesPerOutputFrame;

    private volatile float speed = 1f;
    private volatile float pitch = 1f;
    private int playVersion;
    private int renderedVersion = -1;
    private int grainFrame;
    private double nextStart;
    private double currentStart;
    private double previousTail;
    private float currentPitch;
    private float previousPitch;
    private bool hasPreviousGrain;

    internal SuspicionPlayback(float[] samples, int channels, int frequency, int outputFrequency)
    {
        this.samples = samples;
        this.channels = channels;
        sampleFrames = samples.Length / channels;
        hopFrames = Math.Max(1, outputFrequency / 50);
        alignmentRange = Math.Max(1, frequency / 160);
        alignmentStride = Math.Max(1, frequency / 4000);
        sourceFramesPerOutputFrame = (float)frequency / outputFrequency;
    }

    internal void SetMotion(float speed, float pitch)
    {
        this.speed = speed;
        this.pitch = pitch;
    }

    internal void Restart() => Interlocked.Increment(ref playVersion);

    // Unity runs this callback on the audio thread. Only the rate, pitch, and restart request are shared.
    internal void Read(float[] buffer, int outputChannels)
    {
        if (sampleFrames == 0 || outputChannels <= 0)
            return;

        int version = Volatile.Read(ref playVersion);
        if (renderedVersion != version)
        {
            renderedVersion = version;
            grainFrame = 0;
            currentStart = 0d;
            currentPitch = pitch * sourceFramesPerOutputFrame;
            nextStart = hopFrames * speed * sourceFramesPerOutputFrame;
            hasPreviousGrain = false;
        }

        for (int i = 0; i < buffer.Length; i += outputChannels)
        {
            if (grainFrame == hopFrames)
                AdvanceGrain();

            float blend = hasPreviousGrain ? (float)grainFrame / hopFrames : 1f;
            for (int channel = 0; channel < outputChannels; channel++)
            {
                int sourceChannel = Math.Min(channel, channels - 1);
                float current = Sample(currentStart + grainFrame * currentPitch, sourceChannel);
                float previous = hasPreviousGrain ? Sample(previousTail + grainFrame * previousPitch, sourceChannel) : current;
                buffer[i + channel] = previous + (current - previous) * blend;
            }
            grainFrame++;
        }
    }

    private void AdvanceGrain()
    {
        previousTail = currentStart + hopFrames * currentPitch;
        previousPitch = currentPitch;
        currentPitch = pitch * sourceFramesPerOutputFrame;
        currentStart = AlignToPreviousGrain(nextStart);
        nextStart = (nextStart + hopFrames * speed * sourceFramesPerOutputFrame) % sampleFrames;
        hasPreviousGrain = true;
        grainFrame = 0;
    }

    // Match the start of the new section to the tail of the old one to avoid abrupt waveform jumps.
    private double AlignToPreviousGrain(double nominalStart)
    {
        int bestOffset = 0;
        float bestError = AlignmentError(nominalStart);
        for (int offset = -alignmentRange; offset <= alignmentRange; offset += alignmentStride)
        {
            float error = AlignmentError(nominalStart + offset);
            if (error < bestError)
            {
                bestOffset = offset;
                bestError = error;
            }
        }
        int coarseOffset = bestOffset;
        for (int offset = coarseOffset - alignmentStride + 1; offset < coarseOffset + alignmentStride; offset++)
        {
            float error = AlignmentError(nominalStart + offset);
            if (error < bestError)
            {
                bestOffset = offset;
                bestError = error;
            }
        }
        return nominalStart + bestOffset;
    }

    private float AlignmentError(double start)
    {
        float error = 0f;
        for (int frame = 0; frame < hopFrames / 4; frame += alignmentStride)
        {
            float difference = Sample(previousTail + frame * previousPitch, 0) - Sample(start + frame * currentPitch, 0);
            error += difference * difference;
        }
        return error;
    }

    private float Sample(double frame, int channel)
    {
        int wholeFrame = (int)Math.Floor(frame);
        int first = wholeFrame % sampleFrames;
        if (first < 0)
            first += sampleFrames;
        int next = (first + 1) % sampleFrames;
        float from = samples[first * channels + channel];
        return from + (samples[next * channels + channel] - from) * (float)(frame - wholeFrame);
    }
}
