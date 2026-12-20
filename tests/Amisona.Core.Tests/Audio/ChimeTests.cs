using Amisona.Core.Audio;

namespace Amisona.Core.Tests.Audio;

public class ChimeTests
{
    private static readonly AudioFormat Mono48 = new(48000, 1);
    private static readonly AudioFormat Stereo48 = new(48000, 2);

    [Fact]
    public void Is_silent_until_triggered()
    {
        var chime = new Chime(Stereo48);
        var samples = new float[Stereo48.SamplesFor(20)];

        chime.MixInto(samples);

        Assert.All(samples, value => Assert.Equal(0f, value));
        Assert.False(chime.IsPlaying);
    }

    [Fact]
    public void Plays_for_about_a_quarter_second_after_a_trigger()
    {
        var chime = new Chime(Stereo48);
        chime.Trigger();
        var first = new float[Stereo48.SamplesFor(100)];
        var rest = new float[Stereo48.SamplesFor(400)];

        chime.MixInto(first);
        chime.MixInto(rest);

        Assert.Contains(first, value => Math.Abs(value) > 0.05f);
        Assert.All(rest[Stereo48.SamplesFor(200)..], value => Assert.Equal(0f, value));
        Assert.False(chime.IsPlaying);
    }

    [Fact]
    public void Leaves_the_audio_unchanged_until_triggered()
    {
        var chime = new Chime(Stereo48);
        var samples = Enumerable.Repeat(0.5f, Stereo48.SamplesFor(400)).ToArray();

        chime.MixInto(samples);

        Assert.All(samples, value => Assert.Equal(0.5f, value));
    }

    [Fact]
    public void Adds_to_the_existing_audio()
    {
        var chime = new Chime(Stereo48);
        chime.Trigger();
        var samples = Enumerable.Repeat(0.5f, Stereo48.SamplesFor(100)).ToArray();

        chime.MixInto(samples);

        // Amplitude 0.3 on top of 0.5.
        Assert.Contains(samples, value => Math.Abs(value - 0.5f) > 0.05f);
        Assert.All(samples, value => Assert.InRange(value, 0.19f, 0.81f));
    }

    [Fact]
    public void Plays_both_notes_then_stops_at_240_ms()
    {
        var chime = new Chime(Mono48);
        chime.Trigger();
        var samples = new float[Mono48.SamplesFor(400)];

        chime.MixInto(samples);

        int Crossings(int fromMs, int toMs)
        {
            var count = 0;
            for (var i = Mono48.SamplesFor(fromMs) + 1; i < Mono48.SamplesFor(toMs); i++)
            {
                if (samples[i - 1] < 0 != samples[i] < 0)
                {
                    count++;
                }
            }

            return count;
        }

        // A5 (880 Hz) in 10-110 ms: about 176 crossings. E6 (1318.5 Hz) in 130-230 ms: about 263.
        Assert.InRange(Crossings(10, 110), 165, 185);
        Assert.InRange(Crossings(130, 230), 250, 275);
        Assert.All(samples[Mono48.SamplesFor(245)..], value => Assert.Equal(0f, value));
    }

    [Fact]
    public void A_lead_in_plays_silence_first_and_counts_as_playing()
    {
        var chime = new Chime(Mono48);
        chime.Trigger(TimeSpan.FromMilliseconds(300));
        var leadIn = new float[Mono48.SamplesFor(300)];
        var after = new float[Mono48.SamplesFor(100)];

        chime.MixInto(leadIn);
        Assert.All(leadIn, value => Assert.Equal(0f, value));
        Assert.True(chime.IsPlaying);

        chime.MixInto(after);
        Assert.Contains(after, value => Math.Abs(value) > 0.05f);
    }

    [Fact]
    public void A_very_long_lead_in_is_capped_and_the_chime_still_plays()
    {
        var chime = new Chime(Mono48);
        chime.Trigger(TimeSpan.FromDays(1));
        var heard = false;
        var block = new float[Mono48.SamplesFor(100)];

        // 10 s of lead-in plus the two notes: sound must come within 11 s of rendering.
        for (var elapsedMs = 0; elapsedMs < 11_000 && !heard; elapsedMs += 100)
        {
            Array.Clear(block);
            chime.MixInto(block);
            heard = block.Any(value => Math.Abs(value) > 0.05f);
        }

        Assert.True(heard);
    }

