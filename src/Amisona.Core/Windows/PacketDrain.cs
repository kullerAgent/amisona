using System.Runtime.InteropServices;
using Amisona.Core.Audio;
using Amisona.Core.Engine;
using NAudio.CoreAudioApi;

namespace Amisona.Core.Windows;

/// <summary>
/// One poll of the capture loop (spec 6.3): takes every packet waiting in WASAPI's buffer, publishes it as float
/// samples, counts the packets Windows flags as a data discontinuity, and fills silence while nothing arrives.
/// <para>
/// A flagged packet is a loss only if audio was flowing at the previous poll, i.e. that poll came at most
/// <see cref="LoopbackCaptureSource.SilenceAfterMilliseconds"/> after a packet. A hardware device delivers nothing
/// while nothing plays, and Windows flags the packet that starts the flow again (and the very first one); that is a
/// resume, not a loss. A stall of the capture thread leaves the previous poll inside the flow, so an overflow during
/// it still counts as a loss.
/// </para>
/// <para>
/// Silence: once no packet has arrived for more than <see cref="LoopbackCaptureSource.SilenceAfterMilliseconds"/>,
/// each poll publishes silence up to the present, so the outputs don't stay starved (one may still run dry once
/// before the first fill; see <see cref="Audio.PipelineStats.Dropouts"/>). It comes from the poll itself, after the
/// packets: a capture thread that was held up delivers the audio WASAPI kept for it first, and makes up nothing.
/// </para>
/// <see cref="Drain"/> runs on the capture thread only; the counters are safe to read on any thread.
/// </summary>
internal sealed class PacketDrain(
    ICapturePackets packets,
    AudioFormat format,
    int bufferFrames,
    Func<long> elapsedMilliseconds,
    Func<bool> stopping,
    SamplesHandler publish)
{
    /// <summary>The most silence one poll publishes; after a long stall (debugger, sleep) the outputs keep 1 s anyway.</summary>
    internal const int MaxSilenceMilliseconds = 200;

    /// <summary>Reused for every packet. Sized from WASAPI's buffer, which no packet should exceed.</summary>
    private float[] buffer = new float[bufferFrames * format.Channels];

    /// <summary>Zeros, never written to. Sized for the most one poll publishes, so the capture thread never allocates it.</summary>
    private readonly float[] silence = new float[format.SamplesFor(MaxSilenceMilliseconds)];

    private long lastPollMs;
    private long lastPacketMs = long.MinValue / 2; // nothing has flowed yet

    /// <summary>Audio, captured or filled, has been published up to this time.</summary>
    private long publishedUntilMs;
    private int losses;
    private int resumes;

    /// <summary>Flagged packets while audio was flowing: each is one gap of unknown length.</summary>
    public int Losses => Volatile.Read(ref losses);

    /// <summary>Flagged packets that started the flow again after silence, the first packet included.</summary>
    public int Resumes => Volatile.Read(ref resumes);

    /// <summary>
    /// Publishes every waiting packet, in order, then any silence that is due. Stops early once <c>stopping</c> is
    /// true, or at a packet of zero frames (left for the next poll).
    /// </summary>
    public void Drain()
    {
        var now = elapsedMilliseconds();
        var wasFlowing = lastPollMs - lastPacketMs <= LoopbackCaptureSource.SilenceAfterMilliseconds;
        lastPollMs = now;
        while (!stopping() && packets.NextPacketSize() > 0)
        {
            var (data, frames, flags) = packets.GetBuffer();
            if (frames == 0)
            {
                packets.ReleaseBuffer(0);
                return; // not expected; draining on would spin on it
            }

            var samples = frames * format.Channels;
            if (buffer.Length < samples)
            {
                buffer = new float[samples];
            }

            if ((flags & AudioClientBufferFlags.Silent) != 0)
            {
                Array.Clear(buffer, 0, samples); // the data can be anything: the packet stands for silence
            }
            else
            {
                Marshal.Copy(data, buffer, 0, samples);
            }

            packets.ReleaseBuffer(frames);
            if ((flags & AudioClientBufferFlags.DataDiscontinuity) != 0)
            {
                if (wasFlowing)
                {
                    Interlocked.Increment(ref losses);
                }
                else
                {
                    Interlocked.Increment(ref resumes);
                }
            }

            wasFlowing = true;
            lastPacketMs = now;
            publishedUntilMs = now;
            publish(buffer.AsSpan(0, samples));
        }

        FillSilence(now);
    }

    /// <summary>Before the first packet, the quiet is counted from the start (time 0).</summary>
    private void FillSilence(long now)
    {
        if (stopping() || now - Math.Max(lastPacketMs, 0) <= LoopbackCaptureSource.SilenceAfterMilliseconds || now <= publishedUntilMs)
        {
            return;
        }

        var samples = format.SamplesFor(Math.Min(now - publishedUntilMs, MaxSilenceMilliseconds));
        publishedUntilMs = now;
        publish(silence.AsSpan(0, samples));
    }
}
