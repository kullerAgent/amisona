using System.Runtime.InteropServices;
using Amisona.Core.Audio;
using Amisona.Core.Windows;
using NAudio.CoreAudioApi;

namespace Amisona.Core.Tests.Windows;

public sealed class PacketDrainTests : IDisposable
{
    private const int Channels = 2;
    private const AudioClientBufferFlags Flagged = AudioClientBufferFlags.DataDiscontinuity;

    /// <summary>1 kHz, so 1 ms is one frame and silence lengths are easy to read.</summary>
    private static readonly AudioFormat Format = new(1000, Channels);

    private readonly ScriptedPackets packets = new();
    private readonly List<float[]> published = [];
    private readonly PacketDrain drain;
    private long now;
    private bool stopping;

    public PacketDrainTests()
    {
        drain = new PacketDrain(packets, Format, bufferFrames: 16, () => now, () => stopping, samples => published.Add(samples.ToArray()));
    }

    public void Dispose() => packets.Dispose();

    [Fact]
    public void A_continuous_flow_counts_no_losses()
    {
        PollAt(0, Flagged); // Windows flags the very first packet
        for (var t = 10; t <= 500; t += 10)
        {
            PollAt(t, AudioClientBufferFlags.None);
        }

        Assert.Equal(0, drain.Losses);
        Assert.Equal(51, published.Count);
    }

    [Fact]
    public void A_flagged_packet_while_audio_flows_is_a_loss()
    {
        PollAt(0, Flagged);
        PollAt(10, AudioClientBufferFlags.None);
        PollAt(20, Flagged);

        Assert.Equal(1, drain.Losses);
        Assert.Equal(1, drain.Resumes);
    }

    [Fact]
    public void A_flagged_packet_after_more_than_60_ms_of_quiet_is_a_resume()
    {
        PollAt(0, Flagged);
        PollAt(10, AudioClientBufferFlags.None);
        for (var t = 20; t <= 100; t += 10)
        {
            PollAt(t); // nothing playing: no packets at all
        }

        PollAt(110, Flagged);

        Assert.Equal(0, drain.Losses);
        Assert.Equal(2, drain.Resumes);
    }

    [Fact]
    public void A_stall_of_the_capture_thread_is_still_a_loss()
    {
        PollAt(0, Flagged);
        PollAt(10, AudioClientBufferFlags.None);

        // No poll for 250 ms: the previous poll was inside the flow, so the flagged packet is audio that overflowed.
        PollAt(260, Flagged);

        Assert.Equal(1, drain.Losses);
        Assert.Equal(1, drain.Resumes);
    }

    [Fact]
    public void The_first_packet_is_a_resume()
    {
        PollAt(0);
        PollAt(10);
        PollAt(20, Flagged);

        Assert.Equal(0, drain.Losses);
        Assert.Equal(1, drain.Resumes);
    }

    [Fact]
    public void Several_packets_in_one_poll_are_all_published_in_order()
    {
        now = 0;
        packets.Add([1f, 2f, 3f, 4f], Channels, Flagged);
        packets.Add([5f, 6f], Channels, Flagged);

        drain.Drain();

        Assert.Equal(2, published.Count);
        Assert.Equal(new[] { 1f, 2f, 3f, 4f }, published[0]);
        Assert.Equal(new[] { 5f, 6f }, published[1]);
        Assert.Equal(new[] { 2, 1 }, packets.Released);

        // The first packet comes after nothing; the second follows it in the same flow, so a gap lies between them.
        Assert.Equal(1, drain.Resumes);
        Assert.Equal(1, drain.Losses);
    }

    [Fact]
    public void A_silent_packet_is_published_as_zeros_of_its_length()
    {
        packets.Add([1f, 2f, 3f, 4f, 5f, 6f], Channels);
        packets.AddSilent(frames: 2);

        drain.Drain();

        // The second packet reuses the first one's buffer, so zeros prove it was cleared, not copied from its data.
        Assert.Equal(new[] { 1f, 2f, 3f, 4f, 5f, 6f }, published[0]);
        Assert.Equal(new float[4], published[1]);
        Assert.Equal(new[] { 3, 2 }, packets.Released);
    }

    [Fact]
    public void A_packet_bigger_than_the_buffer_is_still_published_whole()
    {
        var big = Enumerable.Range(1, 40).Select(i => (float)i).ToArray(); // 20 frames, the buffer holds 16
        packets.Add(big, Channels);

        drain.Drain();

        Assert.Equal(big, published.Single());
    }

    [Fact]
    public void A_packet_of_zero_frames_ends_the_drain()
    {
        packets.AddEmpty(reportedFrames: 480);
        packets.Add([1f, 2f], Channels);

        drain.Drain();

        Assert.Empty(published);
        Assert.Equal(new[] { 0 }, packets.Released);
        Assert.Equal(1, packets.Waiting); // left for the next poll
    }

    [Fact]
    public void Takes_no_more_packets_once_stopping()
    {
        packets.Add([1f, 2f], Channels);
        packets.Add([3f, 4f], Channels);
        var stoppingDrain = new PacketDrain(packets, Format, bufferFrames: 16, () => now, () => stopping, samples =>
        {
            published.Add(samples.ToArray());
            stopping = true; // Stop called while the first packet was being published
        });

        stoppingDrain.Drain();

        Assert.Single(published);
        Assert.Equal(1, packets.Waiting);
    }

    [Fact]
    public void Counts_nothing_before_the_first_drain()
    {
        Assert.Equal(0, drain.Losses);
        Assert.Equal(0, drain.Resumes);
    }

