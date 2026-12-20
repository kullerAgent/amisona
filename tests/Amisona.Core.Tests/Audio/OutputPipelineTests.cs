using Amisona.Core.Audio;

namespace Amisona.Core.Tests.Audio;

public class OutputPipelineTests
{
    private static readonly AudioFormat Stereo48 = new(48000, 2);

    // The tests follow the default margin, so they keep testing the same thing if it changes.
    private static readonly double Margin = new PipelineOptions().MarginMilliseconds;

    private static float[] Constant(AudioFormat format, double milliseconds, float value) =>
        Enumerable.Repeat(value, format.SamplesFor(milliseconds)).ToArray();

    /// <summary>The same frame (one value per channel) repeated for the given duration.</summary>
    private static float[] Frames(AudioFormat format, double milliseconds, float[] frame)
    {
        var samples = new float[format.SamplesFor(milliseconds)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = frame[i % format.Channels];
        }

        return samples;
    }

    [Theory]
    [InlineData(2, new[] { 0.5f, 0.25f }, new[] { 0.5f, 0.25f })]
    [InlineData(1, new[] { 0.5f }, new[] { 0.5f, 0.5f })]
    [InlineData(6, new[] { 0.5f, 0.25f, 0.9f, 0.9f, 0.9f, 0.9f }, new[] { 0.5f, 0.25f })]
    public void Plays_a_steady_signal(int sourceChannels, float[] sourceFrame, float[] expectedFrame)
    {
        var source = new AudioFormat(48000, sourceChannels);
        var pipeline = new OutputPipeline(source, Stereo48);
        pipeline.Write(Frames(source, Margin + 40, sourceFrame));
        var block = new float[Stereo48.SamplesFor(10)];

        for (var i = 0; i < 20; i++)
        {
            pipeline.Read(block);
            pipeline.Write(Frames(source, 10, sourceFrame));
        }

        for (var i = 0; i < block.Length; i++)
        {
            Assert.Equal(expectedFrame[i % 2], block[i], 2);
        }

        Assert.Equal(0, pipeline.Stats.Underruns);
    }

    [Fact]
    public void First_read_trims_a_start_up_backlog_to_the_margin()
    {
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        pipeline.Write(Constant(Stereo48, 360, 0.5f));

        pipeline.Read(new float[Stereo48.SamplesFor(10)]);

        // Trimmed to the margin, then 10 ms played.
        Assert.InRange(pipeline.Stats.FillMilliseconds, Margin - 15, Margin - 8);
    }

