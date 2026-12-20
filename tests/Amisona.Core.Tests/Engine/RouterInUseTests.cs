using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Settings;

namespace Amisona.Core.Tests.Engine;

/// <summary>
/// Addendum 4.1: an output that reports exclusive mode (0x8889000A) right after its device appeared waits it out as
/// "Connecting…", with timed retries after 1, 2 and 4 s, before it shows the error.
/// </summary>
public class RouterInUseTests
{
    private static readonly AudioFormat Stereo48 = new(48000, 2);
    private static readonly SavedDevice Source = new("src", "Headphones (Headphones A)");

    private readonly FakeCatalog catalog = new();
    private readonly FakeCaptureFactory captures = new(Stereo48);
    private readonly FakeOutputFactory outputs = new();
    private readonly ImmediateDispatcher dispatcher = new();
    private readonly FakeClock clock = new();
    private readonly Router router;

    public RouterInUseTests()
    {
        router = new Router(catalog, captures, outputs, dispatcher, clock);
        catalog.Add("src", "Headphones (Headphones A)");
        catalog.Add("b", "Headphones (My Earbuds)");
    }

    private OutputSlot Slot => router.Outputs.Single();

    private void StartWithEarbuds()
    {
        router.Configure(Source, [new OutputSettings("b", "Headphones (My Earbuds)")]);
        router.Start();
    }

    /// <summary>Lets the one scheduled retry fall due after its wait, and returns that wait in seconds.</summary>
    private double RunRetry()
    {
        var delay = Assert.Single(dispatcher.Scheduled).Delay;
        clock.Advance(delay.TotalSeconds);
        dispatcher.RunScheduled();
        return delay.TotalSeconds;
    }

    [Fact]
    public void An_in_use_start_right_after_sharing_starts_waits_and_retries_after_one_two_and_four_seconds()
    {
        outputs.InUseStarts = 10;

        StartWithEarbuds();
        Assert.Equal(OutputState.Waiting, Slot.State);
        Assert.True(Slot.Connecting);
        Assert.Null(Slot.Error);

        Assert.Equal(1, RunRetry());
        Assert.True(Slot.Connecting);
        Assert.Equal(2, RunRetry());
        Assert.Equal(4, RunRetry());

        Assert.Equal(OutputState.Error, Slot.State);
        Assert.False(Slot.Connecting);
        Assert.Equal(FakeOutput.InUseReason, Slot.Error);
        Assert.Empty(dispatcher.Scheduled);
        Assert.Equal(4, outputs.For("b").StartFormats.Count);
    }

    [Fact]
    public void A_retry_that_works_plays_and_ends_the_wait()
    {
        outputs.InUseStarts = 2;

        StartWithEarbuds();
        RunRetry();
        RunRetry();

        Assert.Equal(OutputState.Playing, Slot.State);
        Assert.False(Slot.Connecting);
        Assert.Empty(dispatcher.Scheduled);
    }

    [Fact]
    public void The_device_lost_backoff_is_untouched()
    {
        outputs.InUseStarts = 1;
        StartWithEarbuds();
        RunRetry();
        Assert.Equal(OutputState.Playing, Slot.State);

        outputs.For("b").Fail("device invalidated", deviceLost: true);

        Assert.Equal(2, Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);
    }

    [Fact]
    public void A_retry_that_fails_as_device_lost_ends_the_wait_and_the_next_in_use_failure_starts_a_fresh_one()
    {
        outputs.InUseStarts = 1;
        StartWithEarbuds();
        outputs.For("b").StartFault = ("device invalidated", true);

        RunRetry();
        Assert.Equal(OutputState.Waiting, Slot.State);
        Assert.False(Slot.Connecting);
        Assert.Equal(2, Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);

        // The device-lost retry fails "in use", still inside the window sharing opened (3 s ago).
        outputs.For("b").StartFault = null;
        outputs.For("b").InUseStarts = 1;
        RunRetry();

        Assert.True(Slot.Connecting);
        Assert.Equal(1, Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);
    }

