using Amisona.Core.Audio;

namespace Amisona.Core.Tests.Audio;

public class PeakMeterTests
{
    private readonly PeakMeter meter = new();

    [Fact]
    public void Reports_the_loudest_sample_since_the_last_read()
    {
        meter.Measure([0.1f, -0.6f, 0.3f]);
        meter.Measure([0.2f]);

        Assert.Equal(0.6f, meter.TakePeak());
    }

    [Fact]
    public void Starts_over_after_each_read()
    {
        meter.Measure([0.5f]);
        meter.TakePeak();

        Assert.Equal(0f, meter.TakePeak());
    }

    [Fact]
    public void Ignores_samples_that_are_not_numbers()
    {
        meter.Measure([float.NaN, 0.25f]);

        Assert.Equal(0.25f, meter.TakePeak());
    }

    [Fact]
    public void Silence_reads_as_zero()
    {
        meter.Measure(new float[10]);

        Assert.Equal(0f, meter.TakePeak());
    }
}
