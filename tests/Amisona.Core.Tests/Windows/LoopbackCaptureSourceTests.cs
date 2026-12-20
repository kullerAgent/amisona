using Amisona.Core.Audio;
using Amisona.Core.Windows;
using NAudio.Wave;

namespace Amisona.Core.Tests.Windows;

/// <summary>Only what runs without a device: opening a real capture needs Windows audio.</summary>
public sealed class LoopbackCaptureSourceTests
{
    [Fact]
    public void Takes_a_32_bit_float_mix_format()
    {
        var format = LoopbackCaptureSource.FormatOf(WaveFormat.CreateIeeeFloatWaveFormat(48000, 2));

        Assert.Equal(new AudioFormat(48000, 2), format);
    }

    [Fact]
    public void Takes_the_extensible_form_of_a_float_mix_format()
    {
        var format = LoopbackCaptureSource.FormatOf(new WaveFormatExtensible(44100, 32, 2));

        Assert.Equal(new AudioFormat(44100, 2), format);
    }

    [Fact]
    public void Refuses_a_16_bit_mix_format()
    {
        Assert.Throws<NotSupportedException>(() => LoopbackCaptureSource.FormatOf(new WaveFormat(48000, 16, 2)));
    }

    [Fact]
    public void Refuses_a_float_format_whose_frames_are_not_4_bytes_per_channel()
    {
        // The packet copy counts 4 bytes per sample; any other block align would copy the wrong amount.
        var padded = WaveFormat.CreateCustomFormat(WaveFormatEncoding.IeeeFloat, 48000, 2, 48000 * 12, 12, 32);

        Assert.Throws<NotSupportedException>(() => LoopbackCaptureSource.FormatOf(padded));
    }
}
