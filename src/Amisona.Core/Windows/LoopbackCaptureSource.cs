using System.Diagnostics;
using System.Runtime.InteropServices;
using Amisona.Core.Audio;
using Amisona.Core.Engine;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Amisona.Core.Windows;

/// <summary>
/// Loopback capture of one playback device (spec 6.3), captured before the device's volume and mute. Its own thread
/// polls a 200 ms WASAPI buffer every ~10 ms in the MMCSS "Pro Audio" class, and counts the losses Windows flags
/// (see <see cref="PacketDrain"/>).
/// NAudio's WasapiCapture isn't used: it sleeps half its buffer, which Windows' 15.6 ms timer stretched past a 30 ms
/// buffer, so audio was lost; and it can throw on its own thread when the device vanishes, ending the process.
/// Hardware devices deliver nothing during silence, so the capture loop itself publishes silence for any gap over
/// 60 ms (see <see cref="PacketDrain"/>).
/// Single use: Start it once, then Stop or Dispose it; the Router creates a new one for every start.
/// </summary>
public sealed class LoopbackCaptureSource : IAudioCapture
{
    /// <summary>
    /// The WASAPI buffer. It only has to outlast the longest wait between two polls (17 ms measured, more under
    /// load); it adds no delay, because every poll takes all the audio that has arrived.
    /// </summary>
    public const int BufferMilliseconds = 200;

    /// <summary>
    /// A gap without packets longer than this is silence: the capture loop fills it, and a flagged packet after it is
    /// a resume, not a loss.
    /// </summary>
    internal const int SilenceAfterMilliseconds = 60;

    /// <summary>How often the capture loop polls; part of the latency the window shows.</summary>
    internal const int PollMilliseconds = 10;
    private static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(2);

    private readonly AudioClient audioClient;
    private readonly WaveFormat mixFormat;
    private readonly Stopwatch clock = new();

    /// <summary>Set once by Start, before the capture thread starts; read on any thread for the counters.</summary>
    private volatile PacketDrain? drain;
    private Thread? thread;

    /// <summary>Set by Stop, or by the capture thread when it fails: nothing is emitted after it.</summary>
    private volatile bool stopping;
    private volatile bool proAudioPriority;
    private int started;
    private int stopCalled;
    private int faultReported;

    /// <summary>
    /// Who still uses the audio client: this object until Stop, plus the capture thread while it runs. See
    /// <see cref="LetGoOfClient"/>.
    /// </summary>
    private int clientUsers = 1;

    public LoopbackCaptureSource(MMDevice device)
    {
        audioClient = device.AudioClient; // a new client on every call
        try
        {
            mixFormat = audioClient.MixFormat;
            Format = FormatOf(mixFormat);
        }
        catch (Exception)
        {
            audioClient.Dispose();
            throw;
        }
    }

    public AudioFormat Format { get; }

    public int Losses => drain?.Losses ?? 0;

    public int Resumes => drain?.Resumes ?? 0;

    public bool ProAudioPriority => proAudioPriority;

    public event SamplesHandler? FramesCaptured;

    public event Action<string>? Faulted;

    public void Start()
    {
        if (Volatile.Read(ref stopCalled) != 0 || Interlocked.Exchange(ref started, 1) != 0)
        {
            throw new InvalidOperationException("A capture is single use: start it once, then stop it.");
        }

        // The buffer duration is a REFERENCE_TIME: 100 ns units, the same as ticks.
        audioClient.Initialize(
            AudioClientShareMode.Shared,
            AudioClientStreamFlags.Loopback,
            BufferMilliseconds * TimeSpan.TicksPerMillisecond,
            0,
            mixFormat,
            Guid.Empty);
        drain = new PacketDrain(
            new WasapiCapturePackets(audioClient.AudioCaptureClient),
            Format,
            audioClient.BufferSize,
            () => clock.ElapsedMilliseconds,
            () => stopping,
            Emit);
        audioClient.Start();

        // Timed from here: opening the audio client is slow on Bluetooth. Timed from before it, the first poll would
        // publish up to 200 ms of made-up silence ahead of the real audio.
        clock.Restart();

        var newThread = new Thread(CaptureLoop) { IsBackground = true, Name = "Amisona capture" };
        Interlocked.Increment(ref clientUsers);
        try
        {
            newThread.Start();
        }
        catch (Exception)
        {
            LetGoOfClient(); // the thread's share: it never ran
            throw;
        }

        thread = newThread;
    }