    [Fact]
    public void A_lead_in_split_across_reads_ends_on_time()
    {
        var whole = new Chime(Mono48);
        var split = new Chime(Mono48);
        var expected = new float[Mono48.SamplesFor(700)];
        var actual = new float[Mono48.SamplesFor(700)];
        whole.Trigger(TimeSpan.FromMilliseconds(300));
        split.Trigger(TimeSpan.FromMilliseconds(300));

        whole.MixInto(expected);
        for (var start = 0; start < actual.Length; start += Mono48.SamplesFor(40))
        {
            split.MixInto(actual.AsSpan(start, Math.Min(Mono48.SamplesFor(40), actual.Length - start)));
        }

        Assert.Equal(expected, actual);
        Assert.All(expected[Mono48.SamplesFor(545)..], value => Assert.Equal(0f, value));
        Assert.False(split.IsPlaying);
    }

    [Fact]
    public void A_retrigger_while_playing_is_ignored()
    {
        // A double-click on the test-sound button: restarting the notes mid-chime would tick.
        var once = new Chime(Mono48);
        var twice = new Chime(Mono48);
        var expected = new float[Mono48.SamplesFor(400)];
        var actual = new float[Mono48.SamplesFor(400)];
        var split = Mono48.SamplesFor(50);
        once.Trigger();
        twice.Trigger();

        once.MixInto(expected.AsSpan(0, split));
        twice.MixInto(actual.AsSpan(0, split));
        twice.Trigger();
        once.MixInto(expected.AsSpan(split));
        twice.MixInto(actual.AsSpan(split));

        Assert.Equal(expected, actual);
        Assert.False(twice.IsPlaying);
    }

    [Fact]
    public void Can_be_triggered_again_after_it_ends()
    {
        var chime = new Chime(Mono48);
        chime.Trigger();
        chime.MixInto(new float[Mono48.SamplesFor(400)]);
        chime.Trigger();
        var samples = new float[Mono48.SamplesFor(100)];

        chime.MixInto(samples);

        Assert.Contains(samples, value => Math.Abs(value) > 0.05f);
    }

    [Fact]
    public void Gain_scales_the_chime()
    {
        // The output sets the gain from its volume, so the chime is never louder than the music around it.
        var full = new Chime(Mono48);
        var quiet = new Chime(Mono48) { Gain = 0.25f };
        var expected = new float[Mono48.SamplesFor(300)];
        var actual = new float[Mono48.SamplesFor(300)];
        full.Trigger();
        quiet.Trigger();

        full.MixInto(expected);
        quiet.MixInto(actual);

        Assert.Contains(actual, value => Math.Abs(value) > 0.05f);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i] * 0.25f, actual[i], 1e-6f);
        }
    }

    [Fact]
    public void A_gain_of_zero_is_silent_and_still_ends()
    {
        var chime = new Chime(Stereo48) { Gain = 0f };
        chime.Trigger();
        var samples = Enumerable.Repeat(0.5f, Stereo48.SamplesFor(300)).ToArray();

        chime.MixInto(samples);

        Assert.All(samples, value => Assert.Equal(0.5f, value));
        Assert.False(chime.IsPlaying);
    }

    [Fact]
    public void The_gain_defaults_to_full()
    {
        Assert.Equal(1f, new Chime(Mono48).Gain);
    }

    [Fact]
    public void IsPlaying_holds_from_the_trigger_until_the_chime_ends()
    {
        var chime = new Chime(Mono48);
        chime.Trigger();
        Assert.True(chime.IsPlaying);

        chime.MixInto(new float[Mono48.SamplesFor(100)]);
        Assert.True(chime.IsPlaying);

        chime.MixInto(new float[Mono48.SamplesFor(200)]);
        Assert.False(chime.IsPlaying);
    }
}
