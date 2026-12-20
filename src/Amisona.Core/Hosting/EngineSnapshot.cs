using Amisona.Core.Devices;
using Amisona.Core.Engine;

namespace Amisona.Core.Hosting;

/// <summary>
/// Everything the window shows, copied on the engine thread. Immutable, so the UI thread can read it while the engine
/// moves on; the live Router objects never leave the engine thread.
/// </summary>
/// <param name="IsFirstRun">No setup saved yet: the window shows the first-run screen (spec 7).</param>
/// <param name="Sharing">Sharing is on (the Router is running).</param>
/// <param name="Source">The sound source; null when none is chosen.</param>
/// <param name="Outputs">The configured outputs, in the order they were added.</param>
/// <param name="Devices">Every Active and Unplugged playback endpoint, by display name.</param>
/// <param name="WindowsOutputId">The Windows default output's endpoint ID.</param>
/// <param name="KeepWindowsOutput">The "Keep Windows on …" switch (spec 6.6).</param>
/// <param name="StartWithWindows">The "Start with Windows" switch.</param>
/// <param name="Notice">The notice bar's message, if any.</param>
public sealed record EngineSnapshot(
    bool IsFirstRun,
    bool Sharing,
    SourceSnapshot? Source,
    IReadOnlyList<OutputSnapshot> Outputs,
    IReadOnlyList<ListedDevice> Devices,
    string? WindowsOutputId,
    bool KeepWindowsOutput,
    bool StartWithWindows,
    Notice? Notice);

/// <summary>A playback endpoint and the name the window shows for it (see <see cref="DisplayNames"/>).</summary>
public sealed record ListedDevice(DeviceInfo Device, string DisplayName);

/// <param name="DeviceId">The endpoint the source uses or would use.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Status">Running, Missing, or Stopped while sharing is off.</param>
/// <param name="Error">Why the capture couldn't open, if it failed.</param>
/// <param name="IsWindowsOutput">It is the Windows default output.</param>
/// <param name="Peak">The loudest sample between the last two ticks, 0–1 (can exceed 1); 0 while not running.</param>
/// <param name="Losses">Audio lost before it could be captured, since the capture started (spec 6.3).</param>
/// <param name="Resumes">Times the audio started again after silence, since the capture started (for the log).</param>
/// <param name="ProAudioPriority">The capture thread got the "Pro Audio" priority (for the log).</param>
public sealed record SourceSnapshot(
    string DeviceId,
    string Name,
    CaptureStatus Status,
    string? Error,
    bool IsWindowsOutput,
    float Peak,
    int Losses,
    int Resumes,
    bool ProAudioPriority);

/// <param name="Key">The output's stable handle for commands.</param>
/// <param name="DeviceId">The endpoint it is bound to.</param>
/// <param name="Name">Its display name.</param>
/// <param name="FullName">The saved Windows name, for tooltips.</param>
/// <param name="Volume">0–100 %.</param>
/// <param name="DelayMs">0–500 ms.</param>
/// <param name="State">See <see cref="OutputState"/>.</param>
/// <param name="Error">The reason when <paramref name="State"/> is Error.</param>
/// <param name="IsSource">The device is the sound source, so it isn't used as an output.</param>
/// <param name="Candidates">Same-named devices to pick from (spec 6.2).</param>
/// <param name="Connection">Bluetooth, USB, HDMI, virtual or hands-free, when known.</param>
/// <param name="SampleRate">The device's mix rate, when known.</param>
/// <param name="Dropouts">Audio that went missing while the source played, since the output started.</param>
/// <param name="AddedLatencyMs">What the app adds before it is heard (spec 7), while it plays; not rounded.</param>
/// <param name="Connecting">Waiting out a short exclusive-mode error with timed retries (addendum 4.1).</param>
public sealed record OutputSnapshot(
    OutputKey Key,
    string DeviceId,
    string Name,
    string FullName,
    int Volume,
    int DelayMs,
    OutputState State,
    string? Error,
    bool IsSource,
    IReadOnlyList<ListedDevice> Candidates,
    ConnectionKind Connection,
    int? SampleRate,
    int Dropouts,
    double? AddedLatencyMs,
    bool Connecting = false);

/// <summary>
/// A dismissible message for the notice bar. A new notice gets a new ID; the source's notice keeps its ID while its
/// text follows the cause.
/// </summary>
public sealed record Notice(int Id, string Text);
