using Amisona.Core.Audio;

namespace Amisona.Core.Devices;

public enum EndpointState
{
    Active,
    Unplugged,
    NotPresent,
    Disabled,
}

public enum EndpointFormFactor
{
    Unknown,
    Speakers,
    LineLevel,
    Headphones,
    Headset,
    Spdif,
    DisplayAudio,
    Other,
}

/// <summary>A snapshot of one playback endpoint.</summary>
public sealed record DeviceInfo(
    string Id,
    string Name,
    EndpointState State,
    EndpointFormFactor FormFactor = EndpointFormFactor.Unknown,
    AudioFormat? MixFormat = null,
    ConnectionKind Connection = ConnectionKind.Unknown)
{
    public bool IsActive => State == EndpointState.Active;
}

/// <summary>How a device is remembered in settings.</summary>
public sealed record SavedDevice(string Id, string Name);
