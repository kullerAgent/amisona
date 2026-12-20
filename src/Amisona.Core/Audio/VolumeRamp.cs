namespace Amisona.Core.Audio;

/// <summary>Applies a volume with a perceptual curve and click-free ramps (spec 6.4 step 5).</summary>
public sealed class VolumeRamp
{
    private readonly int channels;
    private readonly int rampFrames;
    private float current;
    private float target;
    private float step;
    private int remaining;
    private int pendingPercent = -1;

    public VolumeRamp(AudioFormat format, int percent = 100, double rampMilliseconds = 20)
    {
        channels = format.Channels;
        rampFrames = Math.Max(1, (int)(format.SampleRate * rampMilliseconds / 1000));
        Percent = Math.Clamp(percent, 0, 100);
        current = target = GainFor(Percent);
    }

    /// <summary>The volume in effect (updated when the audio thread picks up a change).</summary>
    public int Percent { get; private set; }

    /// <summary>gain = (percent / 100)³, so 50 % is about −18 dB.</summary>
    public static float GainFor(int percent)
    {
        var p = Math.Clamp(percent, 0, 100) / 100f;
        return p * p * p;
    }

    /// <summary>Requests a new volume; safe to call from any thread.</summary>
    public void SetPercent(int percent) => Volatile.Write(ref pendingPercent, Math.Clamp(percent, 0, 100));

    public void Process(Span<float> samples)
    {
        var pending = Interlocked.Exchange(ref pendingPercent, -1);
        if (pending >= 0)
        {
            Percent = pending;
            target = GainFor(pending);
            remaining = rampFrames;
            step = (target - current) / rampFrames;
        }

        var frames = samples.Length / channels;
        for (var frame = 0; frame < frames; frame++)
        {
            if (remaining > 0)
            {
                current += step;
                if (--remaining == 0)
                {
                    current = target;
                }
            }

            for (var channel = 0; channel < channels; channel++)
            {
                samples[frame * channels + channel] *= current;
            }
        }
    }
}
