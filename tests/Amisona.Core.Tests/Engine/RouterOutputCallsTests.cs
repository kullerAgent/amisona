using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Settings;

namespace Amisona.Core.Tests.Engine;

/// <summary>
/// The calls the window makes on a running Router: stable keys, adding, removing and binding outputs, changing the
/// source, reading the level.
/// </summary>
public class RouterOutputCallsTests
{
    private static readonly AudioFormat Stereo48 = new(48000, 2);
    private static readonly SavedDevice Source = new("src", "Headphones (Headphones A)");
    private static readonly SavedDevice Digital = new("spdif", "Digital Output (USB Audio)");

    private readonly FakeCatalog catalog = new();
    private readonly FakeCaptureFactory captures = new(Stereo48);
    private readonly FakeOutputFactory outputs = new();
    private readonly ImmediateDispatcher dispatcher = new();
    private readonly Router router;

    public RouterOutputCallsTests()
    {
        router = new Router(catalog, captures, outputs, dispatcher);
        catalog.Add("src", "Headphones (Headphones A)");
        catalog.Add("b", "Headphones (My Earbuds)");
        catalog.Add("c", "Speakers (Speaker C)");
    }

    private static OutputSettings Out(string id, string name) => new(id, name);

    private static OutputSettings Earbuds => Out("b", "Headphones (My Earbuds)");

    private static OutputSettings Speaker => Out("c", "Speakers (Speaker C)");

    private OutputSlot Slot(string deviceId) => router.Outputs.Single(s => s.Settings.Id == deviceId);

    private void StartWith(params OutputSettings[] settings)
    {
        router.Configure(Source, settings);
        router.Start();
    }

    [Fact]
    public void A_key_still_finds_the_output_after_it_rebinds_to_a_new_endpoint()
    {
        catalog.Add("b-classic", "Headphones (Earbuds B)");
        StartWith(Out("b-classic", "Headphones (Earbuds B)"));
        var key = router.Outputs.Single().Key;

        catalog.SetState("b-classic", EndpointState.Unplugged);
        catalog.AddAndActivate("b-le", "Headphones (2- Earbuds B)");
        router.SetVolume(key, 30);
        router.SetDelay(key, 80);

        Assert.Equal(30, outputs.For("b-le").Volume);
        Assert.Equal(80, outputs.For("b-le").Delay);
        Assert.Equal(TestSoundResult.Played, router.PlayTestSound(key));
    }

    [Fact]
    public void Every_output_gets_its_own_key_and_old_keys_find_nothing_after_configure()
    {
        router.Configure(Source, [Earbuds, Speaker]);
        var first = router.Outputs.Select(s => s.Key).ToList();

        router.Configure(Source, [Earbuds]);

        Assert.NotEqual(first[0], first[1]);
        Assert.DoesNotContain(router.Outputs.Single().Key, first);
        router.SetVolume(first[0], 10);
        Assert.Equal(100, router.Outputs.Single().Settings.Volume);
        Assert.Equal(TestSoundResult.NotConnected, router.PlayTestSound(first[0]));
    }

    [Fact]
    public void Adding_an_output_while_sharing_starts_it_and_leaves_the_others_playing()
    {
        StartWith(Earbuds);
        var earbuds = outputs.For("b");

        var key = router.AddOutput(Speaker);

        Assert.Equal(Slot("c").Key, key);
        Assert.Equal(OutputState.Playing, Slot("c").State);
        Assert.Equal(Stereo48, outputs.For("c").StartFormats.Single());
        Assert.Same(earbuds, Slot("b").Output);
        Assert.Single(earbuds.StartFormats);
        captures.Created.Single().Emit(new float[96]);
        Assert.Equal(96, outputs.For("c").SamplesWritten);
    }

    [Fact]
    public void Adding_an_output_while_stopped_only_remembers_it()
    {
        router.Configure(Source, []);

        router.AddOutput(Earbuds);

        Assert.Equal(OutputState.Stopped, Slot("b").State);
        Assert.Empty(outputs.Created);
        router.Start();
        Assert.Equal(OutputState.Playing, Slot("b").State);
    }

    [Fact]
    public void An_output_that_is_already_added_or_is_the_source_is_refused()
    {
        router.Configure(Source, [Earbuds]);

        Assert.Null(router.AddOutput(Earbuds));
        Assert.Null(router.AddOutput(Out("src", "Headphones (Headphones A)")));
        Assert.Single(router.Outputs);
    }

