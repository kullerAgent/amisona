using Amisona.Core.Audio;
using Amisona.Core.Engine;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Amisona.Core.Windows;

/// <summary>
/// One output device (spec 6.4): an OutputPipeline played through a shared-mode, polling WasapiOut.
/// Polling because event-driven playback froze silently on an LE Audio endpoint in the spike.
/// </summary>
public sealed class WasapiOutputChannel : IAudioOutput
{
    public const int LatencyMilliseconds = 40;

    /// <summary>How long closing a player may hold up its caller before the player is left to finish on its own.</summary>
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(1);

    private readonly Func<MMDevice> openDevice;
    private readonly object gate = new();
    private volatile OutputPipeline? pipeline;
    private volatile OutputState state = OutputState.Stopped;
    private WasapiOut? player;
    private Chime? chime;
    private int volume = 100;
    private int delay;

    /// <param name="openDevice">Fetches the endpoint again; called on the engine thread at every start.</param>
    public WasapiOutputChannel(string deviceId, Func<MMDevice> openDevice)
    {
        DeviceId = deviceId;
        this.openDevice = openDevice;
    }

    public string DeviceId { get; }

    public OutputState State => state;

    public PipelineStats? Stats => pipeline?.Stats;

    public event Action<string, bool>? Faulted;

    public OutputFailure? Start(AudioFormat sourceFormat)
    {
        Close();
        WasapiOut? newPlayer = null;
        try
        {
            // Fetched again every time: after a reconnect or a format change, the old device object and mix format are stale.
            var device = openDevice();
            var (mixFormat, playerFormat) = ReadMixFormat(device);
            // Volume and delay go in at construction: queued changes would ramp and crossfade over the first audible 20 ms.
            var newPipeline = new OutputPipeline(sourceFormat, mixFormat, volumePercent: volume, delayMilliseconds: delay);
            var newChime = new Chime(mixFormat) { Gain = VolumeRamp.GainFor(volume) };
            newPlayer = new WasapiOut(device, AudioClientShareMode.Shared, false, LatencyMilliseconds);
            newPlayer.PlaybackStopped += OnPlaybackStopped;
            newPlayer.Init(new FloatWaveProvider(new PipelineSampleProvider(newPipeline, newChime, mixFormat), playerFormat));
            lock (gate)
            {
                pipeline = newPipeline;
                chime = newChime;
                player = newPlayer;
                state = OutputState.Playing;
            }

            // From here Close() owns the player: the catch below must not dispose it a second time.
            var started = newPlayer;
            newPlayer = null;
            started.Play();
            return null;
        }
        catch (Exception ex)
        {
            Close();
            DisposeQuietly(newPlayer);
            state = OutputState.Error;

            // Returned rather than raised through Faulted, so the Router acts on it before anything is shown (see
            // IAudioOutput.Start). The failed player is no longer the current one, so a PlaybackStopped from it is
            // ignored as stale.
            return new OutputFailure(AudioErrors.Describe(ex), AudioErrors.IsDeviceLost(ex), AudioErrors.IsDeviceInUse(ex));
        }
    }

    public void Stop() => CloseWith(OutputState.Stopped);

    public void Pause() => CloseWith(OutputState.Paused);

    public void MarkWaiting() => CloseWith(OutputState.Waiting);

    public void MarkError(string reason) => CloseWith(OutputState.Error);

    public void Write(ReadOnlySpan<float> samples)
    {
        if (state == OutputState.Playing)
        {
            pipeline?.Write(samples);
        }
    }

    /// <summary>Sets the music's volume and the test sound's, which follows it on the same curve.</summary>
    public void SetVolume(int percent)
    {
        volume = Math.Clamp(percent, 0, 100);
        pipeline?.SetVolume(volume);
        lock (gate)
        {
            if (chime is not null)
            {
                chime.Gain = VolumeRamp.GainFor(volume);
            }
        }
    }

    public void SetDelay(int milliseconds)
    {
        delay = Math.Clamp(milliseconds, 0, 500);
        pipeline?.SetDelay(delay);
    }