    [Fact]
    public void A_retry_that_fails_for_another_reason_ends_the_wait_and_try_again_then_shows_the_error()
    {
        outputs.InUseStarts = 1;
        StartWithEarbuds();
        outputs.For("b").StartFault = ("device busy", false);

        RunRetry();
        Assert.Equal(OutputState.Error, Slot.State);
        Assert.False(Slot.Connecting);

        outputs.For("b").StartFault = null;
        outputs.For("b").InUseStarts = 1;
        router.Retry(Slot.Key);

        Assert.Equal(OutputState.Error, Slot.State);
        Assert.False(Slot.Connecting);
        Assert.Empty(dispatcher.Scheduled);
    }

    [Fact]
    public void The_first_failure_decides_and_its_three_retries_run_even_past_the_window()
    {
        // Sharing starts while the source is off: the outputs can't start yet. The source comes 13 s later and the
        // earbuds' first start fails then, inside the window that sharing opened.
        catalog.SetState("src", EndpointState.Unplugged);
        StartWithEarbuds();
        clock.Advance(13);
        outputs.For("b").InUseStarts = 10;

        catalog.SetState("src", EndpointState.Active);
        Assert.True(Slot.Connecting);

        Assert.Equal(new[] { 1.0, 2, 4 }, new[] { RunRetry(), RunRetry(), RunRetry() });
        Assert.Equal(OutputState.Error, Slot.State);
    }

    [Fact]
    public void Outside_the_window_it_is_an_error_at_once()
    {
        StartWithEarbuds();
        clock.Advance(60);
        outputs.For("b").InUseStarts = 1;

        // A format change restarts the playing output, and that start fails.
        catalog.RaiseFormatChanged("b");

        Assert.Equal(OutputState.Error, Slot.State);
        Assert.False(Slot.Connecting);
        Assert.Empty(dispatcher.Scheduled);
    }

    [Fact]
    public void A_device_that_appears_opens_the_window_for_its_endpoint()
    {
        catalog.SetState("b", EndpointState.Unplugged);
        StartWithEarbuds();
        clock.Advance(60);
        outputs.InUseStarts = 10;

        catalog.SetState("b", EndpointState.Active);

        Assert.True(Slot.Connecting);
        Assert.Equal(1, Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);
    }

    [Fact]
    public void An_endpoint_started_by_another_devices_queued_event_is_already_in_its_window()
    {
        // A Bluetooth reconnect brings the hands-free endpoint and the stereo one up together. The first handler's
        // re-resolve starts the earbuds before their own handler has run.
        var queue = new QueuedDispatcher();
        var queued = new Router(catalog, captures, outputs, queue, clock);
        catalog.Add("hf", "Headset (My Earbuds Hands-Free)", EndpointState.Unplugged);
        catalog.SetState("b", EndpointState.Unplugged);
        queued.Configure(Source, [new OutputSettings("b", "Headphones (My Earbuds)")]);
        queued.Start();
        queue.RunPending();
        var failures = new List<OutputStartFailure>();
        queued.OutputStartFailed += failures.Add;
        clock.Advance(60);
        outputs.InUseStarts = 10;

        catalog.SetState("hf", EndpointState.Active);
        catalog.SetState("b", EndpointState.Active);
        queue.RunPending();

        Assert.True(queued.Outputs.Single().Connecting);
        Assert.DoesNotContain(queued.Outputs, slot => slot.State == OutputState.Error);
        Assert.NotEmpty(failures);
        Assert.All(failures, failure => Assert.True(failure.RetryPending));
    }

    [Fact]
    public void Adding_an_output_opens_its_window()
    {
        StartWithEarbuds();
        clock.Advance(60);
        catalog.Add("c", "Speakers (Speaker C)");
        outputs.InUseStarts = 1;

        var key = router.AddOutput(new OutputSettings("c", "Speakers (Speaker C)"));

        Assert.True(router.Outputs.Single(slot => slot.Key == key).Connecting);
    }