    [Fact]
    public void Removing_an_output_closes_it_and_leaves_the_others_playing()
    {
        StartWith(Earbuds, Speaker);
        var earbuds = outputs.For("b");
        var speaker = outputs.For("c");

        Assert.True(router.RemoveOutput(Slot("c").Key));

        Assert.True(speaker.Disposed);
        Assert.DoesNotContain(router.Outputs, s => s.Settings.Id == "c");
        Assert.Single(earbuds.StartFormats);
        captures.Created.Single().Emit(new float[96]);
        Assert.Equal(0, speaker.WriteCalls);
        Assert.Equal(96, earbuds.SamplesWritten);
        Assert.False(router.RemoveOutput(new OutputKey(999)));
    }

    [Fact]
    public void Removing_one_of_two_same_named_outputs_lets_the_other_match_by_name()
    {
        // Two saved twins, both switched off; a third endpoint with their name can't be given to either.
        catalog.Add("t1", "Headphones (Twin)", EndpointState.Unplugged);
        catalog.Add("t2", "Headphones (Twin)", EndpointState.Unplugged);
        catalog.Add("t3", "Headphones (2- Twin)");
        StartWith(Out("t1", "Headphones (Twin)"), Out("t2", "Headphones (Twin)"));
        Assert.Equal(OutputState.Waiting, Slot("t1").State);

        router.RemoveOutput(Slot("t2").Key);

        var slot = router.Outputs.Single();
        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("t3", slot.Settings.Id);
    }

    [Fact]
    public void Picking_a_candidate_binds_the_output_to_it()
    {
        catalog.Add("x1", "Headphones (Twin)");
        catalog.Add("x2", "Headphones (2- Twin)");
        StartWith(Out("gone", "Headphones (Twin)"));
        var slot = router.Outputs.Single();
        Assert.Equal(OutputState.Waiting, slot.State);
        Assert.Equal(2, slot.Candidates.Count);

        Assert.True(router.Bind(slot.Key, "x2"));

        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("x2", slot.Settings.Id);
        Assert.Empty(slot.Candidates);
    }

    [Fact]
    public void Binding_one_of_two_same_named_outputs_leaves_the_other_only_the_endpoint_still_free()
    {
        catalog.Add("x1", "Headphones (Twin)");
        catalog.Add("x2", "Headphones (2- Twin)");
        StartWith(Out("gone-1", "Headphones (Twin)"), Out("gone-2", "Headphones (Twin)"));
        var first = router.Outputs[0];
        var second = router.Outputs[1];
        Assert.Equal(2, second.Candidates.Count);

        router.Bind(first.Key, "x1");

        Assert.Equal(new[] { "x2" }, second.Candidates.Select(device => device.Id));
    }

    [Fact]
    public void Binding_to_the_source_another_outputs_device_or_an_unknown_one_is_refused()
    {
        StartWith(Earbuds, Speaker);

        Assert.False(router.Bind(Slot("b").Key, "src"));
        Assert.False(router.Bind(Slot("b").Key, "c"));
        Assert.False(router.Bind(Slot("b").Key, "nowhere"));
        Assert.Equal(OutputState.Playing, Slot("b").State);
    }

    [Fact]
    public void Try_again_restarts_an_output_in_error()
    {
        outputs.StartFault = ("device busy", false);
        StartWith(Earbuds);
        Assert.Equal(OutputState.Error, Slot("b").State);

        outputs.For("b").StartFault = null;
        router.Retry(Slot("b").Key);

        Assert.Equal(OutputState.Playing, Slot("b").State);
        Assert.Null(Slot("b").Error);
    }

    [Fact]
    public void Try_again_waits_for_the_source_while_it_is_missing()
    {
        outputs.StartFault = ("device busy", false);
        StartWith(Earbuds);
        catalog.SetState("src", EndpointState.Unplugged);

        outputs.For("b").StartFault = null;
        router.Retry(Slot("b").Key);

        Assert.Equal(OutputState.Error, Slot("b").State);
        Assert.Equal("device busy", Slot("b").Error);
    }

