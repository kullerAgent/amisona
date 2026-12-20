using NAudio.Dsp;

namespace Amisona.Core.Audio;

public sealed record PipelineOptions
{
    /// <summary>
    /// Audio kept in reserve against capture jitter and drift (spec 6.4). It is the fill before each ~40 ms pull;
    /// Windows' 15.6 ms timer ticks need about 20 ms of headroom on top of the pull, so 60 ms underran in a timer-tick model.
    /// </summary>
    public double MarginMilliseconds { get; init; } = 90;

    /// <summary>How far above the margin the smoothed fill may rise before old audio is dropped.</summary>
    public double OverrunMilliseconds { get; init; } = 100;

    /// <summary>Start-up alignment window, in played audio. Afterwards only the overrun rule trims.</summary>
    public double StartupMilliseconds { get; init; } = 1000;

    /// <summary>During start-up, a backlog this far above the margin is trimmed back to it.</summary>
    public double AlignToleranceMilliseconds { get; init; } = 40;

    public double BufferMilliseconds { get; init; } = 1000;

    public int MaxDelayMilliseconds { get; init; } = 500;
}

/// <summary>Counters are totals since the pipeline was created.</summary>
/// <param name="Underruns">Every time the buffer ran dry, the source going quiet included.</param>
/// <param name="Dropouts">
/// The underruns where sound followed, so audio went missing while the source played. When the music stops, a
/// hardware source sends nothing for 60 ms before the capture fills in silence, and the output can run dry once:
/// silence follows that underrun, so it isn't a dropout. Only the first write after an underrun decides, so two
/// rare cases go the other way: a gap in the source shorter than 60 ms gets no fill and, if music ends it, counts
/// as a dropout; a real dropout that ends on a packet of digital silence inside the music doesn't count.
/// </param>
public readonly record struct PipelineStats(
    int Underruns,
    int Overruns,
    double FillMilliseconds,
    double SmoothedFillMilliseconds,
    double Correction,
    int Dropouts);

/// <summary>
/// One output's audio path (spec 6.4): ring buffer → channel mapping → drift-corrected resampling → delay → volume.
/// <see cref="Write"/> runs on the capture thread; <see cref="Read"/> on the output's player thread.
/// </summary>
public sealed class OutputPipeline
{
    private readonly AudioFormat source;
    private readonly AudioFormat output;
    private readonly PipelineOptions options;
    private readonly RingBuffer ring;
    private readonly DriftController drift;
    private readonly WdlResampler resampler = new();
    private readonly DelayLine delay;
    private readonly VolumeRamp volume;
    private readonly int marginSamples;
    private readonly int alignLimitSamples;
    private readonly long startupFrames;
    private float[] sourceScratch = [];
    private float[] outputScratch = [];
    private long playedFrames;
    private bool priming = true;
    private int underruns;
    private int overruns;
    private int dropouts;

    /// <summary>1 after an underrun until the next write tells whether it was a dropout.</summary>
    private int underrunToSettle;

    /// <param name="volumePercent">
    /// The volume from the very first sample. <see cref="SetVolume"/> only queues a change that ramps from full level
    /// over the first 20 ms of audible audio, which is a pop at low volumes.
    /// </param>
    /// <param name="delayMilliseconds">The delay from the very first sample; <see cref="SetDelay"/> would crossfade from none.</param>
    public OutputPipeline(AudioFormat source, AudioFormat output, PipelineOptions? options = null, int volumePercent = 100, int delayMilliseconds = 0)
    {
        this.source = source;
        this.output = output;
        this.options = options ?? new PipelineOptions();
        ring = new RingBuffer(source.SamplesFor(this.options.BufferMilliseconds));
        marginSamples = source.SamplesFor(this.options.MarginMilliseconds);
        alignLimitSamples = source.SamplesFor(this.options.MarginMilliseconds + this.options.AlignToleranceMilliseconds);
        startupFrames = output.SamplesFor(this.options.StartupMilliseconds) / output.Channels;
        drift = new DriftController(this.options.MarginMilliseconds);
        // WDL's lowpass filters the input when the ratio is above 1 and the output when below. At equal rates the
        // drift correction crosses 1 constantly and the switching clicks; a ±0.5 % change needs no filter anyway.
        resampler.SetMode(true, source.SampleRate == output.SampleRate ? 0 : 2, false);
        resampler.SetFilterParms();
        resampler.SetFeedMode(false);
        resampler.SetRates(source.SampleRate, output.SampleRate);
        delay = new DelayLine(output, this.options.MaxDelayMilliseconds, initialDelayMilliseconds: delayMilliseconds);
        volume = new VolumeRamp(output, volumePercent);
    }

