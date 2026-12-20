using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Settings;

namespace Amisona.Core.Tests.Engine;

public class RouterTests
{
    private static readonly AudioFormat Stereo48 = new(48000, 2);
    private static readonly SavedDevice Source = new("src", "Headphones (Headphones A)");

    private readonly FakeCatalog catalog = new();
    private readonly FakeCaptureFactory captures = new(Stereo48);
    private readonly FakeOutputFactory outputs = new();
    private readonly ImmediateDispatcher dispatcher = new();
    private readonly Router router;

    public RouterTests()
    {
        router = new Router(catalog, captures, outputs, dispatcher);
        catalog.Add("src", "Headphones (Headphones A)");
    }

    private static OutputSettings Out(string id, string name, int volume = 100, int delay = 0) => new(id, name, volume, delay);

    private void StartWith(params OutputSettings[] settings)
    {
        router.Configure(Source, settings);
        router.Start();
    }

    private OutputSlot Slot(string name) => router.Outputs.Single(s => s.Settings.Name == name);

    private OutputKey KeyOf(string deviceId) => router.Outputs.Single(s => s.Settings.Id == deviceId).Key;

    private void StartWithEarbudsAndSpeaker()
    {
        catalog.Add("b", "Headphones (My Earbuds)");
        catalog.Add("c", "Speakers (Speaker C)");
        StartWith(Out("b", "Headphones (My Earbuds)"), Out("c", "Speakers (Speaker C)"));
    }