    [Fact]
    public void Changing_the_source_restarts_the_outputs_on_its_format_without_recreating_them()
    {
        catalog.Add("spdif", Digital.Name);
        StartWith(Earbuds);
        var earbuds = outputs.For("b");
        var oldCapture = captures.Created.Single();
        captures.Format = new AudioFormat(44100, 2);

        router.SetCaptureDevice(Digital);

        Assert.True(oldCapture.Disposed);
        Assert.Equal("spdif", captures.Created.Last().Device.Id);
        Assert.Equal("spdif", router.CaptureDevice!.Id);
        Assert.Same(earbuds, Slot("b").Output);
        Assert.Equal(new AudioFormat(44100, 2), earbuds.StartFormats.Last());
        Assert.Equal(OutputState.Playing, Slot("b").State);
    }

    [Fact]
    public void The_old_source_listed_as_an_output_plays_once_another_device_is_the_source()
    {
        catalog.Add("spdif", Digital.Name);
        StartWith(Out("src", "Headphones (Headphones A)"), Earbuds);
        Assert.True(Slot("src").IsCaptureDevice);

        router.SetCaptureDevice(Digital);

        Assert.False(Slot("src").IsCaptureDevice);
        Assert.Equal(OutputState.Playing, Slot("src").State);
    }

    [Fact]
    public void Changing_the_source_while_stopped_only_remembers_it()
    {
        catalog.Add("spdif", Digital.Name);
        router.Configure(Source, [Earbuds]);

        router.SetCaptureDevice(Digital);

        Assert.Empty(captures.Created);
        Assert.Equal(Digital, router.CaptureDevice);
        router.Start();
        Assert.Equal("spdif", captures.Created.Single().Device.Id);
    }

    [Fact]
    public void A_new_source_that_is_missing_pauses_the_outputs_until_it_connects()
    {
        catalog.Add("spdif", Digital.Name, EndpointState.Unplugged);
        StartWith(Earbuds);

        router.SetCaptureDevice(Digital);
        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.Equal(OutputState.Paused, Slot("b").State);

        catalog.SetState("spdif", EndpointState.Active);
        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal(OutputState.Playing, Slot("b").State);
    }

    [Fact]
    public void The_outputs_pause_before_the_new_source_starts()
    {
        catalog.Add("spdif", Digital.Name);
        StartWith(Earbuds, Speaker);
        var playingAtStart = new List<string>();
        captures.OnStart = () => playingAtStart.AddRange(
            outputs.Created.Where(o => o.State == OutputState.Playing).Select(o => o.DeviceId));

        router.SetCaptureDevice(Digital);

        // Otherwise the new capture could hand its audio to outputs still set up for the old format.
        Assert.Empty(playingAtStart);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Playing, slot.State));
    }

    [Fact]
    public void The_outputs_pause_before_the_capture_restarts_on_a_new_format()
    {
        StartWith(Earbuds, Speaker);
        var playingAtStart = new List<string>();
        captures.OnStart = () => playingAtStart.AddRange(
            outputs.Created.Where(o => o.State == OutputState.Playing).Select(o => o.DeviceId));
        captures.Format = new AudioFormat(44100, 2);

        catalog.RaiseFormatChanged("src");

        Assert.Empty(playingAtStart);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Playing, slot.State));
        Assert.Equal(new AudioFormat(44100, 2), outputs.For("b").StartFormats.Last());
    }

    [Fact]
    public void The_source_endpoint_is_never_a_same_named_output()
    {
        catalog.Add("a2", "Headphones (Headphones A)");
        router.Configure(Source, [Out("a2", "Headphones (Headphones A)")]);
        Assert.Equal("src", router.CaptureEndpoint!.Id);

        // Unplugged, the source is still its own endpoint, not the active twin that is an output.
        catalog.SetState("src", EndpointState.Unplugged);
        Assert.Equal("src", router.CaptureEndpoint!.Id);
        Assert.False(router.CaptureEndpoint.IsActive);
    }

    [Fact]
    public void Measures_the_capture_level_since_the_last_read()
    {
        StartWith(Earbuds);
        captures.Created.Single().Emit([0.1f, -0.7f]);
        captures.Created.Single().Emit([0.2f, 0.3f]);

        Assert.Equal(0.7f, router.TakeCapturePeak());
        Assert.Equal(0f, router.TakeCapturePeak());
    }
}
