using NAudio.Wave;

namespace Amisona.Core.Windows;

/// <summary>
/// Hands float samples to WasapiOut as bytes in any 32-bit float format, WAVEFORMATEXTENSIBLE included. NAudio's
/// SampleToWaveProvider only accepts the plain float format, which has no channel mask.
/// </summary>
internal sealed class FloatWaveProvider(ISampleProvider source, WaveFormat format) : IWaveProvider
{
    private float[] samples = [];

    public WaveFormat WaveFormat { get; } = format;

    public int Read(byte[] buffer, int offset, int count)
    {
        var wanted = count / sizeof(float);
        if (samples.Length < wanted)
        {
            samples = new float[wanted];
        }

        var read = source.Read(samples, 0, wanted);
        Buffer.BlockCopy(samples, 0, buffer, offset, read * sizeof(float));
        return read * sizeof(float);
    }
}
