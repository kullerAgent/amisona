using Amisona.Core.Audio;

namespace Amisona.Core.Tests.Audio;

public class RingBufferTests
{
    [Fact]
    public void Reads_back_what_was_written_in_order()
    {
        var ring = new RingBuffer(8);
        ring.Write([1f, 2f, 3f]);
        var output = new float[3];

        Assert.Equal(3, ring.Read(output));
        Assert.Equal(new[] { 1f, 2f, 3f }, output);
        Assert.Equal(0, ring.Count);
    }

    [Fact]
    public void Wraps_around_the_end_of_its_storage()
    {
        var ring = new RingBuffer(4);
        ring.Write([1f, 2f, 3f]);
        ring.Read(new float[2]);
        ring.Write([4f, 5f, 6f]);
        var output = new float[4];

        Assert.Equal(4, ring.Read(output));
        Assert.Equal(new[] { 3f, 4f, 5f, 6f }, output);
    }

    [Fact]
    public void Write_stops_when_full()
    {
        var ring = new RingBuffer(3);

        Assert.Equal(3, ring.Write([1f, 2f, 3f, 4f, 5f]));
        Assert.Equal(3, ring.Count);
        var output = new float[3];
        ring.Read(output);
        Assert.Equal(new[] { 1f, 2f, 3f }, output);
    }

    [Fact]
    public void Read_returns_only_what_is_available()
    {
        var ring = new RingBuffer(4);
        ring.Write([1f, 2f]);

        Assert.Equal(2, ring.Read(new float[4]));
    }

    [Fact]
    public void TrimTo_drops_the_oldest_samples()
    {
        var ring = new RingBuffer(8);
        ring.Write([1f, 2f, 3f, 4f, 5f]);

        Assert.Equal(3, ring.TrimTo(2));
        var output = new float[2];
        ring.Read(output);
        Assert.Equal(new[] { 4f, 5f }, output);
    }

    [Fact]
    public void TrimTo_works_when_the_kept_samples_wrap_around_the_storage()
    {
        var ring = new RingBuffer(4);
        ring.Write([1f, 2f, 3f, 4f]);
        ring.Read(new float[3]); // start is now 3
        ring.Write([5f, 6f, 7f]); // holds 4, 5, 6, 7, wrapped

        Assert.Equal(2, ring.TrimTo(2));
        var output = new float[2];
        Assert.Equal(2, ring.Read(output));
        Assert.Equal(new[] { 6f, 7f }, output);
        ring.Write([8f]); // the storage must still be usable after the trim
        Assert.Equal(1, ring.Count);
    }

    [Fact]
    public void TrimTo_keeps_everything_when_keep_is_at_least_the_count()
    {
        var ring = new RingBuffer(4);
        ring.Write([1f, 2f]);

        Assert.Equal(0, ring.TrimTo(2));
        Assert.Equal(0, ring.TrimTo(5));
        Assert.Equal(2, ring.Count);
    }

    [Fact]
    public void TrimTo_zero_clears_the_buffer()
    {
        var ring = new RingBuffer(4);
        ring.Write([1f, 2f]);

        Assert.Equal(2, ring.TrimTo(0));
        Assert.Equal(0, ring.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_rejects_a_non_positive_capacity(int capacity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RingBuffer(capacity));
    }

    [Fact]
    public async Task Concurrent_writer_reader_and_trimmer_never_corrupt_or_reorder_samples()
    {
        const int total = 400_000;
        var ring = new RingBuffer(1024);
        var writer = Task.Run(() =>
        {
            var chunk = new float[100];
            var next = 0;
            while (next < total)
            {
                var n = Math.Min(chunk.Length, total - next);
                for (var i = 0; i < n; i++)
                {
                    chunk[i] = next + i;
                }

                if (next % 1000 == 0)
                {
                    ring.TrimTo(512); // the capture thread trims on overrun, as OutputPipeline.Write does
                }

                var written = ring.Write(chunk.AsSpan(0, n));
                next += written;
                if (written == 0)
                {
                    Thread.Yield();
                }
            }
        });
        var reader = Task.Run(() =>
        {
            var buffer = new float[128];
            var last = -1f;
            while (!writer.IsCompleted || ring.Count > 0)
            {
                var n = ring.Read(buffer);
                for (var i = 0; i < n; i++)
                {
                    Assert.True(buffer[i] > last, $"sample {buffer[i]} came after {last}");
                    last = buffer[i];
                }

                if (n == 0)
                {
                    Thread.Yield();
                }
            }
        });

        await Task.WhenAll(writer, reader).WaitAsync(TimeSpan.FromSeconds(30));
    }
}
