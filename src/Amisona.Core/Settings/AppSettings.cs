using Amisona.Core.Devices;

namespace Amisona.Core.Settings;

public sealed record OutputSettings(string Id, string Name, int Volume = 100, int DelayMs = 0);

/// <summary>Everything the app remembers (spec 6.7).</summary>
public sealed record AppSettings
{
    public int Version { get; init; } = 1;

    public SavedDevice? CaptureDevice { get; init; }

    public IReadOnlyList<OutputSettings> Outputs { get; init; } = [];

    public bool KeepWindowsOutput { get; init; } = true;

    public bool StartWithWindows { get; init; }

    /// <summary>Whether sharing was on; saved on every toggle and restored at launch.</summary>
    public bool ResumeSharing { get; init; }
}
