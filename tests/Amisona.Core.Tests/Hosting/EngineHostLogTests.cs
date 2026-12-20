using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Settings;
using Amisona.Core.Tests.Engine;

namespace Amisona.Core.Tests.Hosting;

public class EngineHostLogTests
{
    private readonly HostRig rig = new();

    [Fact]
    public void Losing_the_source_shows_a_notice_that_goes_when_it_returns()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();

        rig.Catalog.SetState("src", EndpointState.Unplugged);
        Assert.Equal("Headphones A isn't connected. Sharing resumes when it's back.", rig.Last.Notice!.Text);

        rig.Catalog.SetState("src", EndpointState.Active);
        Assert.Null(rig.Last.Notice);
    }

    [Fact]
    public void A_source_that_fails_while_connected_says_why_and_that_it_tries_again()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();

        rig.Captures.Created.Single().Fail("capture stopped");

        Assert.Equal("Can't get sound from Headphones A: capture stopped. Trying again.", rig.Last.Notice!.Text);
    }

    [Fact]
    public void Stopping_clears_the_notice_about_a_missing_source()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();
        rig.Catalog.SetState("src", EndpointState.Unplugged);

        host.StopSharing();

        Assert.Null(rig.Last.Notice);
    }

    [Fact]
    public void Picking_a_source_that_is_off_keeps_the_removal_notice()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();
        rig.Catalog.SetState("b", EndpointState.Unplugged);

        host.SetSource("b");

        Assert.Equal("My Earbuds is now the sound source, so it was removed from outputs.", rig.Last.Notice!.Text);
        Assert.Equal(CaptureStatus.Missing, rig.Last.Source!.Status);
    }

    [Fact]
    public void The_notice_follows_the_cause_when_the_unplug_comes_after_the_fault()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();
        rig.Captures.Created.Single().Fail("device invalidated");
        Assert.StartsWith("Can't get sound from Headphones A", rig.Last.Notice!.Text);
        var id = rig.Last.Notice.Id;

        rig.Catalog.SetState("src", EndpointState.Unplugged);

        Assert.Equal("Headphones A isn't connected. Sharing resumes when it's back.", rig.Last.Notice!.Text);
        Assert.Equal(id, rig.Last.Notice.Id); // the same notice, so Dismiss still works on it
    }

    [Fact]
    public void A_newer_notice_stays_when_the_source_returns()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();
        rig.Catalog.SetState("src", EndpointState.Unplugged);
        rig.Store.SaveFails = true;
        host.SetVolume(rig.Output("b").Key, 50);
        rig.Dispatcher.RunScheduled(); // the save fails: its notice replaces the source's

        rig.Catalog.SetState("src", EndpointState.Active);

        Assert.StartsWith("Couldn't save your settings", rig.Last.Notice!.Text);
    }

    [Fact]
    public void Output_changes_are_logged_with_the_device_name()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();

        rig.Catalog.SetState("b", EndpointState.Unplugged);

        Assert.Contains("INFO Sharing started", rig.Log.Lines);
        Assert.Contains("INFO Output My Earbuds: Playing", rig.Log.Lines);
        Assert.Contains("INFO Output My Earbuds: Waiting", rig.Log.Lines);
    }

    [Fact]
    public void A_reason_that_only_clears_writes_no_second_line()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();

        // The capture fails while the device is still on, then the device goes: still Missing, the reason clears.
        rig.Captures.Created.Single().Fail("capture stopped");
        rig.Catalog.SetState("src", EndpointState.Unplugged);

        Assert.Single(rig.Log.Lines, line => line == "ERROR Source Headphones A: Missing (capture stopped)");
        Assert.DoesNotContain("INFO Source Headphones A: Missing", rig.Log.Lines);
    }

    [Fact]
    public void An_output_reason_that_only_clears_writes_no_second_line()
    {
        rig.Outputs.StartFault = ("device busy", false);
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        Assert.Single(rig.Log.Lines, line => line == "ERROR Output My Earbuds: Error (device busy)");

        // The Router never clears an Error's reason on its own, so feed the log the snapshot where only that changed.
        var published = rig.Last;
        host.LogChanges(published, published with
        {
            Outputs = published.Outputs.Select(o => o.DeviceId == "b" ? o with { Error = null } : o).ToList(),
        });

        Assert.Single(rig.Log.Lines, line => line == "ERROR Output My Earbuds: Error (device busy)");
        Assert.DoesNotContain("INFO Output My Earbuds: Error", rig.Log.Lines);
    }

    [Fact]
    public void A_new_reason_with_the_state_unchanged_gets_its_own_line()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();

        // The capture fails, then its timed retry can't open the device: Missing both times, with another reason.
        rig.Captures.Created.Single().Fail("capture stopped");
        rig.Captures.Fails = true;
        rig.Dispatcher.RunScheduled();

        Assert.Contains("ERROR Source Headphones A: Missing (capture stopped)", rig.Log.Lines);
        Assert.Contains("ERROR Source Headphones A: Missing (device busy)", rig.Log.Lines);
    }

    [Fact]
    public void Errors_are_logged_as_errors_with_their_reason()
    {
        rig.Outputs.StartFault = ("device busy", false);
        rig.Store.Stored = HostRig.Saved();

        using var host = rig.Create();

        Assert.Contains("ERROR Output My Earbuds: Error (device busy)", rig.Log.Lines);
    }

    [Theory]
    [InlineData(false, "ERROR Output My Earbuds: Error (device busy)")]
    [InlineData(true, "INFO Output My Earbuds: Waiting")]
    public void An_output_that_fails_to_start_is_never_published_or_logged_as_playing(bool deviceLost, string expectedLine)
    {
        // Queued like the real engine thread, where a posted fault runs only after the host has published.
        var queue = new QueuedDispatcher();
        var queued = new HostRig { Queue = queue };
        queued.Outputs.StartFault = (deviceLost ? "device invalidated" : "device busy", deviceLost);
        queued.Store.Stored = HostRig.Saved() with { Outputs = [new OutputSettings("b", "Headphones (My Earbuds)")] };

        // When sharing starts, on Try again, and on a device event, which tries an output in Error again.
        using var host = queued.Create();
        queue.RunPending();
        host.RetryOutput(queued.Output("b").Key);
        queue.RunPending();
        queued.Catalog.AddAndActivate("x", "Speakers (Speaker X)");
        queue.RunPending();

        Assert.DoesNotContain(queued.Snapshots, snapshot => snapshot.Outputs.Any(o => o.DeviceId == "b" && o.State == OutputState.Playing));
        Assert.DoesNotContain("INFO Output My Earbuds: Playing", queued.Log.Lines);
        Assert.Contains(expectedLine, queued.Log.Lines);
    }

    [Fact]
    public void A_try_again_that_fails_the_same_way_is_logged_once()
    {
        const string Line = "ERROR Output My Earbuds: couldn't start: device busy. Press Try again.";
        rig.Outputs.StartFault = ("device busy", false);
        rig.Store.Stored = HostRig.Saved() with { Outputs = [new OutputSettings("b", "Headphones (My Earbuds)")] };
        using var host = rig.Create();
        Assert.Contains(Line, rig.Log.Lines);
        var before = rig.Log.Lines.Count;

        // Still Error with the same reason: nothing a snapshot shows changes.
        host.RetryOutput(rig.Output("b").Key);

        Assert.Equal([Line], rig.Log.Lines.Skip(before));
    }

    [Fact]
    public void A_timed_retry_that_fails_is_logged_once_with_its_reason_and_the_next_wait()
    {
        rig.Outputs.StartFault = ("device invalidated", true);
        rig.Store.Stored = HostRig.Saved() with { Outputs = [new OutputSettings("b", "Headphones (My Earbuds)")] };
        using var host = rig.Create();
        Assert.Contains("ERROR Output My Earbuds: couldn't start: device invalidated. Trying again in 2 s.", rig.Log.Lines);
        var before = rig.Log.Lines.Count;

        // Still Waiting, which shows no reason.
        rig.Dispatcher.RunScheduled();

        Assert.Equal(["ERROR Output My Earbuds: couldn't start: device invalidated. Trying again in 4 s."], rig.Log.Lines.Skip(before));
    }

    [Fact]
    public void A_short_exclusive_mode_error_is_logged_with_each_wait_and_shows_connecting()
    {
        rig.Outputs.InUseStarts = 10;
        rig.Store.Stored = HostRig.Saved() with { Outputs = [new OutputSettings("b", "Headphones (My Earbuds)")] };
        using var host = rig.Create();
        const string Reason = "couldn't start: Another app is using this device on its own (exclusive mode). Close that app or turn off its exclusive mode. (0x8889000A).";

        Assert.True(rig.Output("b").Connecting);
        Assert.Contains($"ERROR Output My Earbuds: {Reason} Trying again in 1 s.", rig.Log.Lines);
        Assert.DoesNotContain(rig.Log.Lines, line => line.StartsWith("ERROR Output My Earbuds: Error", StringComparison.Ordinal));

        rig.Dispatcher.RunScheduled();
        rig.Dispatcher.RunScheduled();
        rig.Dispatcher.RunScheduled();

        Assert.Contains($"ERROR Output My Earbuds: {Reason} Trying again in 2 s.", rig.Log.Lines);
        Assert.Contains($"ERROR Output My Earbuds: {Reason} Trying again in 4 s.", rig.Log.Lines);
        Assert.Contains($"ERROR Output My Earbuds: {Reason} Press Try again.", rig.Log.Lines);
        Assert.False(rig.Output("b").Connecting);
        Assert.Equal(OutputState.Error, rig.Output("b").State);
    }

    [Fact]
    public void Losses_dropouts_and_the_capture_details_are_logged()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        var capture = rig.Captures.Created.Single();
        capture.Losses = 1;
        capture.Resumes = 3;
        capture.ProAudioPriority = true;
        rig.Outputs.For("b").Stats = new PipelineStats(Underruns: 1, Overruns: 0, FillMilliseconds: 90, SmoothedFillMilliseconds: 90, Correction: 1, Dropouts: 1);

        rig.Dispatcher.RunScheduled(); // a tick sees the new numbers
        host.StopSharing();

        Assert.Contains("INFO Source Headphones A: audio lost before it could be captured (total 1)", rig.Log.Lines);
        Assert.Contains("INFO Output My Earbuds: dropout (total 1)", rig.Log.Lines);
        Assert.Contains("INFO Source Headphones A: capture ended (losses 1, resumes 3, Pro Audio priority yes)", rig.Log.Lines);
    }

    [Fact]
    public void Closing_logs_the_capture_details_too()
    {
        rig.Store.Stored = HostRig.Saved();
        var host = rig.Create();
        rig.Dispatcher.RunScheduled(); // a tick

        host.Dispose();

        Assert.Contains(rig.Log.Lines, line => line.StartsWith("INFO Source Headphones A: capture ended", StringComparison.Ordinal));
    }
}
