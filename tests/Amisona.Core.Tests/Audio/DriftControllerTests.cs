using Amisona.Core.Audio;

namespace Amisona.Core.Tests.Audio;

public class DriftControllerTests
{
    [Fact]
    public void Holds_steady_at_the_target()
    {
        Assert.Equal(1.0, new DriftController(60).Update(60, 0.04), 9);
    }

    [Fact]
    public void Consumes_faster_when_the_buffer_is_too_full()
    {
        Assert.True(new DriftController(60).Update(70, 0.04) > 1.0);
    }

    [Fact]
    public void Consumes_slower_when_the_buffer_runs_low()
    {
        Assert.True(new DriftController(60).Update(50, 0.04) < 1.0);
    }

    [Fact]
    public void Never_corrects_more_than_half_a_percent()
    {
        var controller = new DriftController(60);
        for (var i = 0; i < 1000; i++)
        {
            controller.Update(1000, 0.04);
        }

        Assert.Equal(1.005, controller.Correction, 9);
    }

    [Fact]
    public void A_steady_error_keeps_increasing_the_correction()
    {
        var controller = new DriftController(60);
        controller.Update(65, 1);
        var first = controller.Update(65, 1);
        var second = controller.Update(65, 1);

        Assert.True(second > first);
    }

    [Fact]
    public void Smooths_the_fill_over_about_a_second()
    {
        var controller = new DriftController(60);
        controller.Update(60, 0.04);
        controller.Update(160, 0.04);

        Assert.InRange(controller.SmoothedFillMs, 63, 65);
    }

    [Fact]
    public void ResetFill_jumps_to_the_new_level()
    {
        var controller = new DriftController(60);
        controller.Update(300, 0.04);
        controller.ResetFill(60);

        Assert.Equal(60, controller.SmoothedFillMs, 9);
    }

    [Fact]
    public void The_integral_does_not_wind_up()
    {
        // 100 s pinned far above the target, then 10 s below it: the correction must turn round.
        var controller = new DriftController(60);
        for (var i = 0; i < 2500; i++)
        {
            controller.Update(1000, 0.04);
        }

        for (var i = 0; i < 250; i++)
        {
            controller.Update(40, 0.04);
        }

        Assert.True(controller.Correction < 1.0);
    }
}
