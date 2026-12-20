using Amisona.Core.Audio;

namespace Amisona.Core.Tests.Audio;

public class VolumeRampTests
{
    private static readonly AudioFormat Mono1k = new(1000, 1);

    [Theory]
    [InlineData(100, 1.0)]
    [InlineData(0, 0.0)]
    [InlineData(50, 0.125)]
    public void GainFor_uses_a_cubic_curve(int percent, double expected)
    {
        Assert.Equal(expected, VolumeRamp.GainFor(percent), 5);
    }

    [Fact]
    public void Full_volume_leaves_samples_unchanged()
    {
        var ramp = new VolumeRamp(Mono1k);
        var samples = new[] { 0.5f, -0.5f };

        ramp.Process(samples);

        Assert.Equal(new[] { 0.5f, -0.5f }, samples);
    }

    [Fact]
    public void A_change_glides_over_the_ramp_time()
    {
        var ramp = new VolumeRamp(Mono1k, percent: 100, rampMilliseconds: 10);
        ramp.SetPercent(0);
        var samples = Enumerable.Repeat(1f, 20).ToArray();

        ramp.Process(samples);

        Assert.Equal(0.9, samples[0], 4);
        Assert.Equal(0.5, samples[4], 4);
        Assert.Equal(0.0, samples[9], 5);
        Assert.Equal(0.0, samples[19], 5);
    }

    [Fact]
    public void A_stereo_ramp_takes_the_same_time_as_mono()
    {
        var ramp = new VolumeRamp(new AudioFormat(1000, 2), percent: 100, rampMilliseconds: 10);
        ramp.SetPercent(0);
        var samples = Enumerable.Repeat(1f, 40).ToArray();

        ramp.Process(samples);

        // Frame 4 is halfway (both channels); frame 9 ends the 10-frame ramp.
        Assert.Equal(0.5, samples[8], 4);
        Assert.Equal(0.5, samples[9], 4);
        Assert.Equal(0.0, samples[18], 5);
    }

    [Fact]
    public void Percent_is_clamped()
    {
        var ramp = new VolumeRamp(Mono1k);
        ramp.SetPercent(150);
        ramp.Process(new float[1]);

        Assert.Equal(100, ramp.Percent);
    }
}
