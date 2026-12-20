using Amisona.App.ViewModels;
using Amisona.Core.Devices;
using Amisona.Core.Engine;

namespace Amisona.App.Tests.ViewModels;

public class OutputNodeViewModelTests
{
    private readonly FakeSharingEngine engine = new();
    private readonly TestClock clock = new();

    private OutputNodeViewModel Create(OutputState state = OutputState.Playing, int volume = 70, string? error = null) =>
        new(engine, Snap.Output(1, "b", "My Earbuds", state, volume: volume, delay: 40, error: error, connection: ConnectionKind.Bluetooth, sampleRate: 48000, latency: 182), Snap.Source(), clock.Read);

    [Fact]
    public void An_output_waiting_out_a_short_error_says_connecting()
    {
        var node = new OutputNodeViewModel(new FakeSharingEngine(), Snap.Output(1, "b", "My Earbuds", OutputState.Waiting) with { Connecting = true }, Snap.Source(), () => 0);

        Assert.Equal("Connecting…", node.StatusText);
    }

    [Fact]
    public void Knows_its_device()
    {
        Assert.Equal("b", Create().DeviceId);
    }

    [Fact]
    public void Shows_the_snapshot()
    {
        var node = Create();

        Assert.Equal("My Earbuds", node.Name);
        Assert.Equal("Playing", node.StatusText);
        Assert.Equal(70, node.Volume);
        Assert.Equal("40 ms", node.DelayText);
        Assert.Equal(new[] { "Bluetooth", "48 kHz", "App adds about 180 ms" }, node.InfoParts);
        Assert.True(node.IsFlowing);
        Assert.Empty(engine.Calls);
    }

    [Fact]
    public void Is_named_after_its_device_for_screen_readers()
    {
        Assert.Equal("My Earbuds", Create().ToString());
    }

    [Fact]
    public void Moving_the_sliders_sends_the_values_to_the_engine()
    {
        var node = Create();

        node.Volume = 30;
        node.DelayMs = 120;

        Assert.Equal(new[] { "SetVolume 1 30", "SetDelay 1 120" }, engine.Calls);
    }

    [Fact]
    public void Snapshots_taken_before_a_slider_move_do_not_move_it_back()
    {
        var node = Create();
        node.Volume = 30;

        clock.Now += 500;
        node.Apply(Snap.Output(1, "b", "My Earbuds", volume: 70), Snap.Source());
        Assert.Equal(30, node.Volume);

        clock.Now += 1000;
        node.Apply(Snap.Output(1, "b", "My Earbuds", volume: 70), Snap.Source());
        Assert.Equal(70, node.Volume); // the hold is over: the engine's value wins again
        Assert.Single(engine.Calls);
    }

    [Fact]
    public async Task The_test_sound_says_why_it_did_not_play()
    {
        var waiting = Create(OutputState.Waiting);
        engine.TestSoundResult = TestSoundResult.NotConnected;
        await waiting.TestSoundCommand.ExecuteAsync(null);
        Assert.Equal("Not connected", waiting.TestSoundMessage);

        var failed = Create(OutputState.Error, error: "device busy");
        engine.TestSoundResult = TestSoundResult.Failed;
        await failed.TestSoundCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't play the test sound", failed.TestSoundMessage);

        engine.TestSoundResult = TestSoundResult.Played;
        await failed.TestSoundCommand.ExecuteAsync(null);
        Assert.Null(failed.TestSoundMessage);
    }

    [Fact]
    public void The_test_sound_message_goes_when_the_state_changes()
    {
        var node = Create(OutputState.Waiting);
        engine.TestSoundResult = TestSoundResult.NotConnected;
        node.TestSoundCommand.Execute(null);
        Assert.Equal("Not connected", node.TestSoundMessage);

        node.Apply(Snap.Output(1, "b", "My Earbuds"), Snap.Source());

        Assert.Null(node.TestSoundMessage);
    }

    [Fact]
    public void Try_again_waits_for_the_source()
    {
        var node = Create(OutputState.Error, error: "device busy");

        node.Apply(Snap.Output(1, "b", "My Earbuds", OutputState.Error, error: "device busy"), Snap.Source(status: CaptureStatus.Missing));

        Assert.False(node.CanRetry);
        Assert.True(node.IsError); // the details still show the whole error
    }

    [Fact]
    public void The_latency_shown_holds_still_while_the_measurement_wanders()
    {
        var node = Create();

        node.Apply(Snap.Output(1, "b", "My Earbuds", latency: 186.5), Snap.Source());
        Assert.Contains("App adds about 180 ms", node.InfoParts);

        node.Apply(Snap.Output(1, "b", "My Earbuds", latency: 191), Snap.Source());
        Assert.Contains("App adds about 190 ms", node.InfoParts);
    }

    [Fact]
    public void Remove_try_again_and_pick_go_to_the_engine()
    {
        var node = Create(OutputState.Error, error: "device busy");
        Assert.True(node.CanRetry);

        node.RemoveCommand.Execute(null);
        node.RetryCommand.Execute(null);
        node.PickCommand.Execute(new DeviceChoice(Snap.Device("x2", "Twin")));

        Assert.Equal(new[] { "RemoveOutput 1", "RetryOutput 1", "BindOutput 1 x2" }, engine.Calls);
    }

    [Fact]
    public void Offers_the_devices_to_pick_from_while_several_match()
    {
        var node = Create(OutputState.Waiting);
        Assert.False(node.IsExpanded);

        node.Apply(
            Snap.Output(1, "gone", "Twin", OutputState.Waiting, candidates: [Snap.Device("x1", "Headphones (Twin)"), Snap.Device("x2", "Headphones (2- Twin)")]),
            Snap.Source());

        Assert.True(node.HasCandidates);
        Assert.True(node.IsExpanded); // the choice is in the details
        Assert.Equal(new[] { "Headphones (Twin)", "Headphones (2- Twin)" }, node.Candidates.Select(c => c.FullName));
    }
}
