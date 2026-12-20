using NAudio.CoreAudioApi;

namespace Amisona.Core.Windows;

/// <summary>
/// The three calls the capture loop makes on WASAPI's capture client: a seam, so <see cref="PacketDrain"/> can be
/// tested without a device.
/// </summary>
internal interface ICapturePackets
{
    /// <summary>The frames in the next waiting packet; 0 when none is waiting.</summary>
    int NextPacketSize();

    /// <summary>Locks the next packet; its data stays valid until <see cref="ReleaseBuffer"/>.</summary>
    (IntPtr Data, int Frames, AudioClientBufferFlags Flags) GetBuffer();

    void ReleaseBuffer(int frames);
}

/// <summary>The real capture client.</summary>
internal sealed class WasapiCapturePackets(AudioCaptureClient client) : ICapturePackets
{
    public int NextPacketSize() => client.GetNextPacketSize();

    public (IntPtr Data, int Frames, AudioClientBufferFlags Flags) GetBuffer()
    {
        var data = client.GetBuffer(out var frames, out var flags);
        return (data, frames, flags);
    }

    public void ReleaseBuffer(int frames) => client.ReleaseBuffer(frames);
}
