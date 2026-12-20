namespace Amisona.Core.Audio;

/// <summary>Converts interleaved audio between channel counts (spec 6.4 step 2).</summary>
public static class ChannelMapper
{
    /// <summary>
    /// Maps whole frames from <paramref name="sourceChannels"/> to <paramref name="destinationChannels"/>.
    /// Mono output averages all channels; otherwise output channel c takes input channel c % sourceChannels
    /// (mono is duplicated, stereo is repeated, extra input channels are dropped).
    /// A trailing partial frame in <paramref name="source"/> is ignored.
    /// <paramref name="source"/> and <paramref name="destination"/> must not overlap.
    /// Returns the number of samples written.
    /// </summary>
    public static int Map(ReadOnlySpan<float> source, int sourceChannels, Span<float> destination, int destinationChannels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sourceChannels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(destinationChannels);
        var frames = source.Length / sourceChannels;
        var needed = frames * destinationChannels;
        if (destination.Length < needed)
        {
            throw new ArgumentException("Destination is too small for the mapped frames.", nameof(destination));
        }

        if (sourceChannels == destinationChannels)
        {
            source[..needed].CopyTo(destination);
            return needed;
        }

        for (var frame = 0; frame < frames; frame++)
        {
            var input = source.Slice(frame * sourceChannels, sourceChannels);
            var output = destination.Slice(frame * destinationChannels, destinationChannels);
            if (destinationChannels == 1)
            {
                var sum = 0f;
                foreach (var sample in input)
                {
                    sum += sample;
                }

                output[0] = sum / sourceChannels;
            }
            else
            {
                for (var channel = 0; channel < destinationChannels; channel++)
                {
                    output[channel] = input[channel % sourceChannels];
                }
            }
        }

        return needed;
    }
}
