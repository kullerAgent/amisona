using Amisona.App.ViewModels;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;

namespace Amisona.App.Tests.ViewModels;

public class TextsTests
{
    [Fact]
    public void An_outputs_status_follows_its_state()
    {
        string Status(OutputState state, string? error = null) => Texts.OutputStatus(Snap.Output(1, "b", "My Earbuds", state, error: error), Snap.Source());

        Assert.Equal("Playing", Status(OutputState.Playing));
        Assert.Equal("Turn it on to join", Status(OutputState.Waiting));
        Assert.Equal("Paused until Headphones A is back", Status(OutputState.Paused));
        Assert.Equal("device busy", Status(OutputState.Error, "device busy"));
        Assert.Equal("Not sharing", Status(OutputState.Stopped));

        // The source is connected but gives no sound: "is back" would be wrong.
        var silent = Snap.Source(status: CaptureStatus.Missing, error: "device busy");
        Assert.Equal("Paused: no sound from Headphones A", Texts.OutputStatus(Snap.Output(1, "b", "My Earbuds", OutputState.Paused), silent));
    }

    [Fact]
    public void A_waiting_output_that_waits_out_a_short_error_says_connecting()
    {
        var output = Snap.Output(1, "b", "My Earbuds", OutputState.Waiting) with { Connecting = true };

        Assert.Equal("Connecting…", Texts.OutputStatus(output, Snap.Source()));
    }

    [Fact]
    public void A_waiting_output_with_candidates_asks_to_pick_one()
    {
        var output = Snap.Output(1, "gone", "Twin", OutputState.Waiting, candidates: [Snap.Device("x1", "Twin"), Snap.Device("x2", "Twin")]);

        Assert.Equal("Several devices have this name: pick one", Texts.OutputStatus(output, Snap.Source()));
    }

    [Fact]
    public void An_output_that_is_the_source_says_so()
    {
        Assert.Equal("This is the sound source", Texts.OutputStatus(Snap.Output(1, "src", "Headphones A", OutputState.Stopped, isSource: true), Snap.Source()));
    }

    [Fact]
    public void The_info_line_leaves_out_what_is_not_known()
    {
        var known = Snap.Output(1, "b", "My Earbuds", connection: ConnectionKind.Bluetooth, sampleRate: 48000);

        Assert.Equal(new[] { "Bluetooth", "48 kHz", "App adds about 140 ms" }, Texts.OutputInfo(known, 140));
        Assert.Empty(Texts.OutputInfo(Snap.Output(1, "b", "My Earbuds"), null));
    }

    [Theory]
    [InlineData(ConnectionKind.Bluetooth, "Bluetooth")]
    [InlineData(ConnectionKind.Usb, "USB")]
    [InlineData(ConnectionKind.Hdmi, "HDMI")]
    [InlineData(ConnectionKind.Virtual, "Virtual")]
    [InlineData(ConnectionKind.HandsFree, "Hands-free")]
    [InlineData(ConnectionKind.Unknown, null)]
    public void Each_connection_kind_has_its_chip(ConnectionKind kind, string? expected)
    {
        Assert.Equal(expected, Texts.Connection(kind));
    }

    [Fact]
    public void The_latency_is_rounded_and_holds_still_while_the_measurement_wanders()
    {
        Assert.Null(Texts.ShownLatency(null, 140));
        Assert.Equal(150, Texts.ShownLatency(145, null)); // halves round up
        Assert.Equal(140, Texts.ShownLatency(146.9, 140)); // under 7 ms away: stays
        Assert.Equal(150, Texts.ShownLatency(147, 140));
        Assert.Equal(130, Texts.ShownLatency(133, 140));
    }

    [Fact]
    public void Dropouts_and_losses_are_counted_in_words()
    {
        Assert.Null(Texts.Dropouts(0));
        Assert.Equal("Sound cut out once since it started playing", Texts.Dropouts(1));
        Assert.Equal("Sound cut out 3 times since it started playing", Texts.Dropouts(3));
        Assert.Null(Texts.Losses(0));
        Assert.Equal("Audio from the source skipped once", Texts.Losses(1));
        Assert.Equal("Audio from the source skipped 2 times", Texts.Losses(2));
    }

    [Fact]
    public void The_sharing_status_counts_the_playing_outputs()
    {
        var sharing = Snap.Sharing(Snap.Output(1, "b", "My Earbuds"), Snap.Output(2, "c", "Speaker C", OutputState.Waiting));

        Assert.Equal("Sharing to 1 of 2", Texts.SharingStatus(sharing));
        Assert.Equal("Not sharing", Texts.SharingStatus(sharing with { Sharing = false }));
        Assert.Equal("Waiting for Headphones A", Texts.SharingStatus(sharing with { Source = Snap.Source(status: CaptureStatus.Missing) }));
        Assert.Equal("No sound from Headphones A", Texts.SharingStatus(sharing with { Source = Snap.Source(status: CaptureStatus.Missing, error: "device busy") }));
        Assert.Equal("Sharing, but there are no outputs yet", Texts.SharingStatus(Snap.Sharing()));
        Assert.Equal("Not set up yet: finish in the window", Texts.SharingStatus(Snap.FirstRun()));
    }

    [Fact]
    public void A_missing_source_is_explained()
    {
        Assert.Equal("Not connected. Sharing resumes when it's back.", Texts.SourceStatus(Snap.Source(status: CaptureStatus.Missing)));
        Assert.Equal("Can't get sound from this device: device busy", Texts.SourceStatus(Snap.Source(status: CaptureStatus.Missing, error: "device busy")));
        Assert.Null(Texts.SourceStatus(Snap.Source()));
    }

    [Fact]
    public void The_more_devices_text_adds_how_many_are_ticked()
    {
        Assert.Equal("3 more devices", Texts.MoreDevices(3));
        Assert.Equal("3 more devices, 1 ticked", Texts.MoreDevices(3, 1));
        Assert.Equal("1 more device, 1 ticked", Texts.MoreDevices(1, 1));
    }

    [Fact]
    public void While_the_old_version_runs_the_message_says_what_to_do()
    {
        Assert.StartsWith("doubleSound is still running.", Texts.OldVersionRunning);
        Assert.Contains("only one of them can run at a time", Texts.OldVersionRunning);
        Assert.Contains("choose Quit", Texts.OldVersionRunning);
        Assert.EndsWith("Then start Amisona again.", Texts.OldVersionRunning);
    }
}
