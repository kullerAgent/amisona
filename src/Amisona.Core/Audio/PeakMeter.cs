namespace Amisona.Core.Audio;

/// <summary>
/// The loudest sample since the last read, for the source card's level meter (spec 7). <see cref="Measure"/> runs on
/// the capture thread, <see cref="TakePeak"/> on any other; neither blocks.
/// </summary>
public sealed class PeakMeter
{
    /// <summary>The peak's float bits. Non-negative floats order the same way as their bits, so ints compare them.</summary>
    private int peakBits;

    public void Measure(ReadOnlySpan<float> samples)
    {
        var peak = 0f;
        foreach (var sample in samples)
        {
            var magnitude = Math.Abs(sample);
            if (magnitude > peak)
            {
                peak = magnitude; // NaN never compares greater, so it's skipped
            }
        }

        if (peak == 0f)
        {
            return;
        }

        var bits = BitConverter.SingleToInt32Bits(peak);
        int current;
        do
        {
            current = Volatile.Read(ref peakBits);
            if (current >= bits)
            {
                return;
            }
        }
        while (Interlocked.CompareExchange(ref peakBits, bits, current) != current);
    }

    /// <summary>The loudest magnitude since the last call; 0 when only silence (or nothing) came.</summary>
    public float TakePeak() => BitConverter.Int32BitsToSingle(Interlocked.Exchange(ref peakBits, 0));
}
