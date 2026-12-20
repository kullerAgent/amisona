using Amisona.Core.Audio;
using Amisona.Core.Windows;
using NAudio.Wave;

namespace Amisona.Core.Tests.Windows;

public class WasapiOutputChannelTests
{
    [Fact]
    public void A_float_mix_format_is_played_as_it_is_channel_mask_included()
    {
        var surround = new WaveFormatExtensible(48000, 32, 6);

        Assert.Same(surround, WasapiOutputChannel.PlayerFormat(surround));
    }

    [Fact]
    public void Any_other_mix_format_falls_back_to_plain_float()
    {
        var player = WasapiOutputChannel.PlayerFormat(new WaveFormat(44100, 16, 2));

        Assert.Equal(WaveFormatEncoding.IeeeFloat, player.Encoding);
        Assert.Equal(44100, player.SampleRate);
        Assert.Equal(2, player.Channels);
    }

    [Fact]
    public void The_wave_provider_hands_over_samples_as_bytes_in_the_given_format()
    {
        var format = new WaveFormatExtensible(48000, 32, 2);
        var provider = new FloatWaveProvider(new FixedSamples([0.5f, -0.25f, 1f, 0f], format), format);
        var bytes = new byte[16];

        Assert.Equal(16, provider.Read(bytes, 0, 16));
        Assert.Same(format, provider.WaveFormat);
        Assert.Equal(0.5f, BitConverter.ToSingle(bytes, 0));
        Assert.Equal(-0.25f, BitConverter.ToSingle(bytes, 4));
        Assert.Equal(1f, BitConverter.ToSingle(bytes, 8));
    }

    [Fact]
    public void The_chime_for_a_device_opened_just_for_it_waits_a_second()
    {
        // Addendum 4.2: a Bluetooth speaker that isn't streaming needs a moment to wake, so the notes come after 1 s.
        var format = new AudioFormat(48000, 2);
        var chime = WasapiOutputChannel.StandaloneChime(format, gain: 1f);
        var firstSecond = new float[format.SamplesFor(1000)];
        var next = new float[format.SamplesFor(100)];

        chime.MixInto(firstSecond);
        chime.MixInto(next);

        Assert.All(firstSecond, value => Assert.Equal(0f, value));
        Assert.Contains(next, value => Math.Abs(value) > 0.05f);
    }

    [Fact]
    public void A_call_that_finishes_in_time_reports_it()
    {
        var ran = false;

        Assert.True(Bounded.Run(() => ran = true, TimeSpan.FromSeconds(5)));
        Assert.True(ran);
    }

    [Fact]
    public void A_call_that_hangs_is_left_behind_after_the_timeout()
    {
        // Not disposed: on a busy machine the call may only start waiting after the test has ended.
        var release = new ManualResetEventSlim();

        var finished = Bounded.Run(() => release.Wait(TimeSpan.FromSeconds(10)), TimeSpan.FromMilliseconds(50));

        Assert.False(finished);
        release.Set();
    }

    private sealed class FixedSamples(float[] samples, WaveFormat format) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = format;

        public int Read(float[] buffer, int offset, int count)
        {
            var copied = Math.Min(count, samples.Length);
            Array.Copy(samples, 0, buffer, offset, copied);
            return copied;
        }
    }
}
