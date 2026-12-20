namespace Amisona.Core.Audio;

/// <summary>
/// Fixed-size FIFO of float samples.
/// Not frame-aware: capacity and every Write/Read/TrimTo length must be whole frames, or interleaved channels swap.
/// All members are mutually exclusive through one lock; the capture thread may call Write and TrimTo,
/// the player thread Read and TrimTo.
/// </summary>
public sealed class RingBuffer
{
    private readonly float[] data;
    private readonly object gate = new();
    private int start;
    private int count;

    public RingBuffer(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        data = new float[capacity];
    }

    public int Capacity => data.Length;

    public int Count
    {
        get
        {
            lock (gate)
            {
                return count;
            }
        }
    }

    /// <summary>Appends samples; returns how many fit (the rest are dropped).</summary>
    public int Write(ReadOnlySpan<float> source)
    {
        lock (gate)
        {
            var toWrite = Math.Min(source.Length, data.Length - count);
            var end = (start + count) % data.Length;
            var first = Math.Min(toWrite, data.Length - end);
            source[..first].CopyTo(data.AsSpan(end));
            source.Slice(first, toWrite - first).CopyTo(data);
            count += toWrite;
            return toWrite;
        }
    }

    /// <summary>Moves up to destination.Length of the oldest samples into destination; returns how many.</summary>
    public int Read(Span<float> destination)
    {
        lock (gate)
        {
            var toRead = Math.Min(destination.Length, count);
            var first = Math.Min(toRead, data.Length - start);
            data.AsSpan(start, first).CopyTo(destination);
            data.AsSpan(0, toRead - first).CopyTo(destination[first..]);
            start = (start + toRead) % data.Length;
            count -= toRead;
            return toRead;
        }
    }

    /// <summary>Drops the oldest samples so at most <paramref name="keep"/> remain; returns how many were dropped.</summary>
    public int TrimTo(int keep)
    {
        lock (gate)
        {
            var drop = Math.Max(0, count - Math.Max(0, keep));
            start = (start + drop) % data.Length;
            count -= drop;
            return drop;
        }
    }
}
