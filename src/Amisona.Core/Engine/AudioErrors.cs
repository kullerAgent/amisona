using System.Runtime.InteropServices;

namespace Amisona.Core.Engine;

/// <summary>
/// Turns audio exceptions into what the window shows and the log records (spec 8: reason and HRESULT). The text
/// names no button: it serves outputs, which have "Try again", and the source, which retries by itself.
/// </summary>
public static class AudioErrors
{
    /// <summary>AUDCLNT_E_DEVICE_INVALIDATED: the device vanished or changed its format.</summary>
    public const int DeviceInvalidated = unchecked((int)0x88890004);

    /// <summary>AUDCLNT_E_DEVICE_IN_USE: another app holds the device in exclusive mode.</summary>
    public const int DeviceInUse = unchecked((int)0x8889000A);

    public static bool IsDeviceLost(Exception error) => AudioCause(error)?.HResult == DeviceInvalidated;

    public static bool IsDeviceInUse(Exception error) => AudioCause(error)?.HResult == DeviceInUse;

    public static string Describe(Exception error)
    {
        if (AudioCause(error) is not { } cause)
        {
            return error.Message;
        }

        var code = cause.HResult;
        if (code == DeviceInUse)
        {
            return $"Another app is using this device on its own (exclusive mode). Close that app or turn off its exclusive mode. ({Hex(code)})";
        }

        if (code == DeviceInvalidated)
        {
            return $"The device went away or changed its format. ({Hex(code)})";
        }

        var message = cause.Message.Trim();
        return message.Contains(Hex(code), StringComparison.OrdinalIgnoreCase) ? message : $"{message.TrimEnd('.')} ({Hex(code)})";
    }

    /// <summary>
    /// The first exception down the inner-exception chain that carries an audio HRESULT or is a COM error: NAudio
    /// and the task library sometimes wrap them, more than once.
    /// </summary>
    private static Exception? AudioCause(Exception error)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            if (IsAudio(current.HResult) || current is COMException)
            {
                return current;
            }
        }

        return null;
    }

    /// <summary>The WASAPI facility (AUDCLNT_E_*): 0x8889xxxx.</summary>
    private static bool IsAudio(int code) => (unchecked((uint)code) & 0xFFFF0000) == 0x88890000;

    private static string Hex(int code) => $"0x{unchecked((uint)code):X8}";
}
