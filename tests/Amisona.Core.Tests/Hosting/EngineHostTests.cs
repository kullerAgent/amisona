using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;
using Amisona.Core.Settings;

namespace Amisona.Core.Tests.Hosting;

public class EngineHostTests
{
    private readonly HostRig rig = new();

    [Fact]
    public void With_no_settings_file_it_is_a_first_run_and_shares_nothing()
    {
        using var host = rig.Create();
        host.StartSharing();

        Assert.True(rig.Last.IsFirstRun);
        Assert.False(rig.Last.Sharing);
        Assert.Null(rig.Last.Source);
        Assert.Empty(rig.Captures.Created);
    }

    [Fact]
    public void Restores_the_saved_setup_and_resumes_sharing()
    {
        rig.Store.Stored = HostRig.Saved();

        using var host = rig.Create();

        var snapshot = rig.Last;
        Assert.False(snapshot.IsFirstRun);
        Assert.True(snapshot.Sharing);
        Assert.Equal("Headphones A", snapshot.Source!.Name);
        Assert.Equal(CaptureStatus.Running, snapshot.Source.Status);
        Assert.Equal(new[] { "My Earbuds", "Speaker C" }, snapshot.Outputs.Select(o => o.Name));
        Assert.All(snapshot.Outputs, o => Assert.Equal(OutputState.Playing, o.State));
    }

    [Fact]
    public void Does_not_resume_when_sharing_was_off()
    {
        rig.Store.Stored = HostRig.Saved(resume: false);

        using var host = rig.Create();

        Assert.False(rig.Last.Sharing);
        Assert.All(rig.Last.Outputs, o => Assert.Equal(OutputState.Stopped, o.State));
        Assert.Empty(rig.Captures.Created);
    }

    [Fact]
    public void Starting_and_stopping_is_saved_for_the_next_launch()
    {
        rig.Store.Stored = HostRig.Saved(resume: false);
        using var host = rig.Create();

        host.StartSharing();
        rig.Dispatcher.RunScheduled();
        Assert.True(rig.Store.Stored!.ResumeSharing);

        host.StopSharing();
        rig.Dispatcher.RunScheduled();
        Assert.False(rig.Store.Stored!.ResumeSharing);
    }

    [Fact]
    public void A_burst_of_changes_is_saved_once()
    {
        rig.Store.Stored = HostRig.Saved(resume: false);
        using var host = rig.Create();

        host.StartSharing();
        host.StopSharing();
        host.StartSharing();
        Assert.Equal(0, rig.Store.Saves);

        rig.Dispatcher.RunScheduled();
        Assert.Equal(1, rig.Store.Saves);
        Assert.True(rig.Store.Stored!.ResumeSharing);
    }

    [Fact]
    public void Publishes_ten_times_a_second_while_sharing_and_not_while_stopped()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        var count = rig.Snapshots.Count;

        rig.Dispatcher.RunScheduled();
        Assert.Equal(count + 1, rig.Snapshots.Count);
        Assert.Equal(EngineHost.TickInterval, Assert.Single(rig.Dispatcher.Scheduled).Delay);

