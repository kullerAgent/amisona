using Amisona.Core.Devices;
using Amisona.Core.Settings;

namespace Amisona.Core.Engine;

/// <summary>
/// A configured output's handle. It stays the same for the slot's whole life, even when a name match rebinds the
/// output to a new endpoint ID, so a call queued with it can't miss.
/// </summary>
public readonly record struct OutputKey(int Value);

/// <summary>One configured output: its settings, current device object and state.</summary>
public sealed class OutputSlot
{
    internal OutputSlot(OutputKey key, OutputSettings settings)
    {
        Key = key;
        Settings = settings;
    }

    public OutputKey Key { get; }

    /// <summary>Volume, delay and the device it's bound to (the ID is updated when a name match rebinds it).</summary>
    public OutputSettings Settings { get; internal set; }

    public IAudioOutput? Output { get; internal set; }

    public OutputState State { get; internal set; } = OutputState.Stopped;

    public string? Error { get; internal set; }

    /// <summary>The device is the sound source, so it isn't used as an output.</summary>
    public bool IsCaptureDevice { get; internal set; }

    /// <summary>
    /// Devices that matched by name when the match was ambiguous (spec 6.2 rule 2), or when another configured
    /// device has the same name, so the user picks instead of a guess.
    /// </summary>
    public IReadOnlyList<DeviceInfo> Candidates { get; internal set; } = [];

    internal SavedDevice Saved => new(Settings.Id, Settings.Name);

    /// <summary>A timed re-resolve is scheduled after a device-lost fault on a device that stayed Active.</summary>
    internal bool RetryPending { get; set; }

    /// <summary>How long the next timed re-resolve waits; it grows while the device keeps failing.</summary>
    internal TimeSpan NextRetryDelay { get; set; } = Router.FirstOutputRetryDelay;

    /// <summary>Counts starts, so a check scheduled after one start can tell a later start apart.</summary>
    internal int Starts { get; set; }

    /// <summary>Bumped when sharing stops: a timed retry scheduled before then is stale and does nothing.</summary>
    internal int RetryGeneration { get; set; }

    /// <summary>
    /// Addendum 4.1: the output waits out a short exclusive-mode error right after its device appeared, and is tried
    /// again after 1, 2 and 4 s. The window says "Connecting…".
    /// </summary>
    public bool Connecting => InUseRetriesMade is not null && State == OutputState.Waiting;

    /// <summary>How many of the 1, 2 and 4 s retries have been made; null while no such wait runs.</summary>
    internal int? InUseRetriesMade { get; set; }

    /// <summary>Bumped when a wait ends: its pending retry is stale and does nothing.</summary>
    internal int InUseGeneration { get; set; }

    /// <summary>
    /// The endpoint a short exclusive-mode wait gave up on: its error shows, and a later automatic re-resolve of that
    /// endpoint shows it again instead of starting a new wait. Cleared by Stop, a user bind, a successful start or a
    /// new activation of the endpoint.
    /// </summary>
    internal string? GaveUpOn { get; set; }

    /// <summary>The start in progress is one of the wait's timed retries, so its failure counts.</summary>
    internal bool RunningInUseRetry { get; set; }

    /// <summary>The start in progress is the user's Try again, which never starts a wait.</summary>
    internal bool RunningTryAgain { get; set; }
}
