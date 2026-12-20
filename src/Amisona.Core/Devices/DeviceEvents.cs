namespace Amisona.Core.Devices;

public enum ActivityChange
{
    None,
    BecameActive,
    BecameInactive,
}

/// <summary>The catalog's event rules (spec 6.1), apart from COM so they can be tested.</summary>
public static class DeviceEvents
{
    /// <summary>
    /// Only moves into or out of Active matter; ghost display endpoints toggle Unplugged ↔ NotPresent and raise nothing.
    /// Null means the endpoint is unknown or gone.
    /// </summary>
    public static ActivityChange Classify(EndpointState? before, EndpointState? after) =>
        (before == EndpointState.Active, after == EndpointState.Active) switch
        {
            (false, true) => ActivityChange.BecameActive,
            (true, false) => ActivityChange.BecameInactive,
            _ => ActivityChange.None,
        };

    /// <summary>
    /// Playback endpoint IDs start with {0.0.0.; recording ones with {0.0.1. The prefix still works after a
    /// device is gone and can no longer be looked up.
    /// </summary>
    public static bool IsPlayback(string? id) => id is not null && id.StartsWith("{0.0.0.", StringComparison.Ordinal);
}
