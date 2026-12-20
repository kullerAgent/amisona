using Amisona.Core.Audio;
using Amisona.Core.Hosting;

namespace Amisona.Core.Tests.Hosting;

public class LatencyEstimateTests
{
    [Theory]
    [InlineData(90, 0, 140)] // 10 ms poll + 90 ms margin + 40 ms player
    [InlineData(87.5, 25, 162.5)]
    public void Adds_the_poll_the_buffered_audio_the_delay_and_the_player(double smoothedFill, int delay, double expected)
    {
        var stats = new PipelineStats(0, 0, smoothedFill, smoothedFill, 1, 0);

        Assert.Equal(expected, LatencyEstimate.Milliseconds(stats, delay));
    }
}