    public bool PlayTestSound()
    {
        lock (gate)
        {
            if (state == OutputState.Playing && chime is not null)
            {
                chime.Trigger();
                return true;
            }
        }

        WasapiOut? tester = null;
        try
        {
            // Not playing: open the device just for the chime and close it again.
            var device = openDevice();
            var (mixFormat, playerFormat) = ReadMixFormat(device);
            var standalone = StandaloneChime(mixFormat, VolumeRamp.GainFor(volume));
            tester = new WasapiOut(device, AudioClientShareMode.Shared, false, LatencyMilliseconds);
            tester.Init(new FloatWaveProvider(new PipelineSampleProvider(null, standalone, mixFormat), playerFormat));
            tester.Play();
            var playing = tester;

            // Closed once the chime has been read out and has had time to leave the device's buffer. A fixed wait
            // cut its end with a click: Bluetooth and LE Audio devices take up to ~360 ms to start pulling audio.
            // The deadline closes it anyway if the device never pulls; it allows for the lead-in too.
            _ = Task.Run(async () =>
            {
                var deadline = Environment.TickCount64 + 3000 + (long)StandaloneLeadIn.TotalMilliseconds;
                while (standalone.IsPlaying && Environment.TickCount64 < deadline)
                {
                    await Task.Delay(50);
                }

                await Task.Delay(2 * LatencyMilliseconds + 200);
                DisposeQuietly(playing);
            });
            return true;
        }
        catch (Exception)
        {
            DisposeQuietly(tester);
            return false;
        }
    }

    /// <summary>
    /// The silence before the chime on a device opened just for it (addendum 4.2): a Bluetooth speaker that isn't
    /// streaming takes a moment to wake, and a chime that starts at once was lost in Plan 3's check.
    /// </summary>
    internal static readonly TimeSpan StandaloneLeadIn = TimeSpan.FromSeconds(1);

    /// <summary>The chime for a device opened just for it: already triggered, after <see cref="StandaloneLeadIn"/>.</summary>
    internal static Chime StandaloneChime(AudioFormat format, float gain)
    {
        var chime = new Chime(format) { Gain = gain };
        chime.Trigger(StandaloneLeadIn);
        return chime;
    }

    public void Dispose() => Close();

    private void CloseWith(OutputState newState)
    {
        Close();
        state = newState;
    }

    private void Close()
    {
        WasapiOut? old;
        lock (gate)
        {
            old = player;
            player = null;
            pipeline = null;
            chime = null;
        }

        DisposeQuietly(old);
    }

    /// <summary>
    /// The player's format: the device's own mix format, channel mask included, so Windows accepts the stream on 5.1
    /// and HDMI outputs too. (A stereo source still repeats left and right across all their channels: see
    /// ChannelMapper.) A mix format that isn't 32-bit float (not expected in shared mode) falls back to plain float.
    /// </summary>
    internal static WaveFormat PlayerFormat(WaveFormat mixFormat)
    {
        var standard = mixFormat.AsStandardWaveFormat();
        return standard.Encoding == WaveFormatEncoding.IeeeFloat && standard.BitsPerSample == 32 && mixFormat.BlockAlign == 4 * mixFormat.Channels
            ? mixFormat
            : WaveFormat.CreateIeeeFloatWaveFormat(mixFormat.SampleRate, mixFormat.Channels);
    }

    /// <summary>
    /// Stops and disposes a player on a worker thread, waiting at most <see cref="StopTimeout"/>: WasapiOut.Stop has
    /// no timeout, and a driver call that hangs on a dying Bluetooth link must not freeze the engine thread. A lost
    /// device can also fail to stop cleanly; the player is being discarded either way.
    /// </summary>
    private static void DisposeQuietly(WasapiOut? player)
    {
        if (player is null)
        {
            return;
        }

        Bounded.Run(
            () =>
            {
                try
                {
                    player.Stop();
                    player.Dispose();
                }
                catch (Exception)
                {
                    // Nothing more to release.
                }
            },
            StopTimeout);
    }

    private static (AudioFormat Format, WaveFormat PlayerFormat) ReadMixFormat(MMDevice device)
    {
        // Every AudioClient access activates a new client, so dispose it after reading.
        using var audioClient = device.AudioClient;
        var mixFormat = audioClient.MixFormat;
        return (new AudioFormat(mixFormat.SampleRate, mixFormat.Channels), PlayerFormat(mixFormat));
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        lock (gate)
        {
            if (!ReferenceEquals(sender, player))
            {
                return; // stopped by Close(), or an older player
            }

            // Marked before reporting, so the Router can tell this fault from one a restart already replaced.
            state = OutputState.Error;
        }

        var exception = e.Exception;
        Faulted?.Invoke(
            exception is null ? "Playback stopped unexpectedly." : AudioErrors.Describe(exception),
            exception is not null && AudioErrors.IsDeviceLost(exception));
    }

    /// <summary>Feeds WasapiOut from the pipeline (or silence) with the chime mixed on top.</summary>
    private sealed class PipelineSampleProvider(OutputPipeline? pipeline, Chime chime, AudioFormat format) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(format.SampleRate, format.Channels);

        public int Read(float[] buffer, int offset, int count)
        {
            var samples = buffer.AsSpan(offset, count);
            if (pipeline is null)
            {
                samples.Clear();
            }
            else
            {
                pipeline.Read(samples);
            }

            chime.MixInto(samples);
            return count;
        }
    }
}