    [Fact]
    public void An_automatic_rebind_to_a_newly_active_endpoint_opens_the_window()
    {
        // The earbuds switch connection type: the endpoint that comes back has a new ID and the same name.
        StartWithEarbuds();
        clock.Advance(60);
        catalog.SetState("b", EndpointState.Unplugged);
        catalog.Add("b-le", "Headphones (My Earbuds)", EndpointState.Unplugged);
        outputs.InUseStarts = 10;

        catalog.SetState("b-le", EndpointState.Active);

        Assert.Equal("b-le", Slot.Settings.Id);
        Assert.True(Slot.Connecting);
    }

    [Fact]
    public void An_automatic_rebind_during_a_wait_keeps_the_wait()
    {
        outputs.InUseStarts = 10;
        StartWithEarbuds();
        catalog.Add("b-le", "Headphones (My Earbuds)");

        // The earbuds' first endpoint goes; the Router rebinds to the other one, whose start also fails "in use".
        catalog.SetState("b", EndpointState.Unplugged);

        Assert.Equal("b-le", Slot.Settings.Id);
        Assert.True(Slot.Connecting);
        Assert.Equal(1, Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);
        Assert.Equal(new[] { 1.0, 2, 4 }, new[] { RunRetry(), RunRetry(), RunRetry() });
        Assert.Equal(OutputState.Error, Slot.State);
    }

    [Fact]
    public void A_users_bind_opens_the_window_and_starts_a_fresh_wait()
    {
        catalog.Add("c", "Speakers (Speaker C)");
        outputs.InUseStarts = 10;
        StartWithEarbuds();
        Assert.True(Slot.Connecting);
        clock.Advance(60);
        outputs.InUseStarts = 1;

        router.Bind(Slot.Key, "c");

        // A fresh wait: its own 1 s retry, next to the earbuds' old one.
        Assert.Equal("c", Slot.Settings.Id);
        Assert.True(Slot.Connecting);
        Assert.Equal(new[] { 1.0, 1 }, dispatcher.Scheduled.Select(item => item.Delay.TotalSeconds));

        // The old retry does nothing; the new one starts Speaker C.
        dispatcher.RunScheduled();
        Assert.Equal(OutputState.Playing, Slot.State);
        Assert.Single(outputs.For("b").StartFormats);
    }

    [Fact]
    public void Stopping_ends_the_wait_so_starting_again_runs_a_fresh_one()
    {
        outputs.InUseStarts = 10;
        StartWithEarbuds();
        router.Stop();
        Assert.False(Slot.Connecting);

        router.Start();
        Assert.Equal(2, dispatcher.Scheduled.Count);

        // The old 1 s retry does nothing; the new wait goes on to its 2 s retry.
        clock.Advance(1);
        dispatcher.RunScheduled();
        Assert.Equal(2, Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);
    }

    [Fact]
    public void Removing_an_output_leaves_its_retry_with_nothing_to_do()
    {
        outputs.InUseStarts = 10;
        StartWithEarbuds();
        var earbuds = outputs.For("b");

        router.RemoveOutput(Slot.Key);
        dispatcher.RunScheduled();

        Assert.Single(earbuds.StartFormats);
    }

    [Fact]
    public void A_device_that_goes_away_ends_the_wait_and_a_fresh_one_starts_when_it_is_back()
    {
        outputs.InUseStarts = 10;
        StartWithEarbuds();

        catalog.SetState("b", EndpointState.Unplugged);
        Assert.Equal(OutputState.Waiting, Slot.State);
        Assert.False(Slot.Connecting);
        dispatcher.RunScheduled(); // the old 1 s retry: its wait ended when the device left, so it does nothing
        Assert.Single(outputs.For("b").StartFormats);

        clock.Advance(60);
        catalog.SetState("b", EndpointState.Active);
        Assert.True(Slot.Connecting);
        Assert.Equal(1, Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);
    }

