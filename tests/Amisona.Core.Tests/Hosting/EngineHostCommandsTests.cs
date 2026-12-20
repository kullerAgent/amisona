using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;
using Amisona.Core.Settings;

namespace Amisona.Core.Tests.Hosting;

public class EngineHostCommandsTests
{
    private readonly HostRig rig = new();

    [Fact]
    public void Choosing_another_source_keeps_the_outputs_playing()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        var earbuds = rig.Outputs.For("b");

        host.SetSource("spdif");

        Assert.Equal("spdif", rig.Last.Source!.DeviceId);
        Assert.Equal(CaptureStatus.Running, rig.Last.Source.Status);
        Assert.Equal(OutputState.Playing, rig.Output("b").State);
        Assert.Single(rig.Outputs.Created, o => o.DeviceId == "b");
        Assert.Same(earbuds, rig.Outputs.For("b"));
    }

    [Fact]
    public void Choosing_an_output_as_the_source_removes_it_with_a_notice()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();

        host.SetSource("b");

        Assert.Equal("b", rig.Last.Source!.DeviceId);
        Assert.Equal(new[] { "c" }, rig.Last.Outputs.Select(o => o.DeviceId));
        Assert.Equal("My Earbuds is now the sound source, so it was removed from outputs.", rig.Last.Notice!.Text);
    }

    [Fact]
    public void Outputs_can_be_added_and_removed_while_sharing()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();

        host.AddOutput("spdif");
        Assert.Equal(OutputState.Playing, rig.Output("spdif").State);

        host.RemoveOutput(rig.Output("c").Key);
        rig.Dispatcher.RunScheduled();

        Assert.Equal(new[] { "b", "spdif" }, rig.Last.Outputs.Select(o => o.DeviceId));
        Assert.Equal(new[] { "b", "spdif" }, rig.Store.Stored!.Outputs.Select(o => o.Id));
    }

    [Fact]
    public void The_source_cannot_be_added_as_an_output()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();

        host.AddOutput("src");

        Assert.Equal(2, rig.Last.Outputs.Count);
    }

    [Fact]
    public void Volume_and_delay_reach_the_output_and_are_saved()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        var key = rig.Output("b").Key;

        host.SetVolume(key, 40);
        host.SetDelay(key, 120);
        rig.Dispatcher.RunScheduled();

        Assert.Equal(40, rig.Outputs.For("b").Volume);
        Assert.Equal(120, rig.Outputs.For("b").Delay);
        Assert.Equal(new OutputSettings("b", "Headphones (My Earbuds)", 40, 120), rig.Store.Stored!.Outputs[0]);
    }

    [Fact]
    public async Task The_test_sound_result_comes_back()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();

        var result = await host.PlayTestSoundAsync(rig.Output("b").Key);

        Assert.Equal(TestSoundResult.Played, result);
        Assert.Equal(1, rig.Outputs.For("b").TestSounds);
    }

    [Fact]
    public void Picking_a_candidate_binds_the_output()
    {
        rig.Catalog.Add("x1", "Headphones (Twin)");
        rig.Catalog.Add("x2", "Headphones (2- Twin)");
        rig.Store.Stored = HostRig.Saved() with { Outputs = [new OutputSettings("gone", "Headphones (Twin)")] };
        using var host = rig.Create();
        var output = rig.Last.Outputs.Single();
        Assert.Equal(OutputState.Waiting, output.State);
        Assert.Equal(2, output.Candidates.Count);

        host.BindOutput(output.Key, "x2");

        Assert.Equal(OutputState.Playing, rig.Last.Outputs.Single().State);
        Assert.Equal("x2", rig.Last.Outputs.Single().DeviceId);
    }

    [Fact]
    public void Try_again_restarts_an_output_in_error()
    {
        rig.Outputs.StartFault = ("device busy", false);
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        Assert.Equal(OutputState.Error, rig.Output("b").State);

        rig.Outputs.For("b").StartFault = null;
        host.RetryOutput(rig.Output("b").Key);

        Assert.Equal(OutputState.Playing, rig.Output("b").State);
    }

    [Fact]
    public void The_first_run_saves_the_choices_and_starts_sharing()
    {
        using var host = rig.Create();

        host.CompleteFirstRun("src", ["b", "src"], makeWindowsOutput: false);
        rig.Dispatcher.RunScheduled();

        Assert.False(rig.Last.IsFirstRun);
        Assert.True(rig.Last.Sharing);
        var saved = rig.Store.Stored!;
        Assert.Equal(new SavedDevice("src", "Headphones (Headphones A)"), saved.CaptureDevice);
        Assert.Equal(new[] { "b" }, saved.Outputs.Select(o => o.Id));
        Assert.True(saved.ResumeSharing);
        Assert.True(saved.KeepWindowsOutput); // the source is the Windows output
        Assert.Empty(rig.Setter.Calls);
    }

    [Fact]
    public void During_the_first_run_only_completing_it_changes_the_setup()
    {
        using var host = rig.Create();

        host.SetSource("b");
        host.AddOutput("c");
        Assert.Null(rig.Last.Source);
        Assert.Empty(rig.Last.Outputs);

        host.CompleteFirstRun("src", ["b"], makeWindowsOutput: false);
        host.CompleteFirstRun("spdif", ["c"], makeWindowsOutput: false); // a second one changes nothing

        Assert.Equal("src", rig.Last.Source!.DeviceId);
        Assert.Equal(new[] { "b" }, rig.Last.Outputs.Select(o => o.DeviceId));
    }

    [Fact]
    public void A_first_run_with_a_silent_source_makes_it_the_windows_output_and_keeps_it_there()
    {
        using var host = rig.Create();

        host.CompleteFirstRun("spdif", ["b", "c"], makeWindowsOutput: true);

        Assert.Equal(new[] { "spdif" }, rig.Setter.Calls);
        Assert.True(rig.Last.KeepWindowsOutput);
        Assert.True(rig.Last.Source!.IsWindowsOutput);
    }

    [Fact]
    public void A_first_run_on_a_source_that_is_not_the_windows_output_leaves_the_guard_off()
    {
        using var host = rig.Create();

        host.CompleteFirstRun("spdif", ["b"], makeWindowsOutput: false);

        Assert.Empty(rig.Setter.Calls);
        Assert.False(rig.Last.KeepWindowsOutput);
    }

    [Fact]
    public void A_first_run_whose_switch_fails_leaves_keep_off_and_windows_alone_on_a_reconnect()
    {
        using var host = rig.Create(new FailsOnceSetter(rig.Setter));

        host.CompleteFirstRun("spdif", ["b"], makeWindowsOutput: true);
        rig.Dispatcher.RunScheduled();

        Assert.False(rig.Last.KeepWindowsOutput);
        Assert.False(rig.Store.Stored!.KeepWindowsOutput);
        Assert.Equal("Couldn't make Digital Output (USB Audio) the Windows output: access denied", rig.Last.Notice!.Text);

        // The source drops and comes back: Windows stays where it is.
        rig.Catalog.SetState("spdif", EndpointState.Unplugged);
        rig.Catalog.SetState("spdif", EndpointState.Active);
        Assert.Empty(rig.Setter.Calls);
    }

    [Fact]
    public void After_a_failed_first_run_switch_make_it_the_windows_output_turns_keep_on()
    {
        using var host = rig.Create(new FailsOnceSetter(rig.Setter));
        host.CompleteFirstRun("spdif", ["b"], makeWindowsOutput: true);
        Assert.False(rig.Last.KeepWindowsOutput);

        host.MakeSourceWindowsOutput();

        Assert.Equal(new[] { "spdif" }, rig.Setter.Calls);
        Assert.True(rig.Last.KeepWindowsOutput);
        Assert.Null(rig.Last.Notice); // the failed switch's notice is no longer true
    }

    [Fact]
    public void A_first_run_switch_turns_keep_on_before_windows_reports_the_new_output()
    {
        // The real catalog learns about the new Windows output later, from Windows' own event.
        var setter = new CallOnlySetter();
        using var host = rig.Create(setter);

        host.CompleteFirstRun("spdif", ["b"], makeWindowsOutput: true);

        Assert.Equal(new[] { "spdif" }, setter.Calls);
        Assert.True(rig.Last.KeepWindowsOutput);
    }

    [Fact]
    public void A_switch_that_works_clears_the_failed_switch_notice_but_not_a_newer_one()
    {
        rig.Store.Stored = HostRig.Saved() with { CaptureDevice = new SavedDevice("spdif", "Digital Output (USB Audio)") };
        using var host = rig.Create(new FailsOnceSetter(rig.Setter));
        host.MakeSourceWindowsOutput();
        Assert.Equal("Couldn't make Digital Output (USB Audio) the Windows output: access denied", rig.Last.Notice!.Text);

        rig.Captures.Created.Single().Fail("capture stopped");
        host.MakeSourceWindowsOutput();

        Assert.Equal(new[] { "spdif" }, rig.Setter.Calls);
        Assert.Equal("Can't get sound from Digital Output (USB Audio): capture stopped. Trying again.", rig.Last.Notice!.Text);
    }

    [Fact]
    public void Nothing_is_saved_when_the_settings_file_could_not_be_read()
    {
        rig.Store.ReadState = SettingsFileState.Unreadable;
        using var host = rig.Create();

        host.CompleteFirstRun("src", ["b"], makeWindowsOutput: false);
        rig.Dispatcher.RunScheduled();
        host.Dispose();

        Assert.Equal(0, rig.Store.Saves);
    }

    [Fact]
    public void Make_it_the_windows_output_switches_once()
    {
        rig.Store.Stored = HostRig.Saved() with { CaptureDevice = new SavedDevice("spdif", "Digital Output (USB Audio)") };
        using var host = rig.Create();
        Assert.False(rig.Last.Source!.IsWindowsOutput);

        host.MakeSourceWindowsOutput();

        Assert.Equal(new[] { "spdif" }, rig.Setter.Calls);
        Assert.True(rig.Last.Source!.IsWindowsOutput);
    }

    [Fact]
    public void A_failed_switch_shows_a_notice()
    {
        rig.Store.Stored = HostRig.Saved() with { CaptureDevice = new SavedDevice("spdif", "Digital Output (USB Audio)") };
        using var host = rig.Create(new ThrowingSetter());

        host.MakeSourceWindowsOutput();

        Assert.Equal("Couldn't make Digital Output (USB Audio) the Windows output: access denied", rig.Last.Notice!.Text);
    }

    [Fact]
    public void The_switches_are_saved()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();

        host.SetKeepWindowsOutput(false);
        host.SetStartWithWindows(true);
        rig.Dispatcher.RunScheduled();

        Assert.False(rig.Store.Stored!.KeepWindowsOutput);
        Assert.True(rig.Store.Stored!.StartWithWindows);
        Assert.True(rig.Last.StartWithWindows);
    }

    [Fact]
    public void Picking_a_source_that_is_not_the_windows_output_turns_keep_off_and_says_so()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();

        host.SetSource("spdif");
        rig.Dispatcher.RunScheduled();

        Assert.False(rig.Last.KeepWindowsOutput);
        Assert.Equal("Keep Windows on Digital Output (USB Audio) is off until you make it the Windows output.", rig.Last.Notice!.Text);
        Assert.False(rig.Store.Stored!.KeepWindowsOutput);
        Assert.Empty(rig.Setter.Calls);
    }

    [Fact]
    public void After_picking_an_output_that_is_not_the_windows_output_a_reconnect_leaves_windows_alone()
    {
        using var host = CreateOnDigitalOutput();

        host.SetSource("src");
        Assert.Equal(
            "Headphones A is now the sound source, so it was removed from outputs. Keep Windows on Headphones A is off until you make it the Windows output.",
            rig.Last.Notice!.Text);

        // Headphones A drops and comes back (rule 2), then Windows moves to a device that connects (rule 1).
        rig.Catalog.SetState("src", EndpointState.Unplugged);
        rig.Catalog.SetState("src", EndpointState.Active);
        rig.Catalog.AddAndActivate("d", "Headphones (Earbuds D)");
        rig.Catalog.ChangeDefault("d");

        Assert.Empty(rig.Setter.Calls);
        Assert.False(rig.Last.KeepWindowsOutput);
    }

    [Fact]
    public void Making_the_picked_output_the_windows_output_turns_keep_back_on_and_keeps_the_removal_notice()
    {
        using var host = CreateOnDigitalOutput();
        host.SetSource("src");
        Assert.False(rig.Last.KeepWindowsOutput);

        host.MakeSourceWindowsOutput();
        rig.Dispatcher.RunScheduled();

        Assert.Equal(new[] { "src" }, rig.Setter.Calls);
        Assert.True(rig.Last.KeepWindowsOutput);
        Assert.True(rig.Store.Stored!.KeepWindowsOutput);
        Assert.Equal("Headphones A is now the sound source, so it was removed from outputs.", rig.Last.Notice!.Text);
        Assert.Equal(new[] { "b" }, rig.Last.Outputs.Select(o => o.DeviceId));

        // The guard keeps Windows on the new source again.
        rig.Catalog.AddAndActivate("d", "Headphones (Earbuds D)");
        rig.Catalog.ChangeDefault("d");
        Assert.Equal(new[] { "src", "src" }, rig.Setter.Calls);
    }

    [Fact]
    public void Making_a_picked_source_the_windows_output_turns_keep_back_on_and_clears_the_notice()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        host.SetSource("spdif");
        Assert.NotNull(rig.Last.Notice);

        host.MakeSourceWindowsOutput();

        Assert.Equal(new[] { "spdif" }, rig.Setter.Calls);
        Assert.True(rig.Last.KeepWindowsOutput);
        Assert.Null(rig.Last.Notice);
    }

    [Fact]
    public void Keep_turned_off_by_the_user_stays_off_after_make_it_the_windows_output()
    {
        rig.Store.Stored = HostRig.Saved(keep: false);
        using var host = rig.Create();

        host.SetSource("spdif");
        Assert.Null(rig.Last.Notice);
        host.MakeSourceWindowsOutput();

        Assert.Equal(new[] { "spdif" }, rig.Setter.Calls);
        Assert.False(rig.Last.KeepWindowsOutput);
    }

    [Fact]
    public void Turning_keep_on_or_off_by_hand_ends_the_wait_for_the_source()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        host.SetSource("b");
        Assert.False(rig.Last.KeepWindowsOutput);

        // The notice no longer says Keep is off.
        host.SetKeepWindowsOutput(true);
        Assert.Equal("My Earbuds is now the sound source, so it was removed from outputs.", rig.Last.Notice!.Text);

        // Turned off by the user, it stays off.
        host.SetKeepWindowsOutput(false);
        host.MakeSourceWindowsOutput();
        Assert.Equal(new[] { "b" }, rig.Setter.Calls);
        Assert.False(rig.Last.KeepWindowsOutput);
    }

    [Fact]
    public void Picking_the_windows_output_as_the_source_leaves_keep_on()
    {
        rig.Store.Stored = HostRig.Saved() with { CaptureDevice = new SavedDevice("spdif", "Digital Output (USB Audio)") };
        using var host = rig.Create();

        host.SetSource("src");

        Assert.True(rig.Last.KeepWindowsOutput);
        Assert.Null(rig.Last.Notice);
        Assert.Empty(rig.Setter.Calls);
    }

    [Fact]
    public void Picking_the_windows_output_again_turns_keep_back_on()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        host.SetSource("spdif");
        Assert.False(rig.Last.KeepWindowsOutput);

        host.SetSource("src");
        rig.Dispatcher.RunScheduled();

        Assert.True(rig.Last.KeepWindowsOutput);
        Assert.True(rig.Store.Stored!.KeepWindowsOutput);
        Assert.Null(rig.Last.Notice);
        Assert.Empty(rig.Setter.Calls);
    }

    [Fact]
    public void Another_pick_while_keep_is_off_names_the_new_source()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create();
        host.SetSource("spdif");

        host.SetSource("c");
        Assert.Equal(
            "Speaker C is now the sound source, so it was removed from outputs. Keep Windows on Speaker C is off until you make it the Windows output.",
            rig.Last.Notice!.Text);

        host.MakeSourceWindowsOutput();
        Assert.Equal(new[] { "c" }, rig.Setter.Calls);
        Assert.True(rig.Last.KeepWindowsOutput);
        Assert.Equal("Speaker C is now the sound source, so it was removed from outputs.", rig.Last.Notice!.Text);
    }

    [Fact]
    public void A_failed_switch_leaves_keep_off()
    {
        rig.Store.Stored = HostRig.Saved();
        using var host = rig.Create(new ThrowingSetter());
        host.SetSource("spdif");

        host.MakeSourceWindowsOutput();

        Assert.False(rig.Last.KeepWindowsOutput);
        Assert.Equal("Couldn't make Digital Output (USB Audio) the Windows output: access denied", rig.Last.Notice!.Text);
    }

    /// <summary>Windows on the digital output, which is the source, with Keep on; Headphones A and My Earbuds are outputs.</summary>
    private EngineHost CreateOnDigitalOutput()
    {
        rig.Catalog.ChangeDefault("spdif");
        rig.Store.Stored = HostRig.Saved() with
        {
            CaptureDevice = new SavedDevice("spdif", "Digital Output (USB Audio)"),
            Outputs = [new OutputSettings("src", "Headphones (Headphones A)"), new OutputSettings("b", "Headphones (My Earbuds)")],
        };
        return rig.Create();
    }

    /// <summary>Windows refuses the first switch; later ones reach the rig's setter, which records them.</summary>
    private sealed class FailsOnceSetter(IDefaultOutputSetter inner) : IDefaultOutputSetter
    {
        private bool failed;

        public void SetDefault(string deviceId)
        {
            if (!failed)
            {
                failed = true;
                throw new InvalidOperationException("access denied");
            }

            inner.SetDefault(deviceId);
        }
    }

    /// <summary>Records the switch but leaves the catalog as it is, like Windows before its event arrives.</summary>
    private sealed class CallOnlySetter : IDefaultOutputSetter
    {
        public List<string> Calls { get; } = [];

        public void SetDefault(string deviceId) => Calls.Add(deviceId);
    }
}
