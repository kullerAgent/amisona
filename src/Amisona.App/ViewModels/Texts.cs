using System.Globalization;
using Amisona.Core;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;

namespace Amisona.App.ViewModels;

/// <summary>
/// The window's wording that depends on what the engine reports (spec 7: sentence case, no exclamation marks), in one
/// place so it can be tested. Fixed labels stay in the XAML.
/// </summary>
internal static class Texts
{
    /// <summary>How far the measured latency must move from the shown number before the number changes.</summary>
    private const double LatencyHysteresisMs = 7;

    public static string OutputStatus(OutputSnapshot output, SourceSnapshot? source)
    {
        var sourceName = source?.Name ?? "the source";
        return output.State switch
        {
            _ when output.IsSource => "This is the sound source",
            OutputState.Playing => "Playing",
            OutputState.Waiting when output.Connecting => "Connecting…",
            OutputState.Waiting when output.Candidates.Count > 0 => "Several devices have this name: pick one",
            OutputState.Waiting => "Turn it on to join",
            OutputState.Paused when source?.Error is not null => $"Paused: no sound from {sourceName}",
            OutputState.Paused => $"Paused until {sourceName} is back",
            OutputState.Error => output.Error ?? "Couldn't open this device",
            _ => "Not sharing",
        };
    }

    public static string? Connection(ConnectionKind kind) => kind switch
    {
        ConnectionKind.Bluetooth => "Bluetooth",
        ConnectionKind.Usb => "USB",
        ConnectionKind.Hdmi => "HDMI",
        ConnectionKind.Virtual => "Virtual",
        ConnectionKind.HandsFree => "Hands-free",
        _ => null,
    };

    /// <summary>
    /// Spec 7's info line, one fact each: "Bluetooth", "48 kHz", "App adds about 140 ms"; unknowns left out.
    /// <paramref name="latencyMs"/> is the number to show (see <see cref="ShownLatency"/>).
    /// </summary>
    public static IReadOnlyList<string> OutputInfo(OutputSnapshot output, int? latencyMs)
    {
        var parts = new List<string>();
        if (Connection(output.Connection) is { } connection)
        {
            parts.Add(connection);
        }

        if (output.SampleRate is int rate)
        {
            parts.Add(string.Create(CultureInfo.CurrentCulture, $"{rate / 1000.0:0.#} kHz"));
        }

        if (latencyMs is int latency)
        {
            parts.Add($"App adds about {latency} ms");
        }

        return parts;
    }

    /// <summary>
    /// The added latency as the window shows it: rounded to 10 ms, and the shown number kept until the measurement
    /// moves 7 ms away from it, so it doesn't flick between two values while the buffer's fill wanders.
    /// </summary>
    public static int? ShownLatency(double? measuredMs, int? shownMs)
    {
        if (measuredMs is not double measured)
        {
            return null;
        }

        if (shownMs is int shown && Math.Abs(measured - shown) < LatencyHysteresisMs)
        {
            return shown;
        }

        return (int)(Math.Round(measured / 10, MidpointRounding.AwayFromZero) * 10);
    }

    /// <summary>Dropouts (spec 6.4): sound went missing while the source played.</summary>
    public static string? Dropouts(int count) => count switch
    {
        0 => null,
        1 => "Sound cut out once since it started playing",
        _ => $"Sound cut out {count} times since it started playing",
    };

    /// <summary>Spec 6.3's capture losses: Windows dropped audio before Amisona could take it.</summary>
    public static string? Losses(int count) => count switch
    {
        0 => null,
        1 => "Audio from the source skipped once",
        _ => $"Audio from the source skipped {count} times",
    };

    /// <summary>The bottom bar and the tray menu's status line.</summary>
    public static string SharingStatus(EngineSnapshot snapshot)
    {
        if (snapshot.IsFirstRun)
        {
            return "Not set up yet: finish in the window";
        }

        if (!snapshot.Sharing)
        {
            return "Not sharing";
        }

        if (snapshot.Source is { Status: CaptureStatus.Missing } source)
        {
            return source.Error is null ? $"Waiting for {source.Name}" : $"No sound from {source.Name}";
        }

        var outputs = snapshot.Outputs.Where(output => !output.IsSource).ToList();
        return outputs.Count == 0
            ? "Sharing, but there are no outputs yet"
            : $"Sharing to {outputs.Count(output => output.State == OutputState.Playing)} of {outputs.Count}";
    }

    public static string? SourceStatus(SourceSnapshot source) => source.Status switch
    {
        CaptureStatus.Missing when source.Error is { } error => $"Can't get sound from this device: {error}",
        CaptureStatus.Missing => "Not connected. Sharing resumes when it's back.",
        _ => null,
    };

    /// <summary>The header over the folded devices in the Sound from lists (addendum 2.3).</summary>
    public const string FoldedGroup = "Not connected, virtual or hands-free";

    /// <summary>The expander that opens the folded devices (addendum 2.3).</summary>
    public static string MoreDevices(int count, int ticked = 0) =>
        (count == 1 ? "1 more device" : $"{count} more devices") + (ticked > 0 ? $", {ticked} ticked" : "");

    /// <summary>Shown when Amisona is started while the old version runs; it closes after this.</summary>
    public const string OldVersionRunning =
        $"{OldName.Display} is still running. That's the old name of this app, and only one of them can run at a time.\n\n"
        + $"Right-click the {OldName.Display} icon near the clock and choose Quit. Then start Amisona again.";

    public static string Tip(string deviceName) =>
        $"Tip: use {deviceName} as the source. Then all your headphones play the same copy, stay in step and share one volume panel.";
}
