using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Settings;

namespace Amisona.Core.Tests.Engine;

/// <summary>
/// Router behaviour when device events and faults wait in the engine queue and race each other, as they do on
/// the real engine thread. Public members are called directly, as if from the engine thread.
/// </summary>
public class RouterOrderingTests
{
    private static readonly AudioFormat Stereo48 = new(48000, 2);
    private static readonly SavedDevice Source = new("src", "Headphones (Headphones A)");

    private readonly FakeCatalog catalog = new();
    private readonly FakeCaptureFactory captures = new(Stereo48);
    private readonly FakeOutputFactory outputs = new();
    private readonly QueuedDispatcher dispatcher = new();
    private readonly Router router;

    public RouterOrderingTests()
    {
        router = new Router(catalog, captures, outputs, dispatcher);
        catalog.Add("src", "Headphones (Headphones A)");
    }

    private OutputSlot Earbuds => router.Outputs.Single(s => s.Settings.Name == "Headphones (My Earbuds)");

    private void StartWithEarbuds()
    {
        catalog.Add("b", "Headphones (My Earbuds)");
        router.Configure(Source, [new OutputSettings("b", "Headphones (My Earbuds)")]);
        router.Start();
    }

    /// <summary>Every start any output was asked to do so far.</summary>
    private int StartAttempts => outputs.Created.Sum(output => output.StartFormats.Count);

    /// <summary>
    /// The earbuds' state each time the Router reports a change from now on: what the host would publish and log.
    /// </summary>
    private List<OutputState> WatchEarbuds()
    {
        var seen = new List<OutputState>();
        router.Changed += () => seen.AddRange(router.Outputs.Where(s => s.Settings.Name == "Headphones (My Earbuds)").Select(s => s.State));
        return seen;
    }

    [Theory]
    [InlineData(false, OutputState.Error)]
    [InlineData(true, OutputState.Waiting)]
    public void An_output_whose_start_fails_is_never_reported_as_playing(bool deviceLost, OutputState expected)
    {
        outputs.StartFault = (deviceLost ? "device invalidated" : "device busy", deviceLost);
        var seen = WatchEarbuds();

        StartWithEarbuds();

        // Right after the call, before the queue runs: the host publishes and logs at this point.
        Assert.Equal(expected, Earbuds.State);
        dispatcher.RunPending();
        Assert.Equal(expected, Earbuds.State);
        Assert.NotEmpty(seen);
        Assert.DoesNotContain(OutputState.Playing, seen);
    }

    [Fact]
    public void A_start_that_loses_its_device_schedules_one_retry_at_once_and_a_late_report_of_it_changes_nothing()
    {
        outputs.StartFault = ("device invalidated", true);
        StartWithEarbuds();
        var output = outputs.For("b");

        // Scheduled by the call itself, exactly as the fault handler would have done it.
        Assert.Equal(TimeSpan.FromSeconds(2), Assert.Single(dispatcher.Scheduled).Delay);

        // The same failure reported once more through Faulted: no second retry, no second waiting transition.
        output.Fail("device invalidated", deviceLost: true);
        dispatcher.RunPending();
        Assert.Equal(OutputState.Waiting, Earbuds.State);
        Assert.Equal(1, output.WaitingCalls);
        Assert.Equal(TimeSpan.FromSeconds(2), Assert.Single(dispatcher.Scheduled).Delay);

        // The retry fails too: the wait after it has doubled once, not twice.
        dispatcher.RunScheduled();
        Assert.Equal(OutputState.Waiting, Earbuds.State);
        Assert.Equal(TimeSpan.FromSeconds(4), Assert.Single(dispatcher.Scheduled).Delay);

        // The slot was already Waiting when the retry failed, and the output is still marked waiting again.
        Assert.Equal(OutputState.Waiting, output.State);
        Assert.Equal(2, output.WaitingCalls);
    }

    [Fact]
    public void Every_failed_start_is_reported_with_the_retry_that_follows_it()
    {
        var reports = new List<OutputStartFailure>();
        router.OutputStartFailed += reports.Add;
        outputs.StartFault = ("device invalidated", true);

        StartWithEarbuds(); // schedules a retry in 2 s
        catalog.AddAndActivate("x", "Speakers (Speaker X)"); // a device event tries it again before then
        dispatcher.RunPending();
        dispatcher.RunScheduled(); // the 2 s retry fails and schedules one in 4 s
        outputs.For("b").StartFault = ("device busy", false);
        catalog.AddAndActivate("y", "Speakers (Speaker Y)"); // fails as an error this time
        dispatcher.RunPending();

        var lost = new OutputFailure("device invalidated", DeviceLost: true);
        Assert.Equal(
            [
                new OutputStartFailure(Earbuds.Key, lost, TimeSpan.FromSeconds(2), RetryPending: true),
                new OutputStartFailure(Earbuds.Key, lost, RetryIn: null, RetryPending: true),
                new OutputStartFailure(Earbuds.Key, lost, TimeSpan.FromSeconds(4), RetryPending: true),
                new OutputStartFailure(Earbuds.Key, new OutputFailure("device busy", DeviceLost: false), RetryIn: null, RetryPending: false),
            ],
            reports);
    }

