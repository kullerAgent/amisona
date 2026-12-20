namespace Amisona.Core.Audio;

/// <summary>Sample rate and channel count of interleaved 32-bit float audio.</summary>
public readonly record struct AudioFormat(int SampleRate, int Channels)
{
    /// <summary>Interleaved samples (whole frames × channels) in the given duration.</summary>
    public int SamplesFor(double milliseconds) =>
        (int)Math.Round(SampleRate * milliseconds / 1000.0) * Channels;

    /// <summary>Duration in milliseconds of the given number of interleaved samples.</summary>
    public double MillisecondsFor(int samples) =>
        samples / (double)Channels * 1000.0 / SampleRate;
}