    [Fact]
    public void Trims_a_backlog_that_builds_while_the_device_starts()
    {
        // The player's first read can come before the device consumes anything; audio piles up meanwhile.
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        pipeline.Write(Constant(Stereo48, Margin + 10, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];
        pipeline.Read(block);
        pipeline.Write(Constant(Stereo48, 300, 0.5f));

        pipeline.Read(block);

        Assert.InRange(pipeline.Stats.FillMilliseconds, Margin - 15, Margin - 8);
        Assert.Equal(0, pipeline.Stats.Overruns);
    }

    [Fact]
    public void Stays_silent_until_the_margin_is_buffered()
    {
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        pipeline.Write(Constant(Stereo48, Margin - 30, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];

        pipeline.Read(block);

        Assert.All(block, value => Assert.Equal(0f, value));
        Assert.Equal(Margin - 30, pipeline.Stats.FillMilliseconds, 1);

        pipeline.Write(Constant(Stereo48, 40, 0.5f));
        for (var i = 0; i < 3; i++)
        {
            pipeline.Read(block);
        }

        Assert.Contains(block, value => value > 0.4f);
    }

    [Fact]
    public void Counts_one_underrun_then_re_primes()
    {
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        pipeline.Write(Constant(Stereo48, Margin + 10, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];

        // The first read trims to the margin; the margin lasts Margin / 10 reads, then a few more read an empty ring.
        for (var i = 0; i < (int)(Margin / 10) + 3; i++)
        {
            pipeline.Read(block);
        }

        Assert.Equal(1, pipeline.Stats.Underruns);
        pipeline.Read(block);
        Assert.All(block, value => Assert.Equal(0f, value));
    }

    [Fact]
    public void Resumes_at_full_level_after_an_underrun_and_refill()
    {
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        pipeline.Write(Constant(Stereo48, Margin + 10, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];
        for (var i = 0; i < 100 && pipeline.Stats.Underruns == 0; i++)
        {
            pipeline.Read(block);
        }

        Assert.Equal(1, pipeline.Stats.Underruns);
        pipeline.Write(Constant(Stereo48, Margin + 10, 0.5f));
        for (var i = 0; i < 20; i++)
        {
            pipeline.Read(block);
            pipeline.Write(Constant(Stereo48, 10, 0.5f));
        }

        Assert.All(block, value => Assert.Equal(0.5, value, 2));
        Assert.Equal(1, pipeline.Stats.Underruns);
    }

    [Theory]
    [InlineData(1500)]
    [InlineData(800)]
    public void Drops_the_oldest_audio_when_the_ring_overflows(int firstWriteMilliseconds)
    {
        // 1.5 s of a ramp from 0 to 1 into a 1 s ring, as one oversized write or as two writes.
        // No start-up trim, so the first read plays the ring from its oldest sample.
        var pipeline = new OutputPipeline(Stereo48, Stereo48, new PipelineOptions { StartupMilliseconds = 0 });
        var ramp = new float[Stereo48.SamplesFor(1500)];
        for (var i = 0; i < ramp.Length; i++)
        {
            ramp[i] = i / 2 / (float)(ramp.Length / 2);
        }

        var split = Stereo48.SamplesFor(firstWriteMilliseconds);
        pipeline.Write(ramp.AsSpan(0, split));
        if (split < ramp.Length)
        {
            pipeline.Write(ramp.AsSpan(split));
        }

        Assert.Equal(1, pipeline.Stats.Overruns);
        Assert.InRange(pipeline.Stats.FillMilliseconds, 990, 1000);

        var block = new float[Stereo48.SamplesFor(10)];
        pipeline.Read(block);

        // The newest second was kept: playback starts where the ramp was at 500 ms (1/3), not at 0.
        Assert.All(block, value => Assert.InRange(value, 0.333f, 0.341f));
    }

    [Fact]
    public void Trims_back_to_the_margin_after_a_stall()
    {
        var options = new PipelineOptions();
        var pipeline = new OutputPipeline(Stereo48, Stereo48, options);
        pipeline.Write(Constant(Stereo48, Margin + 10, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];
        for (var i = 0; i < 150; i++)
        {
            // 1.5 s of steady play, past the start-up alignment window.
            pipeline.Read(block);
            pipeline.Write(Constant(Stereo48, 10, 0.5f));
        }

        // The player stalls while capture keeps writing: nearly a full ring piles up, without overflowing it.
        pipeline.Write(Constant(Stereo48, options.BufferMilliseconds - Margin - 50, 0.5f));

        for (var i = 0; i < 100 && pipeline.Stats.Overruns == 0; i++)
        {
            pipeline.Read(block);
            pipeline.Write(Constant(Stereo48, 10, 0.5f));
        }

        Assert.Equal(1, pipeline.Stats.Overruns);
        Assert.InRange(pipeline.Stats.FillMilliseconds, Margin - 20, Margin + 20);
    }

    [Fact]
    public void Converts_44_1_kHz_to_48_kHz()
    {
        var source = new AudioFormat(44100, 2);
        var pipeline = new OutputPipeline(source, Stereo48);
        pipeline.Write(Constant(source, Margin + 40, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];

        for (var i = 0; i < 200; i++)
        {
            pipeline.Read(block);
            pipeline.Write(Constant(source, 10, 0.5f));
        }

        Assert.All(block, value => Assert.Equal(0.5, value, 2));
        Assert.Equal(0, pipeline.Stats.Underruns);
        Assert.InRange(pipeline.Stats.FillMilliseconds, Margin - 20, Margin + 20);
    }

    [Theory]
    [InlineData(48000)]
    [InlineData(44100)]
    public void A_sine_stays_smooth_while_the_correction_moves(int sourceRate)
    {
        // A 1 kHz sine at amplitude 0.5 moves at most 2π·1000/48000·0.5 ≈ 0.065 between output samples.
        // A click from the resampler shows up as a bigger step. Capture and player clocks match here,
        // so the drift correction keeps crossing 1.
        var source = new AudioFormat(sourceRate, 2);
        var pipeline = new OutputPipeline(source, Stereo48);
        var packet = new float[source.SamplesFor(30)];
        var block = new float[Stereo48.SamplesFor(40)];
        var phase = 0.0;
        double producedMs = 0;
        double consumedMs = 0;
        float previous = 0;
        double largestStep = 0;

        for (var t = 0; t < 60_000; t += 10)
        {
            if (t >= producedMs)
            {
                for (var i = 0; i < packet.Length; i += 2)
                {
                    packet[i] = packet[i + 1] = (float)(0.5 * Math.Sin(phase));
                    phase = (phase + 2 * Math.PI * 1000 / sourceRate) % (2 * Math.PI);
                }

                pipeline.Write(packet);
                producedMs += 30;
            }

            if (t >= consumedMs)
            {
                pipeline.Read(block);
                consumedMs += 40;
                for (var i = 0; i < block.Length; i += 2)
                {
                    if (t > 2000)
                    {
                        largestStep = Math.Max(largestStep, Math.Abs(block[i] - previous));
                    }

                    previous = block[i];
                }
            }
        }

        Assert.InRange(largestStep, 0.06, 0.07);
    }

    [Fact]
    public void Zero_volume_silences_the_output()
    {
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        pipeline.SetVolume(0);
        pipeline.Write(Constant(Stereo48, Margin + 40, 0.5f));
        var block = new float[Stereo48.SamplesFor(40)];

        pipeline.Read(block);

        Assert.All(block[Stereo48.SamplesFor(30)..], value => Assert.Equal(0.0, value, 5));
    }

    [Fact]
    public void A_pipeline_created_at_zero_volume_is_silent_from_the_first_sample()
    {
        // Zero_volume_silences_the_output skips the first 30 ms; a queued volume change ramps over them.
        var pipeline = new OutputPipeline(Stereo48, Stereo48, volumePercent: 0);
        pipeline.Write(Constant(Stereo48, Margin + 40, 0.5f));
        var block = new float[Stereo48.SamplesFor(40)];

        pipeline.Read(block);

        Assert.All(block, value => Assert.Equal(0.0, value, 5));
    }

    [Fact]
    public void A_pipeline_created_at_30_percent_never_exceeds_that_level()
    {
        var gain = VolumeRamp.GainFor(30);
        var pipeline = new OutputPipeline(Stereo48, Stereo48, volumePercent: 30);
        pipeline.Write(Constant(Stereo48, Margin + 40, 0.5f));
        var block = new float[Stereo48.SamplesFor(40)];

        pipeline.Read(block);

        // A ramp from full level would play the first ~10 ms above half of the input.
        Assert.InRange(block.Max(), 0f, 0.5f * gain + 1e-4f);
        Assert.Equal(0.5 * gain, block[^1], 4);
    }

    [Fact]
    public void A_pipeline_created_with_a_delay_plays_it_from_the_first_sample()
    {
        const int delayMilliseconds = 100;
        var pipeline = new OutputPipeline(Stereo48, Stereo48, delayMilliseconds: delayMilliseconds);
        pipeline.Write(Constant(Stereo48, Margin + 40, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];
        var played = new List<float>();

        // 300 ms of steady play, topped up as it goes.
        for (var i = 0; i < 30; i++)
        {
            pipeline.Read(block);
            played.AddRange(block);
            pipeline.Write(Constant(Stereo48, 10, 0.5f));
        }

        // The live signal is never heard (a queued delay would crossfade from it), then the signal follows.
        var silent = Stereo48.SamplesFor(delayMilliseconds);
        Assert.All(played.Take(silent), value => Assert.Equal(0f, value));
        Assert.All(played.Skip(silent + Stereo48.SamplesFor(10)), value => Assert.Equal(0.5, value, 2));
        Assert.Equal(0, pipeline.Stats.Underruns);
    }

    [Fact]
    public void Write_rejects_a_partial_frame()
    {
        // The ring isn't frame-aware: a stray sample would swap the channels of everything after it.
        var pipeline = new OutputPipeline(Stereo48, Stereo48);

        Assert.Throws<ArgumentException>(() => pipeline.Write(new float[3]));
        Assert.Equal(0.0, pipeline.Stats.FillMilliseconds);
    }

    [Theory]
    [InlineData(3000)]
    [InlineData(-3000)]
    public void Holds_the_margin_for_an_hour_when_the_output_clock_differs(int partsPerMillion)
    {
        // Capture delivers 30 ms packets on the source clock; the player pulls 40 ms on a clock
        // that runs partsPerMillion faster (+) or slower (−). Spec 9: ±3 000 ppm (the spike saw ~2 500).
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        var packet = Constant(Stereo48, 30, 0.5f);
        var block = new float[Stereo48.SamplesFor(40)];
        var outputClock = 1 + partsPerMillion / 1_000_000.0;
        double producedMs = 0;
        double consumedMs = 0;
        var underrunsAfterStartUp = -1;
        var overrunsAfterStartUp = -1;
        var smoothedFills = new List<double>();

        for (var t = 0; t < 3_600_000; t += 10)
        {
            if (t >= producedMs)
            {
                pipeline.Write(packet);
                producedMs += 30;
            }

            if (t * outputClock >= consumedMs)
            {
                pipeline.Read(block);
                consumedMs += 40;
            }

            if (t == 1000)
            {
                underrunsAfterStartUp = pipeline.Stats.Underruns;
                overrunsAfterStartUp = pipeline.Stats.Overruns;
            }

            if (t > 120_000 && t % 1000 == 0)
            {
                smoothedFills.Add(pipeline.Stats.SmoothedFillMilliseconds);
            }
        }

        // Spec 9: never underruns or trims once started; the fill is judged after two minutes of settling.
        Assert.Equal(underrunsAfterStartUp, pipeline.Stats.Underruns);
        Assert.Equal(overrunsAfterStartUp, pipeline.Stats.Overruns);
        Assert.All(smoothedFills, fill => Assert.InRange(fill, Margin - 10, Margin + 10));
    }

    [Theory]
    [InlineData(3000)]
    [InlineData(0)]
    [InlineData(-3000)]
    public void Keeps_headroom_when_capture_and_player_wake_on_timer_ticks(int partsPerMillion)
    {
        // Windows' default timer ticks every 15.625 ms, and threads wake only on a tick. NAudio's WasapiCapture
        // (30 ms buffer) sleeps 15 ms: it wakes after 1 tick (90 %) or 2. A polled WasapiOut (40 ms) sleeps 20 ms:
        // 2 ticks (97 %) or 3. Each wake writes, or pulls, the audio that accrued since the previous wake; when both
        // wake on the same tick their order is random. The player's clock runs partsPerMillion faster (+) or slower (−).
        const double tickMs = 15.625;
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        var random = new Random(1);
        var framesPerMs = Stereo48.SampleRate / 1000.0;
        var outputClock = 1 + partsPerMillion / 1_000_000.0;
        var captured = new float[Stereo48.SamplesFor(200)];
        var played = new float[Stereo48.SamplesFor(200)];
        double lastCaptureMs = 0;
        double lastPlayMs = 0;
        double captureCarry = 0;
        double playCarry = 0;
        long nextCaptureTick = 0;
        long nextPlayTick = 1;
        var firstPlay = true;
        var underrunsAfterFirstSecond = -1;
        var smallestHeadroomMs = double.MaxValue;

        void Capture(long tick, double now)
        {
            captureCarry += (now - lastCaptureMs) * framesPerMs;
            lastCaptureMs = now;
            var frames = (int)captureCarry;
            captureCarry -= frames;
            if (frames > 0)
            {
                pipeline.Write(captured.AsSpan(0, frames * Stereo48.Channels));
            }

            nextCaptureTick = tick + (random.NextDouble() < 0.9 ? 1 : 2);
        }

        void Play(long tick, double now)
        {
            int frames;
            if (firstPlay)
            {
                // The device's first pull fills its whole 40 ms buffer.
                frames = (int)(40 * framesPerMs);
                firstPlay = false;
            }
            else
            {
                playCarry += (now - lastPlayMs) * framesPerMs * outputClock;
                frames = (int)playCarry;
                playCarry -= frames;
            }

            lastPlayMs = now;
            if (now > 1000)
            {
                // Headroom: what's buffered before the pull, less what the pull asks for.
                smallestHeadroomMs = Math.Min(smallestHeadroomMs, pipeline.Stats.FillMilliseconds - frames / framesPerMs);
            }

            pipeline.Read(played.AsSpan(0, frames * Stereo48.Channels));
            nextPlayTick = tick + (random.NextDouble() < 0.97 ? 2 : 3);
        }

        for (long tick = 0; tick * tickMs < 600_000; tick++)
        {
            var now = tick * tickMs;
            var capture = tick == nextCaptureTick;
            var play = tick == nextPlayTick;
            if (capture && play && random.Next(2) == 0)
            {
                Play(tick, now);
                Capture(tick, now);
            }
            else
            {
                if (capture)
                {
                    Capture(tick, now);
                }

                if (play)
                {
                    Play(tick, now);
                }
            }

            if (now >= 1000 && underrunsAfterFirstSecond < 0)
            {
                underrunsAfterFirstSecond = pipeline.Stats.Underruns;
            }
        }

        Assert.Equal(underrunsAfterFirstSecond, pipeline.Stats.Underruns);
        Assert.True(smallestHeadroomMs >= 10, $"Smallest headroom {smallestHeadroomMs:F1} ms; at least 10 ms is needed.");
    }

    [Fact]
    public void An_underrun_followed_by_silence_is_not_a_dropout()
    {
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        pipeline.Write(Constant(Stereo48, Margin + 10, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];
        for (var i = 0; i < 100 && pipeline.Stats.Underruns == 0; i++)
        {
            pipeline.Read(block);
        }

        // The music stopped: the capture fills in silence.
        pipeline.Write(new float[Stereo48.SamplesFor(70)]);

        Assert.Equal(1, pipeline.Stats.Underruns);
        Assert.Equal(0, pipeline.Stats.Dropouts);
    }

    [Fact]
    public void An_underrun_followed_by_sound_is_a_dropout()
    {
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        pipeline.Write(Constant(Stereo48, Margin + 10, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];
        for (var i = 0; i < 100 && pipeline.Stats.Underruns == 0; i++)
        {
            pipeline.Read(block);
        }

        pipeline.Write(Constant(Stereo48, 10, 0.5f));

        Assert.Equal(1, pipeline.Stats.Dropouts);
    }

    [Fact]
    public void Only_the_first_write_after_an_underrun_decides()
    {
        var pipeline = new OutputPipeline(Stereo48, Stereo48);
        pipeline.Write(Constant(Stereo48, Margin + 10, 0.5f));
        var block = new float[Stereo48.SamplesFor(10)];
        for (var i = 0; i < 100 && pipeline.Stats.Underruns == 0; i++)
        {
            pipeline.Read(block);
        }

        pipeline.Write(new float[Stereo48.SamplesFor(70)]);
        pipeline.Write(Constant(Stereo48, 10, 0.5f)); // the music starts again later

        Assert.Equal(0, pipeline.Stats.Dropouts);
    }
}