        host.StopSharing();
        rig.Dispatcher.RunScheduled();
        Assert.DoesNotContain(rig.Dispatcher.Scheduled, s => s.Delay == EngineHost.TickInterval);
    }

    [Fact]
    public void While_the_window_is_hidden_it_publishes_once_a_second()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();

        host.SetLiveUpdates(false);
        rig.Dispatcher.RunScheduled(); // the tick at the old pace does nothing
        Assert.Equal(EngineHost.HiddenTickInterval, Assert.Single(rig.Dispatcher.Scheduled).Delay);

        host.SetLiveUpdates(true);
        Assert.Equal(EngineHost.TickInterval, rig.Dispatcher.Scheduled.Last().Delay);
    }

    [Fact]
    public void The_level_is_taken_at_each_tick_and_other_snapshots_repeat_it()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        rig.Captures.Created.Single().Emit([0.5f, -0.25f]);

        host.RequestSnapshot();
        Assert.Equal(0f, rig.Last.Source!.Peak); // not a tick: the level waits for one

        rig.Dispatcher.RunScheduled();
        Assert.Equal(0.5f, rig.Last.Source!.Peak);
        host.RequestSnapshot();
        Assert.Equal(0.5f, rig.Last.Source!.Peak);

        host.StopSharing();
        Assert.Equal(0f, rig.Last.Source!.Peak);
    }

    [Fact]
    public void Snapshots_carry_the_output_details()
    {
        rig.Store.Stored = HostRig.Saved() with { Outputs = [new OutputSettings("spdif", "Digital Output (USB Audio)", Volume: 70, DelayMs: 30)] };
        using var host = rig.Create();

        var output = rig.Last.Outputs.Single();
        Assert.Equal("Digital Output (USB Audio)", output.Name);
        Assert.Equal(ConnectionKind.Usb, output.Connection);
        Assert.Equal(48000, output.SampleRate);
        Assert.Equal(70, output.Volume);
        Assert.Equal(30, output.DelayMs);
        Assert.Equal(OutputState.Playing, output.State);
    }

    [Fact]
    public void An_output_windows_no_longer_lists_keeps_its_whole_name_if_a_listed_device_has_its_short_one()
    {
        rig.Catalog.Add("desk", "Speakers (Desk Audio)");
        rig.Store.Stored = HostRig.Saved() with { Outputs = [new OutputSettings("gone", "Headphones (Desk Audio)")] };

        using var host = rig.Create();

        Assert.Equal("Desk Audio", rig.Last.Devices.Single(d => d.Device.Id == "desk").DisplayName);
        Assert.Equal("Headphones (Desk Audio)", rig.Output("gone").Name);
    }

    [Fact]
    public void Snapshots_carry_losses_dropouts_and_the_added_latency_while_playing()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        var stats = new PipelineStats(Underruns: 3, Overruns: 0, FillMilliseconds: 90, SmoothedFillMilliseconds: 90, Correction: 1, Dropouts: 2);
        rig.Outputs.For("b").Stats = stats;
        rig.Outputs.For("c").Stats = stats;
        rig.Captures.Created.Single().Losses = 4;

        rig.Catalog.SetState("c", EndpointState.Unplugged);

        Assert.Equal(4, rig.Last.Source!.Losses);
        Assert.Equal(2, rig.Output("b").Dropouts);
        Assert.Equal(LatencyEstimate.Milliseconds(stats, 0), rig.Output("b").AddedLatencyMs);
        Assert.Null(rig.Output("c").AddedLatencyMs); // waiting: nothing is heard
    }

    [Fact]
    public void Shows_whether_the_source_is_the_windows_output()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        Assert.True(rig.Last.Source!.IsWindowsOutput);

        rig.Catalog.ChangeDefault("c");

        Assert.False(rig.Last.Source!.IsWindowsOutput);
        Assert.Equal("c", rig.Last.WindowsOutputId);
    }

    [Fact]
    public void Device_and_format_changes_are_published_while_not_sharing()
    {
        rig.Store.Stored = HostRig.Saved(resume: false);
        using var host = rig.Create();

        rig.Catalog.AddAndActivate("d", "Headphones (Earbuds D)");
        Assert.Contains(rig.Last.Devices, d => d.DisplayName == "Earbuds D");

        var count = rig.Snapshots.Count;
        rig.Catalog.RaiseFormatChanged("b"); // a new sample rate to show
        Assert.Equal(count + 1, rig.Snapshots.Count);
    }

    [Fact]
    public void A_locked_settings_file_is_explained()
    {
        rig.Store.Stored = HostRig.Saved();
        rig.Store.ReadState = SettingsFileState.Unreadable;

        using var host = rig.Create();

        Assert.StartsWith("Couldn't read your settings file", rig.Last.Notice!.Text);
        Assert.EndsWith("then restart Amisona.", rig.Last.Notice!.Text);
    }

    [Fact]
    public void A_corrupt_settings_file_starts_fresh_with_a_notice()
    {
        rig.Store.ReadState = SettingsFileState.Corrupt;

        using var host = rig.Create();

        Assert.True(rig.Last.IsFirstRun);
        Assert.Contains("settings.bad.json", rig.Last.Notice!.Text);
        Assert.Contains("so Amisona started fresh", rig.Last.Notice!.Text);
    }

    [Fact]
    public void A_failed_save_is_reported_once_and_cleared_by_one_that_works()
    {
        rig.Store.Stored = HostRig.Saved(resume: false);
        rig.Store.SaveFails = true;
        using var host = rig.Create();

        host.StartSharing();
        rig.Dispatcher.RunScheduled();
        host.StopSharing();
        host.StartSharing();
        rig.Dispatcher.RunScheduled();

        Assert.StartsWith("Couldn't save your settings", rig.Last.Notice!.Text);
        Assert.Single(rig.Log.Lines, line => line == "ERROR Couldn't save settings");

        rig.Store.SaveFails = false;
        host.StopSharing();
        host.StartSharing(); // still a change from the file, which says sharing was off
        rig.Dispatcher.RunScheduled();
        Assert.Null(rig.Last.Notice);
    }

    [Fact]
    public void A_failed_save_shows_its_notice_at_once()
    {
        rig.Store.Stored = HostRig.Saved();
        rig.Store.SaveFails = true;
        using var host = rig.Create();
        host.StopSharing();
        var count = rig.Snapshots.Count;

        rig.Dispatcher.RunScheduled(); // the save is due and fails; sharing is off, so no tick would show it

        Assert.Equal(count + 1, rig.Snapshots.Count);
        Assert.StartsWith("Couldn't save your settings", rig.Last.Notice!.Text);
    }

    [Fact]
    public void Closing_saves_changes_still_waiting_to_be_saved()
    {
        rig.Store.Stored = HostRig.Saved(resume: false);
        var host = rig.Create();
        host.StartSharing();

        host.Dispose();

        Assert.True(rig.Store.Stored!.ResumeSharing);
        Assert.True(rig.Captures.Created.Single().Disposed);
        Assert.False(rig.Catalog.HasDeviceSubscribers);
    }

    [Fact]
    public void Closing_keeps_sharing_on_for_the_next_launch()
    {
        rig.Store.Stored = HostRig.Saved();
        var host = rig.Create();

        host.Dispose();

        Assert.Equal(0, rig.Store.Saves);
        Assert.True(rig.Store.Stored!.ResumeSharing);
    }

    [Fact]
    public void A_notice_can_be_dismissed_but_only_by_its_own_id()
    {
        rig.Store.ReadState = SettingsFileState.Corrupt;
        using var host = rig.Create();
        var id = rig.Last.Notice!.Id;

        host.DismissNotice(id + 1);
        Assert.NotNull(rig.Last.Notice);

        host.DismissNotice(id);
        Assert.Null(rig.Last.Notice);
    }

    [Fact]
    public void While_sharing_the_guard_moves_windows_back_and_says_so()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();

        rig.Catalog.AddAndActivate("d", "Headphones (Earbuds D)");
        rig.Catalog.ChangeDefault("d");

        Assert.Equal(new[] { "src" }, rig.Setter.Calls);
        Assert.Equal("Windows switched its output to Earbuds D when it connected. Moved it back to Headphones A.", rig.Last.Notice!.Text);
    }

    [Fact]
    public void The_guard_leaves_windows_alone_while_sharing_is_off()
    {
        rig.Store.Stored = HostRig.Saved(resume: false);
        using var host = rig.Create();

        rig.Catalog.AddAndActivate("d", "Headphones (Earbuds D)");
        rig.Catalog.ChangeDefault("d");

        Assert.Empty(rig.Setter.Calls);
    }

    [Fact]
    public void The_guard_leaves_windows_alone_when_keep_windows_output_is_off()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();

        rig.Catalog.AddAndActivate("d", "Headphones (Earbuds D)");
        rig.Catalog.ChangeDefault("d");

        Assert.Empty(rig.Setter.Calls);
        Assert.False(rig.Last.KeepWindowsOutput);
    }

    [Fact]
    public void The_guard_follows_the_source_to_its_other_endpoint()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();

        // The source reconnects on its other connection type; the guard makes that endpoint the Windows output.
        rig.Catalog.SetState("src", EndpointState.Unplugged);
        rig.Catalog.AddAndActivate("src-le", "Headphones (2- Headphones A)");
        Assert.Equal(new[] { "src-le" }, rig.Setter.Calls);

        rig.Catalog.AddAndActivate("d", "Headphones (Earbuds D)");
        rig.Catalog.ChangeDefault("d");

        Assert.Equal(new[] { "src-le", "src-le" }, rig.Setter.Calls);
    }

    [Fact]
    public void A_failed_switch_back_is_reported()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create(new ThrowingSetter());

        rig.Catalog.AddAndActivate("d", "Headphones (Earbuds D)");
        rig.Catalog.ChangeDefault("d");

        Assert.Equal("Couldn't move the Windows output back to Headphones A: access denied", rig.Last.Notice!.Text);
        Assert.Contains(rig.Log.Lines, line => line.StartsWith("ERROR Couldn't switch the Windows output back", StringComparison.Ordinal));
    }
}