    [Fact]
    public void Fills_a_gap_of_more_than_60_ms_with_silence_at_the_next_poll()
    {
        PollAt(0, Flagged);
        for (var t = 10; t <= 60; t += 10)
        {
            PollAt(t); // nothing playing; 60 ms isn't more than 60
        }

        Assert.Single(published);
        PollAt(70);

        // From the last packet up to now.
        Assert.Equal(new float[Format.SamplesFor(70)], published[1]);
    }

    [Fact]
    public void Keeps_filling_at_every_poll_while_nothing_plays()
    {
        PollAt(0, Flagged);
        for (var t = 10; t <= 100; t += 10)
        {
            PollAt(t);
        }

        Assert.Equal(new[] { 2, Format.SamplesFor(70), Format.SamplesFor(10), Format.SamplesFor(10), Format.SamplesFor(10) }, published.Select(p => p.Length));
    }

    [Fact]
    public void Audio_that_waited_through_a_stall_is_published_and_nothing_is_made_up()
    {
        PollAt(0, Flagged);

        // No poll for 250 ms, then the audio WASAPI kept is waiting.
        PollAt(250, AudioClientBufferFlags.None);

        Assert.Equal(2, published.Count);
        Assert.All(published, samples => Assert.Contains(samples, value => value != 0f));
    }

    [Fact]
    public void A_long_gap_is_filled_with_at_most_200_ms_at_once()
    {
        PollAt(0, Flagged);
        PollAt(1000);

        Assert.Equal(Format.SamplesFor(200), published[1].Length);
    }

    [Fact]
    public void Silence_before_the_first_packet_counts_from_the_start()
    {
        PollAt(0);
        PollAt(30);
        PollAt(60);
        Assert.Empty(published);

        PollAt(70);

        Assert.Equal(Format.SamplesFor(70), published.Single().Length);
    }

    [Fact]
    public void No_silence_once_stopping()
    {
        stopping = true;
        PollAt(0);
        PollAt(100);

        Assert.Empty(published);
    }

    [Fact]
    public void Music_stopping_is_not_a_dropout_when_the_filled_silence_reaches_an_output()
    {
        // The hardware check's case, end to end: the music stops, the output runs dry before the capture loop's
        // first silence is due, then that silence reaches it, and later the music starts again.
        var pipeline = new OutputPipeline(Format, Format);
        var capture = new PacketDrain(packets, Format, bufferFrames: 16, () => now, () => false, samples => pipeline.Write(samples));
        var tenMs = new float[Format.SamplesFor(10)];
        void Run(long until, bool music)
        {
            for (; now < until; now += 10)
            {
                if (music)
                {
                    packets.Add(Enumerable.Repeat(0.5f, Format.SamplesFor(10)).ToArray(), Channels);
                }

                capture.Drain();
                pipeline.Read(tenMs);
            }
        }

        Run(until: 300, music: true);
        for (var i = 0; i < 20 && pipeline.Stats.Underruns == 0; i++)
        {
            pipeline.Read(tenMs); // the output pulls ahead and runs dry
        }

        Run(until: 600, music: false);
        Run(until: 900, music: true);

        Assert.Equal(1, pipeline.Stats.Underruns);
        Assert.Equal(0, pipeline.Stats.Dropouts);
    }

    /// <summary>One poll at <paramref name="time"/> ms; with flags, one packet of a single frame is waiting.</summary>
    private void PollAt(long time, AudioClientBufferFlags? flags = null)
    {
        now = time;
        if (flags is { } packetFlags)
        {
            packets.Add([0.5f, -0.5f], Channels, packetFlags);
        }

        drain.Drain();
    }

    /// <summary>WASAPI's capture client, scripted: packets wait in order, each with real memory behind it.</summary>
    private sealed class ScriptedPackets : ICapturePackets, IDisposable
    {
        private readonly Queue<(IntPtr Data, int Frames, int ReportedFrames, AudioClientBufferFlags Flags)> waiting = new();
        private readonly List<GCHandle> pins = [];

        public List<int> Released { get; } = [];

        public int Waiting => waiting.Count;

        public void Add(float[] samples, int channels, AudioClientBufferFlags flags = AudioClientBufferFlags.None)
        {
            var pin = GCHandle.Alloc(samples, GCHandleType.Pinned);
            pins.Add(pin);
            var frames = samples.Length / channels;
            waiting.Enqueue((pin.AddrOfPinnedObject(), frames, frames, flags));
        }

        /// <summary>A packet flagged Silent: its data pointer is null, so reading it would crash.</summary>
        public void AddSilent(int frames) => waiting.Enqueue((IntPtr.Zero, frames, frames, AudioClientBufferFlags.Silent));

        /// <summary>A packet the client reports as waiting, but GetBuffer returns no frames for.</summary>
        public void AddEmpty(int reportedFrames) => waiting.Enqueue((IntPtr.Zero, 0, reportedFrames, AudioClientBufferFlags.None));

        public int NextPacketSize() => waiting.TryPeek(out var next) ? next.ReportedFrames : 0;

        public (IntPtr Data, int Frames, AudioClientBufferFlags Flags) GetBuffer()
        {
            var next = waiting.Dequeue();
            return (next.Data, next.Frames, next.Flags);
        }

        public void ReleaseBuffer(int frames) => Released.Add(frames);

        public void Dispose()
        {
            foreach (var pin in pins)
            {
                pin.Free();
            }
        }
    }
}