    [Fact]
    public void Plays_every_output_with_the_capture_format()
    {
        StartWithEarbudsAndSpeaker();

        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Playing, slot.State));
        Assert.Equal(Stereo48, outputs.For("b").StartFormats.Single());
    }

    [Fact]
    public void Sends_captured_audio_only_to_playing_outputs()
    {
        StartWithEarbudsAndSpeaker();
        catalog.SetState("c", EndpointState.Unplugged);

        captures.Created.Single().Emit(new float[96]);

        Assert.Equal(96, outputs.For("b").SamplesWritten);
        Assert.Equal(0, outputs.For("c").SamplesWritten);
    }

    [Fact]
    public void Skips_an_output_that_is_the_capture_device()
    {
        StartWith(Out("src", "Headphones (Headphones A)"));

        Assert.True(Slot("Headphones (Headphones A)").IsCaptureDevice);
        Assert.Equal(OutputState.Stopped, Slot("Headphones (Headphones A)").State);
        Assert.Empty(outputs.Created);
    }

    [Fact]
    public void An_output_that_disconnects_and_returns_resumes()
    {
        StartWithEarbudsAndSpeaker();

        catalog.SetState("b", EndpointState.Unplugged);
        Assert.Equal(OutputState.Waiting, Slot("Headphones (My Earbuds)").State);

        catalog.SetState("b", EndpointState.Active);
        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
        Assert.Equal(2, outputs.For("b").StartFormats.Count);
        Assert.Single(outputs.Created, o => o.DeviceId == "b");
    }

    [Fact]
    public void Rebinds_to_a_new_endpoint_with_the_same_name_keeping_volume_and_delay()
    {
        catalog.Add("b-classic", "Headphones (My Earbuds)");
        StartWith(Out("b-classic", "Headphones (My Earbuds)", volume: 70, delay: 40));
        var old = outputs.For("b-classic");

        catalog.SetState("b-classic", EndpointState.Unplugged);
        catalog.AddAndActivate("b-le", "Headphones (2- My Earbuds)");

        var slot = router.Outputs.Single();
        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("b-le", slot.Output!.DeviceId);
        Assert.Equal("b-le", slot.Settings.Id);
        Assert.Equal(70, outputs.For("b-le").Volume);
        Assert.Equal(40, outputs.For("b-le").Delay);
        Assert.True(old.Disposed);
    }

    [Fact]
    public void Waiting_wins_when_the_output_and_the_capture_device_are_both_missing()
    {
        StartWithEarbudsAndSpeaker();

        catalog.SetState("src", EndpointState.Unplugged);
        Assert.Equal(OutputState.Paused, Slot("Headphones (My Earbuds)").State);

        catalog.SetState("b", EndpointState.Unplugged);
        Assert.Equal(OutputState.Waiting, Slot("Headphones (My Earbuds)").State);
        Assert.Equal(OutputState.Paused, Slot("Speakers (Speaker C)").State);
    }

    [Fact]
    public void Pauses_everything_while_the_capture_device_is_away()
    {
        StartWithEarbudsAndSpeaker();

        catalog.SetState("src", EndpointState.Unplugged);
        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Paused, slot.State));
        Assert.True(captures.Created[0].Disposed);

        catalog.SetState("src", EndpointState.Active);
        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal(2, captures.Created.Count);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Playing, slot.State));
    }

    [Fact]
    public void Retries_the_capture_two_seconds_after_a_fault()
    {
        StartWithEarbudsAndSpeaker();

        captures.Created[0].Fail("capture stopped");
        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Paused, slot.State));
        Assert.Equal(TimeSpan.FromSeconds(2), dispatcher.Scheduled.Single().Delay);

        dispatcher.RunScheduled();
        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Playing, slot.State));
    }

    [Fact]
    public void Shows_the_running_capture_losses_and_zero_without_a_capture()
    {
        Assert.Equal(0, router.CaptureLosses);
        StartWithEarbudsAndSpeaker();

        captures.Created[0].Losses = 3;
        Assert.Equal(3, router.CaptureLosses);

        catalog.SetState("src", EndpointState.Unplugged);
        Assert.Equal(0, router.CaptureLosses);
    }

    [Fact]
    public void Shows_the_running_capture_resumes_and_priority_and_nothing_without_a_capture()
    {
        Assert.Equal(0, router.CaptureResumes);
        Assert.False(router.CaptureProAudioPriority);
        StartWithEarbudsAndSpeaker();

        captures.Created[0].Resumes = 2;
        captures.Created[0].ProAudioPriority = true;
        Assert.Equal(2, router.CaptureResumes);
        Assert.True(router.CaptureProAudioPriority);

        catalog.SetState("src", EndpointState.Unplugged);
        Assert.Equal(0, router.CaptureResumes);
        Assert.False(router.CaptureProAudioPriority);
    }

    [Fact]
    public void Capture_retries_do_not_pile_up()
    {
        captures.Fails = true;
        StartWithEarbudsAndSpeaker();
        catalog.AddAndActivate("x", "Speakers (Something else)");
        catalog.AddAndActivate("y", "Speakers (Another one)");

        Assert.Single(dispatcher.Scheduled);

        captures.Fails = false;
        dispatcher.RunScheduled();
        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
    }

    [Fact]
    public void Never_opens_the_capture_device_as_an_output_even_while_the_capture_fails()
    {
        // Playing into the device being captured would feed its own sound back.
        captures.Fails = true;
        catalog.Add("b", "Headphones (My Earbuds)");
        StartWith(Out("src", "Headphones (Headphones A)"), Out("b", "Headphones (My Earbuds)"));
        Assert.True(Slot("Headphones (Headphones A)").IsCaptureDevice);

        captures.Fails = false;
        dispatcher.RunScheduled();

        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
        Assert.DoesNotContain(outputs.Created, o => o.DeviceId == "src");
    }

    [Fact]
    public void Device_lost_fault_then_unplugged_event_gives_one_waiting_transition()
    {
        StartWithEarbudsAndSpeaker();
        var output = outputs.For("b");

        output.Fail("device invalidated", deviceLost: true);
        catalog.SetState("b", EndpointState.Unplugged);
        Assert.Equal(1, output.WaitingCalls);

        catalog.SetState("b", EndpointState.Active);
        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
        Assert.Equal(2, output.StartFormats.Count);
    }

    [Fact]
    public void Unplugged_event_then_device_lost_fault_gives_one_waiting_transition()
    {
        StartWithEarbudsAndSpeaker();
        var output = outputs.For("b");

        catalog.SetState("b", EndpointState.Unplugged);
        output.Fail("device invalidated", deviceLost: true);
        Assert.Equal(1, output.WaitingCalls);

        catalog.SetState("b", EndpointState.Active);
        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
    }

    [Fact]
    public void A_device_lost_fault_while_the_device_stays_active_retries_after_two_seconds()
    {
        StartWithEarbudsAndSpeaker();
        var output = outputs.For("b");

        output.Fail("device invalidated", deviceLost: true);
        output.Fail("device invalidated", deviceLost: true);

        Assert.Equal(OutputState.Waiting, Slot("Headphones (My Earbuds)").State);
        Assert.Equal(TimeSpan.FromSeconds(2), Assert.Single(dispatcher.Scheduled).Delay);

        dispatcher.RunScheduled();

        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
        Assert.Equal(2, output.StartFormats.Count);

        // All that's left is the check that resets the wait once the start has kept playing for ten seconds.
        Assert.Equal(TimeSpan.FromSeconds(10), Assert.Single(dispatcher.Scheduled).Delay);
    }

    [Fact]
    public void A_device_lost_fault_from_a_device_that_left_has_no_timed_retry()
    {
        StartWithEarbudsAndSpeaker();

        catalog.SetState("b", EndpointState.Unplugged);
        outputs.For("b").Fail("device invalidated", deviceLost: true);

        Assert.Empty(dispatcher.Scheduled);
    }

    [Fact]
    public void A_capture_that_fails_to_stop_is_still_released()
    {
        StartWithEarbudsAndSpeaker();
        captures.Created[0].StopThrows = true;

        catalog.SetState("src", EndpointState.Unplugged);

        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.True(captures.Created[0].Disposed);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Paused, slot.State));

        catalog.SetState("src", EndpointState.Active);
        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        captures.Created[1].StopThrows = true;

        router.Stop();

        Assert.Equal(CaptureStatus.Stopped, router.CaptureStatus);
        Assert.True(captures.Created[1].Disposed);
        Assert.All(outputs.Created, output => Assert.True(output.Disposed));
    }

    [Fact]
    public void One_failing_output_does_not_starve_the_others()
    {
        StartWithEarbudsAndSpeaker();
        outputs.For("b").WriteThrows = true;

        captures.Created.Single().Emit(new float[96]);

        Assert.Equal(96, outputs.For("c").SamplesWritten);
    }

    [Fact]
    public void An_output_whose_writes_fail_goes_to_error_and_stops_receiving_audio()
    {
        StartWithEarbudsAndSpeaker();
        var earbuds = outputs.For("b");
        var capture = captures.Created.Single();
        earbuds.WriteThrows = true;

        // The output itself still says Playing, so this is not a stale fault: it is reported anyway.
        capture.Emit(new float[96]);

        var slot = Slot("Headphones (My Earbuds)");
        Assert.Equal(OutputState.Error, slot.State);
        Assert.Equal("write failed", slot.Error);
        Assert.Equal(OutputState.Error, earbuds.State);

        capture.Emit(new float[96]);
        Assert.Equal(1, earbuds.WriteCalls);
        Assert.Equal(192, outputs.For("c").SamplesWritten);

        // Like any error, it is retried on the next device event.
        earbuds.WriteThrows = false;
        catalog.AddAndActivate("x", "Speakers (Something else)");
        capture.Emit(new float[96]);

        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Null(slot.Error);
        Assert.Equal(96, earbuds.SamplesWritten);
    }

    [Fact]
    public void An_output_error_stays_while_the_capture_device_is_away()
    {
        StartWithEarbudsAndSpeaker();
        outputs.For("b").Fail("device busy", deviceLost: false);

        catalog.SetState("src", EndpointState.Unplugged);
        catalog.AddAndActivate("x", "Speakers (Something else)");

        Assert.Equal(OutputState.Error, Slot("Headphones (My Earbuds)").State);
        Assert.Equal("device busy", Slot("Headphones (My Earbuds)").Error);
        Assert.Equal(OutputState.Paused, Slot("Speakers (Speaker C)").State);

        // Retried when the capture device returns.
        catalog.SetState("src", EndpointState.Active);

        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
        Assert.Null(Slot("Headphones (My Earbuds)").Error);
    }

    [Fact]
    public void An_output_saved_on_an_inactive_capture_endpoint_is_still_the_capture_device()
    {
        catalog.SetState("src", EndpointState.Unplugged);
        catalog.Add("b", "Headphones (My Earbuds)");

        StartWith(Out("src", "Headphones (Headphones A)"), Out("b", "Headphones (My Earbuds)"));

        var slot = Slot("Headphones (Headphones A)");
        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.True(slot.IsCaptureDevice);
        Assert.Equal(OutputState.Stopped, slot.State);
        Assert.Empty(slot.Candidates);

        catalog.SetState("src", EndpointState.Active);

        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.True(slot.IsCaptureDevice);
        Assert.Equal(OutputState.Stopped, slot.State);
        Assert.DoesNotContain(outputs.Created, output => output.DeviceId == "src");
    }

    [Fact]
    public void A_fault_from_an_already_replaced_player_is_ignored()
    {
        StartWithEarbudsAndSpeaker();

        outputs.For("b").RaiseStaleFault("device invalidated");

        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
        Assert.Equal(0, outputs.For("b").WaitingCalls);
    }

    [Fact]
    public void Other_faults_become_errors_and_retry_on_the_next_device_event()
    {
        StartWithEarbudsAndSpeaker();

        outputs.For("b").Fail("device busy", deviceLost: false);
        Assert.Equal(OutputState.Error, Slot("Headphones (My Earbuds)").State);
        Assert.Equal("device busy", Slot("Headphones (My Earbuds)").Error);

        catalog.AddAndActivate("x", "Speakers (Something else)");
        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
        Assert.Null(Slot("Headphones (My Earbuds)").Error);
    }

    [Fact]
    public void Capture_format_change_restarts_every_output_with_the_new_format()
    {
        StartWithEarbudsAndSpeaker();
        captures.Format = new AudioFormat(44100, 2);

        catalog.RaiseFormatChanged("src");

        Assert.Equal(2, captures.Created.Count);
        Assert.Equal(44100, outputs.For("b").StartFormats.Last().SampleRate);
        Assert.Equal(44100, outputs.For("c").StartFormats.Last().SampleRate);
    }

    [Fact]
    public void Output_format_change_restarts_only_that_output()
    {
        StartWithEarbudsAndSpeaker();

        catalog.RaiseFormatChanged("b");

        Assert.Equal(1, outputs.For("b").StopCalls);
        Assert.Equal(2, outputs.For("b").StartFormats.Count);
        Assert.Equal(0, outputs.For("c").StopCalls);
    }

    [Fact]
    public void A_lost_stream_resumes_when_the_device_renegotiates_its_format()
    {
        // Spike Q5: LE Audio earbuds change format ~5 s after connecting. The stream fails as "device lost",
        // but the device stays Active, so only the format event follows.
        StartWithEarbudsAndSpeaker();
        outputs.For("b").Fail("device invalidated", deviceLost: true);
        Assert.Equal(OutputState.Waiting, Slot("Headphones (My Earbuds)").State);

        catalog.RaiseFormatChanged("b");

        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
        Assert.Equal(1, outputs.For("b").WaitingCalls);
    }

    [Fact]
    public void An_ambiguous_name_match_waits_and_offers_candidates()
    {
        catalog.Add("x1", "Headphones (My Earbuds)");
        catalog.Add("x2", "Headphones (2- My Earbuds)");

        StartWith(Out("gone", "Headphones (My Earbuds)"));

        Assert.Equal(OutputState.Waiting, Slot("Headphones (My Earbuds)").State);
        Assert.Equal(2, Slot("Headphones (My Earbuds)").Candidates.Count);
    }

    [Fact]
    public void Two_outputs_with_the_same_name_never_share_an_endpoint()
    {
        // Two identical speakers: only the second is connected, and the first must not take it over by name.
        catalog.Add("c1", "Speakers (Speaker C)", EndpointState.Unplugged);
        catalog.Add("c2", "Speakers (Speaker C)");

        StartWith(Out("c1", "Speakers (Speaker C)"), Out("c2", "Speakers (Speaker C)"));

        Assert.Equal(OutputState.Waiting, router.Outputs[0].State);
        Assert.Equal("c1", router.Outputs[0].Settings.Id);
        Assert.Equal(OutputState.Playing, router.Outputs[1].State);
        Assert.Equal("c2", router.Outputs[1].Settings.Id);
        Assert.Equal("c2", Assert.Single(outputs.Created).DeviceId);
    }

    /// <summary>Two identical headphones: "h1" is the sound source and "h2" (named with Windows' counter) an output.</summary>
    private void StartWithTwinHeadphones(
        EndpointState outputState = EndpointState.Active,
        EndpointState sourceState = EndpointState.Active)
    {
        catalog.Add("h1", "Headphones (Headphones B)", sourceState);
        catalog.Add("h2", "Headphones (2- Headphones B)", outputState);
        router.Configure(new SavedDevice("h1", "Headphones (Headphones B)"), [Out("h2", "Headphones (2- Headphones B)")]);
        router.Start();
    }

    [Fact]
    public void The_capture_never_rebinds_by_name_onto_an_output_endpoint()
    {
        StartWithTwinHeadphones();
        Assert.Equal(OutputState.Playing, router.Outputs[0].State);

        // The source headphones switch off: fault first, then the Unplugged event (spec 6.5: either order).
        captures.Created[0].Fail("device invalidated");
        catalog.SetState("h1", EndpointState.Unplugged);
        dispatcher.RunScheduled();

        Assert.DoesNotContain(captures.Created, capture => capture.Device.Id == "h2");
        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.Equal("h1", router.CaptureDevice!.Id);
    }

    [Fact]
    public void An_output_never_plays_into_the_device_being_captured()
    {
        StartWithTwinHeadphones();

        captures.Created[0].Fail("device invalidated");
        catalog.SetState("h1", EndpointState.Unplugged);
        dispatcher.RunScheduled();

        var slot = router.Outputs[0];
        Assert.False(slot.State == OutputState.Playing && slot.Output!.DeviceId == captures.Created.Last().Device.Id);
        Assert.Equal(OutputState.Paused, slot.State);

        catalog.SetState("h1", EndpointState.Active);
        Assert.Equal("h1", captures.Created.Last().Device.Id);
        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("h2", slot.Output!.DeviceId);
    }

    [Fact]
    public void An_output_that_only_matches_the_capture_device_by_name_waits_for_its_own_endpoint()
    {
        StartWithTwinHeadphones(outputState: EndpointState.Unplugged);
        var slot = router.Outputs[0];
        Assert.False(slot.IsCaptureDevice);
        Assert.Equal(OutputState.Waiting, slot.State);
        Assert.Equal("h2", slot.Settings.Id);

        catalog.SetState("h2", EndpointState.Active);

        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("h2", slot.Output!.DeviceId);
    }

    [Fact]
    public void An_output_on_the_source_stays_the_capture_device_while_the_source_switches_endpoints()
    {
        // The source has two endpoints (classic and LE Audio) and is also configured as an output by ID.
        // Both endpoints are the same headphones, so neither may ever become an output.
        catalog.Add("src-le", "Headphones (2- Headphones A)", EndpointState.Unplugged);
        catalog.Add("b", "Headphones (My Earbuds)");
        StartWith(Out("src", "Headphones (Headphones A)"), Out("b", "Headphones (My Earbuds)"));
        var slot = Slot("Headphones (Headphones A)");
        Assert.True(slot.IsCaptureDevice);

        catalog.SetState("src", EndpointState.Unplugged);
        catalog.SetState("src-le", EndpointState.Active);

        Assert.Equal("src-le", router.CaptureDevice!.Id);
        Assert.True(slot.IsCaptureDevice);
        Assert.Equal(OutputState.Stopped, slot.State);

        // Switching back, the classic endpoint returns while the LE one is still active.
        catalog.SetState("src", EndpointState.Active);

        Assert.True(slot.IsCaptureDevice);
        Assert.Null(slot.Output);
        Assert.Equal("src", slot.Settings.Id);

        catalog.SetState("src-le", EndpointState.Unplugged);

        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal("src", router.CaptureDevice!.Id);
        Assert.True(slot.IsCaptureDevice);
        Assert.DoesNotContain(outputs.Created, output => output.DeviceId is "src" or "src-le");
        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void The_source_listed_as_an_output_switches_endpoints_and_back_in_any_event_order(bool leFirst, bool classicFirst)
    {
        catalog.Add("src-le", "Headphones (2- Headphones A)", EndpointState.Unplugged);
        catalog.Add("b", "Headphones (My Earbuds)");
        StartWith(Out("src", "Headphones (Headphones A)"), Out("b", "Headphones (My Earbuds)"));
        var slot = Slot("Headphones (Headphones A)");

        Switch(from: "src", to: "src-le", newFirst: leFirst);
        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal("src-le", router.CaptureDevice!.Id);

        Switch(from: "src-le", to: "src", newFirst: classicFirst);
        dispatcher.RunScheduled();

        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal("src", router.CaptureDevice!.Id);
        Assert.True(slot.IsCaptureDevice);
        Assert.Equal(OutputState.Stopped, slot.State);
        Assert.DoesNotContain(outputs.Created, output => output.DeviceId is "src" or "src-le");
        Assert.Equal(OutputState.Playing, Slot("Headphones (My Earbuds)").State);
    }

    /// <summary>A device changes connection type: one endpoint leaves and another becomes active, in either order.</summary>
    private void Switch(string from, string to, bool newFirst)
    {
        if (newFirst)
        {
            catalog.SetState(to, EndpointState.Active);
            catalog.SetState(from, EndpointState.Unplugged);
        }
        else
        {
            catalog.SetState(from, EndpointState.Unplugged);
            catalog.SetState(to, EndpointState.Active);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_capture_follows_its_own_connection_type_switch_in_either_event_order(bool newFirst)
    {
        // No other entry has the source's name, so a name match can only be the source itself.
        catalog.Add("src-le", "Headphones (2- Headphones A)", EndpointState.Unplugged);
        StartWithEarbudsAndSpeaker();

        Switch(from: "src", to: "src-le", newFirst);

        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal("src-le", router.CaptureDevice!.Id);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Playing, slot.State));

        Switch(from: "src-le", to: "src", newFirst);

        Assert.Equal("src", router.CaptureDevice!.Id);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Playing, slot.State));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_output_follows_its_own_connection_type_switch_in_either_event_order(bool newFirst)
    {
        catalog.Add("b-le", "Headphones (2- My Earbuds)", EndpointState.Unplugged);
        StartWithEarbudsAndSpeaker();
        var slot = Slot("Headphones (My Earbuds)");

        Switch(from: "b", to: "b-le", newFirst);

        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("b-le", slot.Output!.DeviceId);

        Switch(from: "b-le", to: "b", newFirst);

        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("b", slot.Output!.DeviceId);
        Assert.Equal(OutputState.Playing, Slot("Speakers (Speaker C)").State);
    }

    [Fact]
    public void A_switched_off_twin_never_takes_the_sources_new_endpoint()
    {
        // The source's twin output is off while the source switches connection type, new endpoint first. The new
        // endpoint's name fits both, so nobody can tell whose it is: the output waits and offers it, and the
        // capture waits for its own endpoint rather than guess.
        StartWithTwinHeadphones(outputState: EndpointState.Unplugged);
        var slot = router.Outputs[0];

        catalog.AddAndActivate("h1-le", "Headphones (3- Headphones B)");

        Assert.Equal(OutputState.Waiting, slot.State);
        Assert.Equal("h2", slot.Settings.Id);
        Assert.Equal(new[] { "h1-le" }, slot.Candidates.Select(device => device.Id));

        catalog.SetState("h1", EndpointState.Unplugged);
        dispatcher.RunScheduled();

        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.Equal("h1", router.CaptureDevice!.Id);
        Assert.Equal(OutputState.Waiting, slot.State);
        Assert.Equal(new[] { "h1-le" }, slot.Candidates.Select(device => device.Id));

        // The twin is switched on later: it plays on its own endpoint, and the roles never swap.
        catalog.SetState("h2", EndpointState.Active);

        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.Equal(OutputState.Paused, slot.State);
        Assert.Equal("h2", slot.Output!.DeviceId);
        Assert.Single(captures.Created);
        Assert.DoesNotContain(outputs.Created, output => output.DeviceId == "h1-le");
    }

    [Fact]
    public void A_missing_capture_never_takes_its_twins_new_endpoint()
    {
        // The source is off; its twin output switches connection type, new endpoint first.
        StartWithTwinHeadphones(sourceState: EndpointState.Unplugged);
        var slot = router.Outputs[0];
        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);

        catalog.AddAndActivate("h2-le", "Headphones (3- Headphones B)");
        Assert.Empty(captures.Created);

        catalog.SetState("h2", EndpointState.Unplugged);

        Assert.Equal(OutputState.Waiting, slot.State);
        Assert.Equal("h2", slot.Settings.Id);
        Assert.Equal(new[] { "h2-le" }, slot.Candidates.Select(device => device.Id));

        catalog.SetState("h1", EndpointState.Active);

        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal("h1", Assert.Single(captures.Created).Device.Id);
        Assert.Equal(OutputState.Waiting, slot.State);
        Assert.Equal(new[] { "h2-le" }, slot.Candidates.Select(device => device.Id));
        Assert.DoesNotContain(outputs.Created, output => output.DeviceId == "h2-le");
    }

    [Fact]
    public void A_switched_off_twin_output_never_takes_the_other_twins_new_endpoint()
    {
        // Two identical headphones as outputs; the one that is on switches connection type, new endpoint first.
        catalog.Add("h2", "Headphones (Headphones B)");
        catalog.Add("h3", "Headphones (2- Headphones B)", EndpointState.Unplugged);
        StartWith(
            Out("h2", "Headphones (Headphones B)", volume: 30, delay: 10),
            Out("h3", "Headphones (2- Headphones B)", volume: 90, delay: 80));

        catalog.AddAndActivate("h2-le", "Headphones (3- Headphones B)");
        catalog.SetState("h2", EndpointState.Unplugged);

        var (first, second) = (router.Outputs[0], router.Outputs[1]);
        Assert.Equal(("h2", 30, 10), (first.Settings.Id, first.Settings.Volume, first.Settings.DelayMs));
        Assert.Equal(("h3", 90, 80), (second.Settings.Id, second.Settings.Volume, second.Settings.DelayMs));
        Assert.All(router.Outputs, slot =>
        {
            Assert.Equal(OutputState.Waiting, slot.State);
            Assert.Equal(new[] { "h2-le" }, slot.Candidates.Select(device => device.Id));
        });
        Assert.DoesNotContain(outputs.Created, output => output.DeviceId == "h2-le");
    }

    [Fact]
    public void A_twin_output_still_returns_on_its_own_endpoint()
    {
        catalog.Add("h2", "Headphones (Headphones B)");
        catalog.Add("h3", "Headphones (2- Headphones B)");
        StartWith(Out("h2", "Headphones (Headphones B)"), Out("h3", "Headphones (2- Headphones B)"));

        catalog.SetState("h2", EndpointState.Unplugged);
        catalog.SetState("h2", EndpointState.Active);

        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Playing, slot.State));
        Assert.Equal(new[] { "h2", "h3" }, router.Outputs.Select(slot => slot.Output!.DeviceId));
    }

    [Fact]
    public void An_output_never_takes_another_outputs_endpoint_after_disconnecting()
    {
        catalog.Add("c1", "Speakers (Speaker C)");
        catalog.Add("c2", "Speakers (2- Speaker C)");
        StartWith(Out("c1", "Speakers (Speaker C)"), Out("c2", "Speakers (2- Speaker C)"));

        catalog.SetState("c1", EndpointState.Unplugged);
        catalog.AddAndActivate("x", "Speakers (Something else)");
        Assert.Equal(OutputState.Waiting, router.Outputs[0].State);

        catalog.SetState("c1", EndpointState.Active);

        Assert.Equal("c1", router.Outputs[0].Settings.Id);
        Assert.Equal(OutputState.Playing, router.Outputs[0].State);
        Assert.Equal("c2", router.Outputs[1].Output!.DeviceId);
    }

    [Fact]
    public void Moves_to_an_alternate_endpoint_that_became_active_before_the_old_one_left()
    {
        // The earbuds switch connection type and the new endpoint's activation arrives before the old one's unplug.
        catalog.Add("b-classic", "Headphones (My Earbuds)");
        StartWith(Out("b-classic", "Headphones (My Earbuds)"));

        catalog.AddAndActivate("b-le", "Headphones (2- My Earbuds)");
        catalog.SetState("b-classic", EndpointState.Unplugged);

        var slot = router.Outputs.Single();
        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("b-le", slot.Output!.DeviceId);
        Assert.Equal("b-le", slot.Settings.Id);
    }

    [Fact]
    public void Ambiguous_candidates_stay_current_and_the_last_one_left_is_picked()
    {
        catalog.Add("x1", "Headphones (My Earbuds)");
        catalog.Add("x2", "Headphones (2- My Earbuds)");
        catalog.Add("x3", "Headphones (3- My Earbuds)");
        StartWith(Out("gone", "Headphones (My Earbuds)"));
        var slot = Slot("Headphones (My Earbuds)");
        Assert.Equal(3, slot.Candidates.Count);

        catalog.SetState("x3", EndpointState.Unplugged);
        Assert.Equal(OutputState.Waiting, slot.State);
        Assert.Equal(new[] { "x1", "x2" }, slot.Candidates.Select(device => device.Id));

        catalog.SetState("x2", EndpointState.Unplugged);
        Assert.Equal(OutputState.Playing, slot.State);
        Assert.Equal("x1", slot.Output!.DeviceId);
        Assert.Empty(slot.Candidates);
    }

    [Fact]
    public void An_output_in_error_waits_when_its_device_leaves()
    {
        catalog.Add("b", "Headphones (My Earbuds)");
        outputs.Fails = true;
        StartWith(Out("b", "Headphones (My Earbuds)"));
        Assert.Equal(OutputState.Error, Slot("Headphones (My Earbuds)").State);

        catalog.SetState("b", EndpointState.Unplugged);

        Assert.Equal(OutputState.Waiting, Slot("Headphones (My Earbuds)").State);
        Assert.Null(Slot("Headphones (My Earbuds)").Error);
    }

    [Fact]
    public void The_capture_moves_to_an_active_endpoint_with_the_same_name_when_its_device_leaves()
    {
        StartWithEarbudsAndSpeaker();
        catalog.AddAndActivate("src-le", "Headphones (2- Headphones A)");

        catalog.SetState("src", EndpointState.Unplugged);

        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal("src-le", router.CaptureDevice!.Id);
        Assert.Equal("src-le", captures.Created.Last().Device.Id);
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Playing, slot.State));
    }

    [Fact]
    public void The_capture_error_clears_when_its_device_goes_away()
    {
        StartWithEarbudsAndSpeaker();
        captures.Created[0].Fail("device invalidated");
        Assert.Equal("device invalidated", router.CaptureError);

        catalog.SetState("src", EndpointState.Unplugged);

        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.Null(router.CaptureError);
    }

    [Fact]
    public void Test_sound_needs_a_connected_device()
    {
        catalog.Add("b", "Headphones (My Earbuds)", EndpointState.Unplugged);
        StartWith(Out("b", "Headphones (My Earbuds)"));

        Assert.Equal(TestSoundResult.NotConnected, router.PlayTestSound(KeyOf("b")));
    }

    [Fact]
    public void Test_sound_works_while_stopped_by_opening_the_device()
    {
        catalog.Add("b", "Headphones (My Earbuds)");
        router.Configure(Source, [Out("b", "Headphones (My Earbuds)")]);

        Assert.Equal(TestSoundResult.Played, router.PlayTestSound(KeyOf("b")));
        Assert.Equal(1, outputs.For("b").TestSounds);
        Assert.True(outputs.For("b").Disposed);
        Assert.Null(Slot("Headphones (My Earbuds)").Output);
    }

    [Fact]
    public void Test_sound_while_stopped_finds_the_device_again_each_time()
    {
        catalog.Add("b-classic", "Headphones (My Earbuds)");
        router.Configure(null, [Out("b-classic", "Headphones (My Earbuds)")]);
        router.PlayTestSound(KeyOf("b-classic"));

        catalog.SetState("b-classic", EndpointState.Unplugged);
        catalog.AddAndActivate("b-le", "Headphones (2- My Earbuds)");

        Assert.Equal(TestSoundResult.Played, router.PlayTestSound(KeyOf("b-classic")));
        Assert.Equal("b-le", outputs.Created.Last().DeviceId);
        Assert.Equal(1, outputs.For("b-le").TestSounds);
    }

    [Fact]
    public void Test_sound_is_not_played_on_the_capture_device()
    {
        StartWith(Out("src", "Headphones (Headphones A)"));

        Assert.Equal(TestSoundResult.NotConnected, router.PlayTestSound(KeyOf("src")));
        Assert.Empty(outputs.Created);
    }

    [Fact]
    public void Test_sound_while_stopped_is_not_played_on_the_capture_device()
    {
        router.Configure(Source, [Out("src", "Headphones (Headphones A)")]);

        Assert.Equal(TestSoundResult.NotConnected, router.PlayTestSound(KeyOf("src")));
        Assert.Empty(outputs.Created);
    }

    [Fact]
    public void Test_sound_reports_a_failure()
    {
        StartWithEarbudsAndSpeaker();
        outputs.For("b").TestSoundSucceeds = false;

        Assert.Equal(TestSoundResult.Failed, router.PlayTestSound(KeyOf("b")));
    }

    [Fact]
    public void Test_sound_reports_a_device_that_cannot_be_opened()
    {
        catalog.Add("b", "Headphones (My Earbuds)");
        router.Configure(Source, [Out("b", "Headphones (My Earbuds)")]);
        outputs.Fails = true;

        Assert.Equal(TestSoundResult.Failed, router.PlayTestSound(KeyOf("b")));
    }

    [Fact]
    public void Test_sound_plays_on_a_playing_paused_or_failed_output()
    {
        StartWithEarbudsAndSpeaker();
        Assert.Equal(TestSoundResult.Played, router.PlayTestSound(KeyOf("b")));

        catalog.SetState("src", EndpointState.Unplugged);
        Assert.Equal(OutputState.Paused, Slot("Headphones (My Earbuds)").State);
        Assert.Equal(TestSoundResult.Played, router.PlayTestSound(KeyOf("b")));

        outputs.For("c").Fail("device busy", deviceLost: false);
        Assert.Equal(OutputState.Error, Slot("Speakers (Speaker C)").State);
        Assert.Equal(TestSoundResult.Played, router.PlayTestSound(KeyOf("c")));

        Assert.Equal(2, outputs.For("b").TestSounds);
        Assert.Equal(1, outputs.For("c").TestSounds);
    }

    [Fact]
    public void Stop_releases_outputs_and_capture()
    {
        StartWithEarbudsAndSpeaker();

        router.Stop();

        Assert.Equal(CaptureStatus.Stopped, router.CaptureStatus);
        Assert.True(captures.Created[0].Disposed);
        Assert.All(outputs.Created, output => Assert.True(output.Disposed));
        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Stopped, slot.State));
    }

    [Fact]
    public void Changed_is_raised_after_every_change()
    {
        StartWithEarbudsAndSpeaker();
        var changes = 0;
        router.Changed += () => changes++;

        catalog.SetState("b", EndpointState.Unplugged);
        Assert.Equal(1, changes);

        router.SetVolume(KeyOf("c"), 50);
        Assert.Equal(2, changes);

        captures.Created[0].Fail("capture stopped");
        Assert.Equal(3, changes);

        router.Stop();
        Assert.Equal(4, changes);
    }

    [Fact]
    public void Dispose_unsubscribes_from_the_catalog()
    {
        StartWithEarbudsAndSpeaker();
        Assert.True(catalog.HasDeviceSubscribers);

        router.Dispose();

        Assert.False(catalog.HasDeviceSubscribers);
        catalog.AddAndActivate("x", "Speakers (Something else)");
        Assert.Single(captures.Created);
    }

    [Fact]
    public void Faults_after_stop_are_ignored()
    {
        StartWithEarbudsAndSpeaker();
        var earbuds = outputs.For("b");
        var speaker = outputs.For("c");
        var capture = captures.Created[0];
        router.Stop();

        earbuds.Fail("device invalidated", deviceLost: true);
        speaker.Fail("device busy", deviceLost: false);
        capture.Fail("capture stopped");

        Assert.All(router.Outputs, slot => Assert.Equal(OutputState.Stopped, slot.State));
        Assert.All(router.Outputs, slot => Assert.Null(slot.Error));
        Assert.Equal(0, earbuds.WaitingCalls);
        Assert.Equal(CaptureStatus.Stopped, router.CaptureStatus);
        Assert.Null(router.CaptureError);
        Assert.Empty(dispatcher.Scheduled);
    }

    [Fact]
    public void A_capture_retry_that_fails_again_schedules_another_after_a_longer_wait()
    {
        captures.Fails = true;
        StartWithEarbudsAndSpeaker();
        Assert.Single(dispatcher.Scheduled);

        dispatcher.RunScheduled();

        Assert.Equal(CaptureStatus.Missing, router.CaptureStatus);
        Assert.Equal("device busy", router.CaptureError);
        Assert.Equal(TimeSpan.FromSeconds(4), Assert.Single(dispatcher.Scheduled).Delay);

        captures.Fails = false;
        dispatcher.RunScheduled();

        Assert.Equal(CaptureStatus.Running, router.CaptureStatus);
        Assert.Equal(TimeSpan.FromSeconds(10), Assert.Single(dispatcher.Scheduled).Delay);
    }

    [Fact]
    public void A_rebound_output_receives_captured_audio()
    {
        catalog.Add("b-classic", "Headphones (My Earbuds)");
        StartWith(Out("b-classic", "Headphones (My Earbuds)"));
        catalog.SetState("b-classic", EndpointState.Unplugged);
        catalog.AddAndActivate("b-le", "Headphones (2- My Earbuds)");

        captures.Created.Single().Emit(new float[96]);

        Assert.Equal(96, outputs.For("b-le").SamplesWritten);
        Assert.Equal(0, outputs.For("b-classic").SamplesWritten);
    }

    [Fact]
    public void An_output_whose_start_fails_goes_to_error_and_gets_no_audio()
    {
        outputs.StartFault = ("device busy", false);
        catalog.Add("b", "Headphones (My Earbuds)");

        StartWith(Out("b", "Headphones (My Earbuds)"));

        Assert.Equal(OutputState.Error, Slot("Headphones (My Earbuds)").State);
        Assert.Equal("device busy", Slot("Headphones (My Earbuds)").Error);
        captures.Created.Single().Emit(new float[96]);
        Assert.Equal(0, outputs.For("b").SamplesWritten);
    }

    [Fact]
    public void Volume_and_delay_reach_the_output_and_the_settings()
    {
        StartWithEarbudsAndSpeaker();

        router.SetVolume(KeyOf("b"), 55);
        router.SetDelay(KeyOf("b"), 120);

        Assert.Equal(55, outputs.For("b").Volume);
        Assert.Equal(120, outputs.For("b").Delay);
        Assert.Equal(55, Slot("Headphones (My Earbuds)").Settings.Volume);
        Assert.Equal(120, Slot("Headphones (My Earbuds)").Settings.DelayMs);
    }
}
