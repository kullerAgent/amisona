namespace Amisona.Core.Audio;

/// <summary>
/// Delays audio by 0–max ms (spec 6.4 step 4). A change crossfades from the old delay to the new one,
/// so it doesn't click. A change that arrives during a crossfade waits until the crossfade ends; only the latest
/// waiting value is kept. <see cref="SetDelay"/> is safe from any thread; <see cref="Process"/> runs on the audio thread.
/// </summary>
public sealed class DelayLine
{
    private readonly int channels;
    private readonly int sampleRate;
    private readonly int capacityFrames;
    private readonly int fadeFrames;
    private readonly float[] history;
    private int writeFrame;
    private int delayFrames;
    private int previousDelayFrames;
    private int fadeRemaining;
    private int pendingMilliseconds = -1;

    /// <param name="initialDelayMilliseconds">
    /// The delay from the very first sample, with no crossfade. <see cref="SetDelay"/> would only queue a change that
    /// crossfades from 0 ms over the first <paramref name="crossfadeMilliseconds"/>, letting the undelayed signal through.
    /// </param>
    public DelayLine(AudioFormat format, int maxDelayMilliseconds = 500, double crossfadeMilliseconds = 20, int initialDelayMilliseconds = 0)
    {
        channels = format.Channels;
        sampleRate = format.SampleRate;
        MaxDelayMilliseconds = maxDelayMilliseconds;
        capacityFrames = (int)((long)format.SampleRate * maxDelayMilliseconds / 1000) + 1;
        fadeFrames = Math.Max(1, (int)(format.SampleRate * crossfadeMilliseconds / 1000));
        history = new float[capacityFrames * channels];
        DelayMilliseconds = Math.Clamp(initialDelayMilliseconds, 0, maxDelayMilliseconds);
        delayFrames = Math.Min(capacityFrames - 1, (int)((long)sampleRate * DelayMilliseconds / 1000));
    }

    public int MaxDelayMilliseconds { get; }

    /// <summary>The delay in effect (updated when the audio thread picks up a change).</summary>
    public int DelayMilliseconds { get; private set; }

    public void SetDelay(int milliseconds) =>
        Volatile.Write(ref pendingMilliseconds, Math.Clamp(milliseconds, 0, MaxDelayMilliseconds));

    public void Process(Span<float> samples)
    {
        // Taking a new delay mid-crossfade would jump from the half-blend to the new tap and click.
        if (fadeRemaining == 0)
        {
            var pending = Interlocked.Exchange(ref pendingMilliseconds, -1);
            if (pending >= 0 && pending != DelayMilliseconds)
            {
                DelayMilliseconds = pending;
                previousDelayFrames = delayFrames;
                delayFrames = Math.Min(capacityFrames - 1, (int)((long)sampleRate * pending / 1000));
                fadeRemaining = fadeFrames;
            }
        }

        var frames = samples.Length / channels;
        for (var frame = 0; frame < frames; frame++)
        {
            var current = samples.Slice(frame * channels, channels);
            current.CopyTo(history.AsSpan(writeFrame * channels, channels));
            var newPosition = (writeFrame - delayFrames + capacityFrames) % capacityFrames;
            if (fadeRemaining > 0)
            {
                var oldPosition = (writeFrame - previousDelayFrames + capacityFrames) % capacityFrames;
                var t = 1f - fadeRemaining / (float)fadeFrames;
                for (var channel = 0; channel < channels; channel++)
                {
                    current[channel] = history[oldPosition * channels + channel] * (1 - t) +
                                       history[newPosition * channels + channel] * t;
                }

                fadeRemaining--;
            }
            else
            {
                for (var channel = 0; channel < channels; channel++)
                {
                    current[channel] = history[newPosition * channels + channel];
                }
            }

            writeFrame = (writeFrame + 1) % capacityFrames;
        }
    }
}