    public PipelineStats Stats => new(
        Volatile.Read(ref underruns),
        Volatile.Read(ref overruns),
        source.MillisecondsFor(ring.Count),
        drift.SmoothedFillMs,
        drift.Correction,
        Volatile.Read(ref dropouts));

    public void SetVolume(int percent) => volume.SetPercent(percent);

    public void SetDelay(int milliseconds) => delay.SetDelay(milliseconds);

    /// <summary>Adds captured audio in the source format (whole frames).</summary>
    /// <exception cref="ArgumentException"><paramref name="samples"/> isn't a whole number of source frames.</exception>
    public void Write(ReadOnlySpan<float> samples)
    {
        // The ring isn't frame-aware: a partial frame would swap the channels of everything after it.
        if (samples.Length % source.Channels != 0)
        {
            throw new ArgumentException("Write whole frames: the sample count must be a multiple of the source channel count.", nameof(samples));
        }

        if (Volatile.Read(ref underrunToSettle) == 1 && Interlocked.Exchange(ref underrunToSettle, 0) == 1 && !IsSilence(samples))
        {
            Interlocked.Increment(ref dropouts);
        }

        // Decided before an oversized write is cut, or a write bigger than the whole ring isn't counted.
        var overflows = ring.Count + samples.Length > ring.Capacity;
        if (samples.Length > ring.Capacity)
        {
            samples = samples[^ring.Capacity..];
        }

        if (overflows)
        {
            ring.TrimTo(ring.Capacity - samples.Length);
            Interlocked.Increment(ref overruns);
        }

        ring.Write(samples);
    }

    /// <summary>Fills <paramref name="destination"/> completely with output-format audio (silence where none is available).</summary>
    public void Read(Span<float> destination)
    {
        var frames = destination.Length / output.Channels;
        if (playedFrames < startupFrames)
        {
            // Start-up alignment: the first read trims any backlog; later reads in the window allow some jitter.
            if (ring.Count > (playedFrames == 0 ? marginSamples : alignLimitSamples))
            {
                ring.TrimTo(marginSamples);
                drift.ResetFill(FillMs());
            }
        }
        else if (drift.SmoothedFillMs > options.MarginMilliseconds + options.OverrunMilliseconds)
        {
            ring.TrimTo(marginSamples);
            Interlocked.Increment(ref overruns);
            drift.ResetFill(FillMs());
        }

        playedFrames += frames;
        if (priming)
        {
            if (ring.Count < marginSamples)
            {
                destination.Clear();
                return;
            }

            priming = false;
        }

        var correction = drift.Update(FillMs(), frames / (double)output.SampleRate);
        resampler.SetRates(source.SampleRate * correction, output.SampleRate);
        var framesNeeded = resampler.ResamplePrepare(frames, output.Channels, out var inBuffer, out var inOffset);
        var sourceSamples = framesNeeded * source.Channels;
        if (sourceScratch.Length < sourceSamples)
        {
            sourceScratch = new float[sourceSamples];
        }

        var framesRead = ring.Read(sourceScratch.AsSpan(0, sourceSamples)) / source.Channels;
        ChannelMapper.Map(
            sourceScratch.AsSpan(0, framesRead * source.Channels),
            source.Channels,
            inBuffer.AsSpan(inOffset, framesRead * output.Channels),
            output.Channels);
        if (framesRead < framesNeeded)
        {
            Interlocked.Increment(ref underruns);
            Volatile.Write(ref underrunToSettle, 1);
            priming = true;
        }

        if (outputScratch.Length < destination.Length)
        {
            outputScratch = new float[destination.Length];
        }

        var produced = resampler.ResampleOut(outputScratch, 0, framesRead, frames, output.Channels);
        outputScratch.AsSpan(0, produced * output.Channels).CopyTo(destination);
        destination[(produced * output.Channels)..].Clear();
        delay.Process(destination);
        volume.Process(destination);
    }

    private double FillMs() => source.MillisecondsFor(ring.Count);

    private static bool IsSilence(ReadOnlySpan<float> samples)
    {
        foreach (var sample in samples)
        {
            if (sample != 0f)
            {
                return false;
            }
        }

        return true;
    }
}