    [Fact]
    public void After_a_wait_gives_up_a_later_automatic_re_resolve_shows_the_error_again_without_a_new_wait()
    {
        outputs.InUseStarts = 10;
        StartWithEarbuds();
        RunRetry();
        RunRetry();
        RunRetry();
        Assert.Equal(OutputState.Error, Slot.State);

        // An unrelated device event, still inside the window (7 s in), re-resolves the output in Error.
        var starts = outputs.For("b").StartFormats.Count;
        catalog.AddAndActivate("x", "Speakers (Speaker X)");

        Assert.Equal(starts + 1, outputs.For("b").StartFormats.Count);
        Assert.Equal(OutputState.Error, Slot.State);
        Assert.False(Slot.Connecting);
        Assert.Equal(FakeOutput.InUseReason, Slot.Error);
        Assert.Empty(dispatcher.Scheduled);
    }

    [Fact]
    public void A_new_activation_of_the_endpoint_clears_the_given_up_mark_so_the_next_in_use_failure_waits()
    {
        outputs.InUseStarts = 10;
        StartWithEarbuds();
        RunRetry();
        RunRetry();
        RunRetry();
        Assert.Equal(OutputState.Error, Slot.State);

        catalog.SetState("b", EndpointState.Unplugged);
        catalog.SetState("b", EndpointState.Active);

        Assert.True(Slot.Connecting);
        Assert.Equal(1, Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);
    }

    [Fact]
    public void A_start_that_is_not_one_of_the_timed_retries_keeps_the_wait_and_does_not_count()
    {
        outputs.InUseStarts = 10;
        StartWithEarbuds();

        // Another device's event re-resolves the waiting output; its start fails the same way.
        catalog.AddAndActivate("x", "Speakers (Speaker X)");
        Assert.True(Slot.Connecting);
        Assert.Equal(2, outputs.For("b").StartFormats.Count);
        Assert.Equal(1, Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);

        Assert.Equal(new[] { 1.0, 2, 4 }, new[] { RunRetry(), RunRetry(), RunRetry() });
        Assert.Equal(OutputState.Error, Slot.State);
    }

    [Fact]
    public void A_start_that_is_not_one_of_the_timed_retries_and_works_ends_the_wait()
    {
        outputs.InUseStarts = 1;
        StartWithEarbuds();

        catalog.AddAndActivate("x", "Speakers (Speaker X)");
        Assert.Equal(OutputState.Playing, Slot.State);
        Assert.False(Slot.Connecting);

        dispatcher.RunScheduled();
        Assert.Equal(2, outputs.For("b").StartFormats.Count);
    }

    [Fact]
    public void Try_again_never_starts_a_wait()
    {
        outputs.InUseStarts = 10;
        StartWithEarbuds();
        RunRetry();
        RunRetry();
        RunRetry();
        Assert.Equal(OutputState.Error, Slot.State);

        // Still inside the window sharing opened (7 s ago), but a press of Try again shows the error again.
        router.Retry(Slot.Key);

        Assert.Equal(OutputState.Error, Slot.State);
        Assert.False(Slot.Connecting);
        Assert.Empty(dispatcher.Scheduled);
    }

    [Fact]
    public void A_start_that_fails_for_another_reason_is_unchanged()
    {
        outputs.StartFault = ("device busy", false);

        StartWithEarbuds();

        Assert.Equal(OutputState.Error, Slot.State);
        Assert.False(Slot.Connecting);
    }

    [Fact]
    public void Each_failed_start_is_reported_with_its_next_wait()
    {
        var failures = new List<OutputStartFailure>();
        router.OutputStartFailed += failures.Add;
        outputs.InUseStarts = 10;

        StartWithEarbuds();
        catalog.AddAndActivate("x", "Speakers (Speaker X)");
        RunRetry();
        RunRetry();
        RunRetry();

        Assert.Equal(
            new (double?, bool)[] { (1, true), (null, true), (2, true), (4, true), (null, false) },
            failures.Select(f => (f.RetryIn?.TotalSeconds, f.RetryPending)));
        Assert.All(failures, f => Assert.True(f.Failure.DeviceInUse));
    }
}
