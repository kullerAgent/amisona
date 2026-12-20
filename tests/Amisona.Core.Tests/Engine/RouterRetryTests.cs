using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Settings;

namespace Amisona.Core.Tests.Engine;

/// <summary>How long the Router waits before trying a failing capture or output again.</summary>
public class RouterRetryTests
{
    private static readonly AudioFormat Stereo48 = new(48000, 2);
    private static readonly SavedDevice Source = new("src", "Headphones (Headphones A)");

    private readonly FakeCatalog catalog = new();
    private readonly FakeCaptureFactory captures = new(Stereo48);
    private readonly FakeOutputFactory outputs = new();
    private readonly ImmediateDispatcher dispatcher = new();
    private readonly Router router;

    public RouterRetryTests()
    {
        router = new Router(catalog, captures, outputs, dispatcher);
        catalog.Add("src", "Headphones (Headphones A)");
        catalog.Add("b", "Headphones (My Earbuds)");
    }

    private void StartWithEarbuds()
    {
        router.Configure(Source, [new OutputSettings("b", "Headphones (My Earbuds)")]);
        router.Start();
    }

    [Fact]
    public void Capture_retries_back_off_to_thirty_seconds_and_start_over_after_ten_seconds_of_running()
    {
        captures.Fails = true;
        StartWithEarbuds();
        var delays = new List<double>();
        for (var i = 0; i < 6; i++)
        {
            delays.Add(Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);
            dispatcher.RunScheduled();
        }

        Assert.Equal(new[] { 2.0, 4, 8, 16, 30, 30 }, delays);

        captures.Fails = false;
        dispatcher.RunScheduled();
        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal(TimeSpan.FromSeconds(10), Assert.Single(dispatcher.Scheduled).Delay);

        dispatcher.RunScheduled(); // it ran for ten seconds
        captures.Created.Last().Fail("capture stopped");
        Assert.Equal(TimeSpan.FromSeconds(2), Assert.Single(dispatcher.Scheduled).Delay);
    }

    [Fact]
    public void Starting_again_retries_the_capture_after_two_seconds_and_drops_the_old_retry()
    {
        captures.Fails = true;
        StartWithEarbuds();
        dispatcher.RunScheduled();
        dispatcher.RunScheduled(); // the 2 and 4 s retries failed; an 8 s one is pending
        router.Stop();

        router.Start();

        Assert.Equal(TimeSpan.FromSeconds(2), dispatcher.Scheduled.Last().Delay);
        dispatcher.RunScheduled(); // the old 8 s retry does nothing; the new one fails once more
        Assert.Equal(TimeSpan.FromSeconds(4), Assert.Single(dispatcher.Scheduled).Delay);
    }

    [Fact]
    public void A_new_source_that_fails_is_retried_after_two_seconds()
    {
        catalog.Add("spdif", "Digital Output (USB Audio)");
        captures.Fails = true;
        StartWithEarbuds();
        dispatcher.RunScheduled();
        dispatcher.RunScheduled(); // an 8 s retry of the old source is pending

        router.SetCaptureDevice(new SavedDevice("spdif", "Digital Output (USB Audio)"));

        Assert.Equal(TimeSpan.FromSeconds(2), dispatcher.Scheduled.Last().Delay);
        dispatcher.RunScheduled();
        Assert.Equal(TimeSpan.FromSeconds(4), Assert.Single(dispatcher.Scheduled).Delay);
    }

    [Fact]
    public void Starting_again_retries_a_failing_output_after_two_seconds_and_drops_the_old_retry()
    {
        outputs.StartFault = ("device invalidated", true);
        StartWithEarbuds();
        dispatcher.RunScheduled();
        dispatcher.RunScheduled(); // the 2 and 4 s retries failed; an 8 s one is pending
        router.Stop();

        router.Start();

        Assert.Equal(TimeSpan.FromSeconds(2), dispatcher.Scheduled.Last().Delay);
        dispatcher.RunScheduled();
        Assert.Equal(TimeSpan.FromSeconds(4), Assert.Single(dispatcher.Scheduled).Delay);
    }
}