    [Fact]
    public void A_late_report_of_a_start_error_already_shown_changes_nothing()
    {
        outputs.StartFault = ("device busy", false);
        StartWithEarbuds();

        outputs.For("b").Fail("device busy", deviceLost: false);
        dispatcher.RunPending();

        Assert.Equal(OutputState.Error, Earbuds.State);
        Assert.Equal("device busy", Earbuds.Error);
        Assert.Empty(dispatcher.Scheduled);
    }

    /// <summary>
    /// Every way an output gets started: a start that fails shows Error (Waiting when its device went away) in the
    /// very change that started it, and is tried once, not again straight away.
    /// </summary>
    [Theory]
    [InlineData("try again")]
    [InlineData("device event")]
    [InlineData("rebind")]
    [InlineData("add")]
    [InlineData("source format change")]
    [InlineData("output format change")]
    [InlineData("source returns")]
    [InlineData("new source")]
    [InlineData("timed retry")]
    public void Every_kind_of_start_that_fails_is_never_reported_as_playing(string path)
    {
        const string Busy = "device busy";
        var expected = OutputState.Error;
        Action trigger;
        switch (path)
        {
            case "try again":
                outputs.StartFault = (Busy, false);
                StartWithEarbuds();
                trigger = () => router.Retry(Earbuds.Key);
                break;
            case "device event":
                // Outputs in Error are tried again on every device event.
                outputs.StartFault = (Busy, false);
                StartWithEarbuds();
                trigger = () => catalog.AddAndActivate("x", "Speakers (Speaker X)");
                break;
            case "rebind":
                catalog.Add("c", "Speakers (Speaker C)");
                StartWithEarbuds();
                outputs.StartFault = (Busy, false);
                trigger = () => router.Bind(Earbuds.Key, "c");
                break;
            case "add":
                router.Configure(Source, []);
                router.Start();
                catalog.Add("b", "Headphones (My Earbuds)");
                outputs.StartFault = (Busy, false);
                trigger = () => router.AddOutput(new OutputSettings("b", "Headphones (My Earbuds)"));
                break;
            case "source format change":
                StartWithEarbuds();
                outputs.For("b").StartFault = (Busy, false);
                trigger = () => catalog.RaiseFormatChanged("src");
                break;
            case "output format change":
                StartWithEarbuds();
                outputs.For("b").StartFault = (Busy, false);
                trigger = () => catalog.RaiseFormatChanged("b");
                break;
            case "source returns":
                StartWithEarbuds();
                outputs.For("b").StartFault = (Busy, false);
                catalog.SetState("src", EndpointState.Unplugged);
                trigger = () => catalog.SetState("src", EndpointState.Active);
                break;
            case "new source":
                catalog.Add("spdif", "Digital Output (USB Audio)");
                StartWithEarbuds();
                outputs.For("b").StartFault = (Busy, false);
                trigger = () => router.SetCaptureDevice(new SavedDevice("spdif", "Digital Output (USB Audio)"));
                break;
            case "timed retry":
                outputs.StartFault = ("device invalidated", true);
                StartWithEarbuds();
                expected = OutputState.Waiting;
                trigger = dispatcher.RunScheduled;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(path), path, null);
        }

        dispatcher.RunPending();
        var seen = WatchEarbuds();
        var attempts = StartAttempts;

        trigger();
        dispatcher.RunPending();