    /// <summary>Safe to call more than once, and before or without Start.</summary>
    public void Stop()
    {
        if (Interlocked.Exchange(ref stopCalled, 1) != 0)
        {
            return;
        }

        stopping = true; // nothing is published after this, and the capture thread ends at its next poll
        if (thread is { } capturing && capturing != Thread.CurrentThread)
        {
            // Normally back within one poll. A thread stuck in a driver call past the timeout releases the client
            // itself once it returns.
            capturing.Join(JoinTimeout);
        }

        LetGoOfClient();
    }

    public void Dispose() => Stop();

    /// <summary>
    /// The audio format a 32-bit float mix format is captured in. Throws NotSupportedException for any other: the
    /// packet copy counts 4 bytes per sample.
    /// </summary>
    internal static AudioFormat FormatOf(WaveFormat mixFormat)
    {
        // The mix format is usually a WAVEFORMATEXTENSIBLE; its standard form shows the real encoding.
        var standard = mixFormat.AsStandardWaveFormat();
        if (standard.Encoding != WaveFormatEncoding.IeeeFloat || standard.BitsPerSample != 32)
        {
            throw new NotSupportedException($"Expected a 32-bit float mix format, got {standard.Encoding} {standard.BitsPerSample}-bit.");
        }

        if (mixFormat.BlockAlign != 4 * standard.Channels)
        {
            throw new NotSupportedException($"Expected {4 * standard.Channels} bytes per frame for {standard.Channels} float channels, got {mixFormat.BlockAlign}.");
        }

        return new AudioFormat(standard.SampleRate, standard.Channels);
    }

    /// <summary>The capture thread. Nothing may escape it: an exception here would end the process.</summary>
    private void CaptureLoop()
    {
        var proAudio = JoinProAudio();
        proAudioPriority = proAudio != IntPtr.Zero;
        try
        {
            var packets = drain!;
            while (!stopping)
            {
                packets.Drain();
                Thread.Sleep(PollMilliseconds);
            }
        }
        catch (Exception ex)
        {
            // Typically AUDCLNT_E_DEVICE_INVALIDATED (0x88890004): the device vanished or changed format.
            var unexpected = !stopping;
            stopping = true;
            if (unexpected)
            {
                ReportFault(AudioErrors.Describe(ex));
            }
        }
        finally
        {
            LeaveProAudio(proAudio);
            LetGoOfClient();
        }
    }

    /// <summary>Runs on the capture thread only, so each output's ring buffer has a single writer.</summary>
    private void Emit(ReadOnlySpan<float> samples)
    {
        if (!stopping)
        {
            FramesCaptured?.Invoke(samples);
        }
    }

    /// <summary>
    /// Stop and the capture thread each call this once, when they are done with the audio client; the last one stops
    /// and releases it. So a capture thread stuck in a driver call past Stop's timeout never has the client released
    /// under it. Never throws.
    /// </summary>
    private void LetGoOfClient()
    {
        if (Interlocked.Decrement(ref clientUsers) != 0)
        {
            return;
        }

        try
        {
            audioClient.Stop();
        }
        catch (Exception)
        {
            // Its device is often already gone, or it never started.
        }

        try
        {
            audioClient.Dispose();
        }
        catch (Exception)
        {
            // The client is dropped either way.
        }
    }

    /// <summary>Raises <see cref="Faulted"/> once at most; a subscriber that throws is ignored.</summary>
    private void ReportFault(string reason)
    {
        if (Interlocked.Exchange(ref faultReported, 1) != 0)
        {
            return;
        }

        try
        {
            Faulted?.Invoke(reason);
        }
        catch (Exception)
        {
            // A failing subscriber must not end the process.
        }
    }

    /// <summary>Puts the calling thread in the MMCSS "Pro Audio" class; returns IntPtr.Zero if that failed.</summary>
    private static IntPtr JoinProAudio()
    {
        try
        {
            uint taskIndex = 0;
            return AvSetMmThreadCharacteristics("Pro Audio", ref taskIndex);
        }
        catch (Exception)
        {
            return IntPtr.Zero; // not fatal: the thread just runs at normal priority
        }
    }

    private static void LeaveProAudio(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return;
        }

        try
        {
            AvRevertMmThreadCharacteristics(handle);
        }
        catch (Exception)
        {
            // The thread is ending anyway.
        }
    }

    [DllImport("avrt.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);

    [DllImport("avrt.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AvRevertMmThreadCharacteristics(IntPtr avrtHandle);
}
