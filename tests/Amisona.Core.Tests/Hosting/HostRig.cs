using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;
using Amisona.Core.Logging;
using Amisona.Core.Settings;
using Amisona.Core.Tests.Engine;

namespace Amisona.Core.Tests.Hosting;

/// <summary>An EngineHost on fakes: three headphones-and-speakers devices plus a USB digital output.</summary>
internal sealed class HostRig
{
    public HostRig()
    {
        Setter = new FakeDefaultSetter(Catalog);
        Catalog.Add("src", "Headphones (Headphones A)");
        Catalog.Add("b", "Headphones (My Earbuds)");
        Catalog.Add("c", "Speakers (Speaker C)");
        Catalog.Add(new DeviceInfo("spdif", "Digital Output (USB Audio)", EndpointState.Active, EndpointFormFactor.Spdif, new AudioFormat(48000, 2), ConnectionKind.Usb));
        Catalog.ChangeDefault("src");
    }

    public FakeCatalog Catalog { get; } = new();

    public FakeCaptureFactory Captures { get; } = new(new AudioFormat(48000, 2));

    public FakeOutputFactory Outputs { get; } = new();

    /// <summary>Runs posted work at once. A test that needs the real engine thread's ordering sets <see cref="Queue"/>.</summary>
    public ImmediateDispatcher Dispatcher { get; } = new();

    /// <summary>When set, the host runs on this instead of <see cref="Dispatcher"/>: posted work waits in order.</summary>
    public QueuedDispatcher? Queue { get; init; }

    public FakeClock Clock { get; } = new();

    public FakeSettingsStore Store { get; } = new();

    public RecordingLog Log { get; } = new();

    public FakeDefaultSetter Setter { get; }

    public List<EngineSnapshot> Snapshots { get; } = [];

    public EngineSnapshot Last => Snapshots[^1];

    /// <summary>Headphones A as the source (the Windows output), My Earbuds and Speaker C as outputs.</summary>
    public static AppSettings Saved(bool resume = true, bool keep = true) => new()
    {
        CaptureDevice = new SavedDevice("src", "Headphones (Headphones A)"),
        Outputs = [new OutputSettings("b", "Headphones (My Earbuds)"), new OutputSettings("c", "Speakers (Speaker C)")],
        KeepWindowsOutput = keep,
        ResumeSharing = resume,
    };

    public EngineHost Create(IDefaultOutputSetter? setter = null)
    {
        var host = new EngineHost(Catalog, Captures, Outputs, setter ?? Setter, Clock, Queue ?? (IEngineDispatcher)Dispatcher, Store, Log);
        host.SnapshotPublished += Snapshots.Add;
        host.RequestSnapshot();
        return host;
    }

    public OutputSnapshot Output(string deviceId) => Last.Outputs.Single(o => o.DeviceId == deviceId);
}

internal sealed class FakeSettingsStore : ISettingsStore
{
    /// <summary>What the file holds; null means there is no file.</summary>
    public AppSettings? Stored { get; set; }

    /// <summary>When set to Corrupt or Unreadable, Read reports it with defaults, like the real store.</summary>
    public SettingsFileState? ReadState { get; set; }

    public bool SaveFails { get; set; }

    public int Saves { get; private set; }

    public SettingsReadResult Read() => ReadState is SettingsFileState.Corrupt or SettingsFileState.Unreadable
        ? new SettingsReadResult(new AppSettings(), ReadState.Value)
        : Stored is null
            ? new SettingsReadResult(new AppSettings(), SettingsFileState.Missing)
            : new SettingsReadResult(Stored, SettingsFileState.Loaded);

    public bool Save(AppSettings settings)
    {
        if (SaveFails)
        {
            return false;
        }

        Saves++;
        Stored = settings;
        return true;
    }
}

internal sealed class RecordingLog : ILog
{
    public List<string> Lines { get; } = [];

    public void Info(string message) => Lines.Add($"INFO {message}");

    public void Error(string message, Exception? error = null) =>
        Lines.Add(error is null ? $"ERROR {message}" : $"ERROR {message}: {error.Message}");
}

internal sealed class ThrowingSetter : IDefaultOutputSetter
{
    public void SetDefault(string deviceId) => throw new InvalidOperationException("access denied");
}
