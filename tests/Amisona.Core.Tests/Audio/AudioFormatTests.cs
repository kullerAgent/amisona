using Amisona.Core.Audio;

namespace Amisona.Core.Tests.Audio;

public class AudioFormatTests
{
    [Fact]
    public void SamplesFor_counts_interleaved_samples()
    {
        Assert.Equal(960, new AudioFormat(48000, 2).SamplesFor(10));
    }

    [Fact]
    public void SamplesFor_rounds_to_whole_frames()
    {
        // 44 100 Hz × 1.01 ms = 44.541 frames → 45 frames → 90 samples
        Assert.Equal(90, new AudioFormat(44100, 2).SamplesFor(1.01));
    }

    [Fact]
    public void MillisecondsFor_is_the_inverse()
    {
        Assert.Equal(10.0, new AudioFormat(48000, 2).MillisecondsFor(960), 6);
    }
}