        Assert.Equal(expected, Earbuds.State);
        Assert.NotEmpty(seen);
        Assert.DoesNotContain(OutputState.Playing, seen);
        Assert.Equal(attempts + 1, StartAttempts);
    }

    [Fact]
    public void A_fault_queued_behind_a_format_restart_is_stale_and_ignored()
    {
        StartWithEarbuds();
        var output = outputs.For("b");

        // The renegotiation's format event is queued, then the old player fails before the restart runs.
        catalog.RaiseFormatChanged("b");
        output.Fail("device invalidated", deviceLost: true);
        dispatcher.RunPending();

        Assert.Equal(OutputState.Playing, Earbuds.State);
        Assert.Equal(0, output.WaitingCalls);
        Assert.Equal(2, output.StartFormats.Count);
        Assert.Empty(dispatcher.Scheduled);
    }

    [Fact]
    public void A_fault_handled_before_a_format_restart_waits_then_plays_again()
    {
        StartWithEarbuds();
        var output = outputs.For("b");

        output.Fail("device invalidated", deviceLost: true);
        catalog.RaiseFormatChanged("b");
        dispatcher.RunPending();

        Assert.Equal(OutputState.Playing, Earbuds.State);
        Assert.Equal(1, output.WaitingCalls);

        // The timed retry the fault scheduled finds the output playing and leaves it alone.
        dispatcher.RunScheduled();
        Assert.Equal(OutputState.Playing, Earbuds.State);
        Assert.Equal(2, output.StartFormats.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_unplug_and_a_device_lost_fault_in_either_order_give_one_waiting_transition(bool unplugFirst)
    {
        StartWithEarbuds();
        var output = outputs.For("b");

        if (unplugFirst)
        {
            catalog.SetState("b", EndpointState.Unplugged);
            output.Fail("device invalidated", deviceLost: true);
        }
        else
        {
            output.Fail("device invalidated", deviceLost: true);
            catalog.SetState("b", EndpointState.Unplugged);
        }

        dispatcher.RunPending();

        Assert.Equal(OutputState.Waiting, Earbuds.State);
        Assert.Equal(1, output.WaitingCalls);

        catalog.SetState("b", EndpointState.Active);
        dispatcher.RunPending();
        Assert.Equal(OutputState.Playing, Earbuds.State);
    }

    [Fact]
    public void A_timed_retry_that_fires_after_the_device_left_keeps_waiting()
    {
        StartWithEarbuds();
        var output = outputs.For("b");

        // The fault is handled while the catalog still lists the device as Active.
        output.Fail("device invalidated", deviceLost: true);
        dispatcher.RunPending();
        Assert.Single(dispatcher.Scheduled);

        catalog.SetState("b", EndpointState.Unplugged);
        dispatcher.RunScheduled();

        Assert.Equal(OutputState.Waiting, Earbuds.State);
        Assert.Equal(1, output.WaitingCalls);
        Assert.Empty(dispatcher.Scheduled);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Switching_connection_type_rebinds_whichever_event_comes_first(bool newEndpointFirst)
    {
        catalog.Add("b-classic", "Headphones (My Earbuds)");
        router.Configure(Source, [new OutputSettings("b-classic", "Headphones (My Earbuds)")]);
        router.Start();

        if (newEndpointFirst)
        {
            catalog.AddAndActivate("b-le", "Headphones (2- My Earbuds)");
            catalog.SetState("b-classic", EndpointState.Unplugged);
        }
        else
        {
            catalog.SetState("b-classic", EndpointState.Unplugged);
            catalog.AddAndActivate("b-le", "Headphones (2- My Earbuds)");
        }

        dispatcher.RunPending();

        var slot = router.Outputs.Single();
        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("b-le", slot.Output!.DeviceId);
        Assert.Single(outputs.Created, output => output.DeviceId == "b-le");
    }

    [Fact]
    public void An_output_whose_start_fails_goes_to_error()
    {
        outputs.StartFault = ("device busy", false);
        StartWithEarbuds();
        dispatcher.RunPending();

        Assert.Equal(OutputState.Error, Earbuds.State);
        Assert.Equal("device busy", Earbuds.Error);
        Assert.Equal(OutputState.Error, outputs.For("b").State);
        Assert.Empty(dispatcher.Scheduled);
    }

    [Fact]
    public void An_output_whose_start_loses_its_device_waits_and_retries_on_a_timer_only()
    {
        outputs.StartFault = ("device invalidated", true);
        StartWithEarbuds();
        dispatcher.RunPending();

        Assert.Equal(OutputState.Waiting, Earbuds.State);
        Assert.Equal(TimeSpan.FromSeconds(2), Assert.Single(dispatcher.Scheduled).Delay);

        // A device that keeps failing gets one retry per timer tick, never an immediate loop, and each wait is longer.
        dispatcher.RunScheduled();
        Assert.Equal(OutputState.Waiting, Earbuds.State);
        Assert.Equal(2, outputs.For("b").StartFormats.Count);
        Assert.Equal(TimeSpan.FromSeconds(4), Assert.Single(dispatcher.Scheduled).Delay);

        outputs.For("b").StartFault = null;
        dispatcher.RunScheduled();
        Assert.Equal(OutputState.Playing, Earbuds.State);

        // All that's left is the check that resets the wait once the start has kept playing for ten seconds.
        Assert.Equal(TimeSpan.FromSeconds(10), Assert.Single(dispatcher.Scheduled).Delay);
    }

    [Fact]
    public void A_write_failure_queued_behind_an_unplug_leaves_the_output_waiting()
    {
        StartWithEarbuds();
        dispatcher.RunPending();
        outputs.For("b").WriteThrows = true;

        catalog.SetState("b", EndpointState.Unplugged);
        captures.Created.Single().Emit(new float[96]);
        dispatcher.RunPending();

        Assert.Equal(OutputState.Waiting, Earbuds.State);
        Assert.Null(Earbuds.Error);
    }

    [Fact]
    public void Retries_for_a_device_that_keeps_failing_back_off_to_thirty_seconds_and_reset_after_ten_seconds_of_playing()
    {
        outputs.StartFault = ("device invalidated", true);
        StartWithEarbuds();
        dispatcher.RunPending();

        var delays = new List<double>();
        for (var i = 0; i < 6; i++)
        {
            delays.Add(Assert.Single(dispatcher.Scheduled).Delay.TotalSeconds);
            dispatcher.RunScheduled();
        }

        Assert.Equal(new[] { 2.0, 4, 8, 16, 30, 30 }, delays);

        outputs.For("b").StartFault = null;
        dispatcher.RunScheduled();
        Assert.Equal(OutputState.Playing, Earbuds.State);

        // It kept playing for ten seconds, so a later loss starts again from two seconds.
        Assert.Equal(TimeSpan.FromSeconds(10), Assert.Single(dispatcher.Scheduled).Delay);
        dispatcher.RunScheduled();
        outputs.For("b").Fail("device invalidated", deviceLost: true);
        dispatcher.RunPending();
        Assert.Equal(TimeSpan.FromSeconds(2), Assert.Single(dispatcher.Scheduled).Delay);
    }

    [Fact]
    public void An_output_that_fails_again_soon_after_a_start_keeps_waiting_thirty_seconds()
    {
        outputs.StartFault = ("device invalidated", true);
        StartWithEarbuds();
        dispatcher.RunPending();
        for (var i = 0; i < 5; i++)
        {
            dispatcher.RunScheduled(); // retries after 2, 4, 8, 16 and 30 s all fail
        }

        outputs.For("b").StartFault = null;
        dispatcher.RunScheduled();
        Assert.Equal(OutputState.Playing, Earbuds.State);

        // Its play thread fails a second later, before the ten seconds are up: the stale check resets nothing.
        outputs.For("b").Fail("device invalidated", deviceLost: true);
        dispatcher.RunPending();
        Assert.Contains(dispatcher.Scheduled, s => s.Delay == TimeSpan.FromSeconds(30));
        dispatcher.RunScheduled();
        outputs.For("b").Fail("device invalidated", deviceLost: true);
        dispatcher.RunPending();
        Assert.Contains(dispatcher.Scheduled, s => s.Delay == TimeSpan.FromSeconds(30));
        Assert.DoesNotContain(dispatcher.Scheduled, s => s.Delay == TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void An_output_whose_writes_keep_failing_is_reported_once_and_again_after_a_restart()
    {
        StartWithEarbuds();
        dispatcher.RunPending();
        var earbuds = outputs.For("b");
        var capture = captures.Created.Single();
        earbuds.WriteThrows = true;

        // Every block fails until the engine thread gets to the report; it hears about it once, even when other
        // changes are handled in between.
        capture.Emit(new float[96]);
        router.SetVolume(Earbuds.Key, 50);
        capture.Emit(new float[96]);
        capture.Emit(new float[96]);
        Assert.Equal(1, dispatcher.PendingCount);

        dispatcher.RunPending();
        Assert.Equal(OutputState.Error, Earbuds.State);
        Assert.Equal("write failed", Earbuds.Error);
        capture.Emit(new float[96]);
        Assert.Equal(3, earbuds.WriteCalls);

        // Restarted by the next device event, it fails again and is reported again.
        catalog.AddAndActivate("x", "Speakers (Something else)");
        dispatcher.RunPending();
        Assert.Equal(OutputState.Playing, Earbuds.State);

        capture.Emit(new float[96]);
        capture.Emit(new float[96]);
        Assert.Equal(1, dispatcher.PendingCount);
        dispatcher.RunPending();
        Assert.Equal(OutputState.Error, Earbuds.State);
    }
}
