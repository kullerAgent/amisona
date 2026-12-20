using Amisona.Core.Audio;

namespace Amisona.Core.Tests.Audio;

public class DelayLineTests
{
    private static readonly AudioFormat Mono1k = new(1000, 1);
    private static readonly AudioFormat Mono48 = new(48000, 1);

    // Plays a 1234.5 Hz sine through a delay line, asking for each delay in turn before a chunk, and returns the
    // largest step between neighbouring output samples. 1234.5 Hz is not a whole number of cycles per millisecond,
    // so any delay change shifts the phase. At amplitude 0.5 the sine itself steps at most
    // 2π·1234.5/48000·0.5 ≈ 0.081; a click shows up as a bigger step.
    private static double LargestStep(int[] delaysMs, int chunkFrames)
    {
        var line = new DelayLine(Mono48, 100, 20);
        var phase = 0.0;
        float[] Chunk(int frames)
        {
            var chunk = new float[frames];
            for (var i = 0; i < frames; i++)
            {
                chunk[i] = (float)(0.5 * Math.Sin(phase));
                phase += 2 * Math.PI * 1234.5 / 48000;
            }

            return chunk;
        }

        var warmUp = Chunk(48000);
        line.Process(warmUp);
        var previous = warmUp[^1];
        double largest = 0;
        foreach (var delay in delaysMs)
        {
            line.SetDelay(delay);
            var chunk = Chunk(chunkFrames);
            line.Process(chunk);
            foreach (var value in chunk)
            {
                largest = Math.Max(largest, Math.Abs(value - previous));
                previous = value;
            }
        }

        return largest;
    }

    [Fact]
    public void Zero_delay_passes_samples_through()
    {
        var line = new DelayLine(Mono1k);
        var samples = new[] { 1f, 2f, 3f };

        line.Process(samples);

        Assert.Equal(new[] { 1f, 2f, 3f }, samples);
    }

    [Fact]
    public void Delays_by_the_set_time()
    {
        var line = new DelayLine(Mono1k, maxDelayMilliseconds: 100, crossfadeMilliseconds: 1);
        line.SetDelay(10);
        var samples = new float[30];
        samples[5] = 1f;

        line.Process(samples);

        Assert.Equal(0.0, samples[5], 5);
        Assert.Equal(1.0, samples[15], 5);
    }

    [Fact]
    public void Changing_the_delay_does_not_click_on_a_steady_signal()
    {
        var line = new DelayLine(Mono1k, maxDelayMilliseconds: 100, crossfadeMilliseconds: 20);
        line.Process(Enumerable.Repeat(0.5f, 200).ToArray());
        line.SetDelay(50);
        var samples = Enumerable.Repeat(0.5f, 100).ToArray();

        line.Process(samples);

        Assert.All(samples, value => Assert.Equal(0.5, value, 5));
    }

    [Fact]
    public void Clamps_to_the_maximum_delay()
    {
        var line = new DelayLine(Mono1k, maxDelayMilliseconds: 100);
        line.SetDelay(5000);
        line.Process(new float[1]);

        Assert.Equal(100, line.DelayMilliseconds);
    }

    [Theory]
    [InlineData(480)]
    [InlineData(960)]
    [InlineData(1920)]
    public void A_delay_change_is_as_smooth_as_the_signal(int chunkFrames) =>
        Assert.InRange(LargestStep([7, 7, 7, 7], chunkFrames), 0, 0.09);

    [Fact]
    public void A_change_that_arrives_mid_crossfade_does_not_click() =>
        // 10 ms chunks against a 20 ms crossfade: the change to 0 ms lands halfway through the fade to 7 ms,
        // as slider drags do against ~20 ms player reads.
        Assert.InRange(LargestStep([7, 0, 7, 0, 0, 0], 480), 0, 0.09);

    [Fact]
    public void An_initial_delay_applies_from_the_very_first_sample()
    {
        // A crossfade is configured, so a delay that was only queued would blend the undelayed signal in.
        var line = new DelayLine(Mono1k, maxDelayMilliseconds: 100, crossfadeMilliseconds: 20, initialDelayMilliseconds: 10);
        var samples = Enumerable.Range(1, 60).Select(i => (float)i).ToArray();

        line.Process(samples);

        Assert.Equal(10, line.DelayMilliseconds);
        for (var i = 0; i < samples.Length; i++)
        {
            // Frame i plays the input from 10 frames earlier: silence at first, then 1, 2, 3, ...
            Assert.Equal(i < 10 ? 0f : i - 9f, samples[i]);
        }
    }

    [Theory]
    [InlineData(5000, 100)]
    [InlineData(-5, 0)]
    public void An_initial_delay_is_clamped_like_a_set_delay(int initial, int expected)
    {
        var line = new DelayLine(Mono1k, maxDelayMilliseconds: 100, initialDelayMilliseconds: initial);

        Assert.Equal(expected, line.DelayMilliseconds);
        var samples = new float[300];
        samples[0] = 1f;
        line.Process(samples);
        Assert.Equal(1f, samples[expected]);
    }

    [Fact]
    public void The_maximum_delay_is_exact()
    {
        var line = new DelayLine(Mono1k, maxDelayMilliseconds: 100, crossfadeMilliseconds: 1);
        line.SetDelay(100);
        var samples = new float[400];
        samples[50] = 1f;

        line.Process(samples);

        Assert.Equal(1f, samples[150]);
    }
}
