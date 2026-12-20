using Amisona.Core.Audio;
using Amisona.Core.Devices;

namespace Amisona.Core.Engine;

public enum OutputState
{
    Stopped,
    Playing,
    Paused,
    Waiting,
    Error,
}

/// <summary>Runs engine work one item at a time, in order, on a single thread.</summary>
public interface IEngineDispatcher
{
    void Post(Action action);

    void Schedule(TimeSpan delay, Action action);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>Playback endpoints and their changes (spec 6.1). Events are raised on the engine dispatcher.</summary>
public interface IDeviceCatalog
{
    /// <summary>Active and Unplugged playback endpoints.</summary>
    IReadOnlyList<DeviceInfo> Devices { get; }

    /// <summary>
    /// The Windows default output (console role). It is already updated when <see cref="DefaultOutputChanged"/>
    /// is raised.
    /// </summary>
    string? DefaultOutputId { get; }

    event Action<DeviceInfo>? DeviceBecameActive;

    event Action<DeviceInfo>? DeviceBecameInactive;

    /// <summary>
    /// The default output changed; the argument is the new <see cref="DefaultOutputId"/>. DefaultOutputId is already
    /// updated when DefaultOutputChanged is raised; repeats are not raised.
    /// </summary>
    event Action<string?>? DefaultOutputChanged;

    event Action<string>? DeviceFormatChanged;
}

public delegate void SamplesHandler(ReadOnlySpan<float> samples);

/// <summary>Loopback capture of one device (spec 6.3).</summary>
public interface IAudioCapture : IDisposable
{
    AudioFormat Format { get; }

    void Start();

    void Stop();

    /// <summary>
    /// How many times audio was lost before it could be captured, since Start (spec 6.3). Each loss is one gap of
    /// unknown length, flagged by Windows as a data discontinuity while audio was flowing. Safe to read on any thread.
    /// </summary>
    int Losses { get; }

    /// <summary>
    /// How many times, since Start, Windows flagged a discontinuity where audio started flowing again after more than
    /// 60 ms without any (the first audio included): nothing was lost there, so these aren't <see cref="Losses"/>
    /// (spec 6.3). Safe to read on any thread.
    /// </summary>
    int Resumes { get; }

    /// <summary>
    /// The capture thread got the MMCSS "Pro Audio" priority; false until it runs, or if Windows refused it. Safe to
    /// read on any thread.
    /// </summary>
    bool ProAudioPriority { get; }

    /// <summary>
    /// Fires on the capture thread only, captured audio and filled silence alike, so each handler sees one writer.
    /// Handlers must not block: they hold up the capture.
    /// </summary>
    event SamplesHandler? FramesCaptured;

    /// <summary>The capture died on its own; may fire on any thread.</summary>
    event Action<string>? Faulted;
}

/// <summary>
/// Why an output couldn't start: the text the window shows, whether its device went away, and whether another app
/// holds it in exclusive mode (0x8889000A), which right after a device appears is often only for a moment.
/// </summary>
public readonly record struct OutputFailure(string Reason, bool DeviceLost, bool DeviceInUse = false);

/// <summary>One output device (spec 6.4). The Router owns state transitions; the output only reports what happened.</summary>
public interface IAudioOutput : IDisposable
{
    string DeviceId { get; }

    OutputState State { get; }

    PipelineStats? Stats { get; }

    /// <summary>
    /// Opens the device and plays. Never throws: returns why it couldn't start, or null once playback has been
    /// started (the player's Play was called). A failed start is returned, not raised through <see cref="Faulted"/>:
    /// a fault is handled later on the engine queue, and by then the Router would already have shown the output as
    /// playing. A failure on the play thread right after a null return (its first buffer, or starting the audio
    /// client) still comes through <see cref="Faulted"/>, so the output can show as playing briefly in that case.
    /// </summary>
    OutputFailure? Start(AudioFormat sourceFormat);

    void Stop();

    void Pause();

    void MarkWaiting();

    void MarkError(string reason);

    /// <summary>
    /// Called on the capture thread; ignored unless playing. Must be safe during and after Pause, MarkWaiting,
    /// MarkError, Stop and Dispose: the Router drops an output from its live list only after calling those.
    /// </summary>
    void Write(ReadOnlySpan<float> samples);

    void SetVolume(int percent);

    void SetDelay(int milliseconds);

    /// <summary>Plays the chime on this device only; false if the device couldn't be opened.</summary>
    bool PlayTestSound();

    /// <summary>
    /// (reason, deviceLost): the output failed after a start that worked, its device unplugged mid-play, say. May fire
    /// on any thread.
    /// </summary>
    event Action<string, bool>? Faulted;
}

public interface IAudioCaptureFactory
{
    IAudioCapture Create(DeviceInfo device);
}

public interface IAudioOutputFactory
{
    IAudioOutput Create(DeviceInfo device);
}

/// <summary>Sets the Windows default output for the console and multimedia roles, never communications.</summary>
public interface IDefaultOutputSetter
{
    void SetDefault(string deviceId);
}
