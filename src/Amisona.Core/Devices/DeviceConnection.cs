namespace Amisona.Core.Devices;

/// <summary>
/// How a device is connected, as far as Windows says (spec 6.1). Shown as a chip, and since Plan 4 (addendum 2.3) it
/// also decides which devices the lists fold away: virtual and hands-free endpoints are rarely what a listener wants.
/// </summary>
public enum ConnectionKind
{
    Unknown,
    Bluetooth,
    Usb,
    Hdmi,

    /// <summary>A software device, such as a virtual mixer's or a virtual cable's endpoint.</summary>
    Virtual,

    /// <summary>A Bluetooth device's hands-free (call) endpoint, in phone-call quality.</summary>
    HandsFree,
}

public static class DeviceConnection
{
    /// <summary>
    /// Best-effort label from the endpoint's enumerator name: BTHHFENUM is a Bluetooth device's hands-free endpoint
    /// (checked before the general BTH prefix), BTHENUM (classic Bluetooth) and BTHLE… (LE Audio) are Bluetooth, USB is
    /// USB, ROOT is a software (virtual) device, and display audio is HDMI. Built-in sound (HDAUDIO) gets none.
    /// </summary>
    public static ConnectionKind Classify(string? enumeratorName, EndpointFormFactor formFactor)
    {
        if (formFactor == EndpointFormFactor.DisplayAudio)
        {
            return ConnectionKind.Hdmi;
        }

        if (enumeratorName is null)
        {
            return ConnectionKind.Unknown;
        }

        if (enumeratorName.Equals("BTHHFENUM", StringComparison.OrdinalIgnoreCase))
        {
            return ConnectionKind.HandsFree;
        }

        if (enumeratorName.Equals("ROOT", StringComparison.OrdinalIgnoreCase))
        {
            return ConnectionKind.Virtual;
        }

        if (enumeratorName.StartsWith("BTH", StringComparison.OrdinalIgnoreCase))
        {
            return ConnectionKind.Bluetooth;
        }

        return enumeratorName.Equals("USB", StringComparison.OrdinalIgnoreCase) ? ConnectionKind.Usb : ConnectionKind.Unknown;
    }
}
