using Amisona.App.Startup;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;

namespace Amisona.App.Tests;

/// <summary>Records every command as text, e.g. "SetVolume 1 30".</summary>
internal sealed class FakeSharingEngine : ISharingEngine
{
    public event Action<EngineSnapshot>? SnapshotPublished;

    public List<string> Calls { get; } = [];

    public TestSoundResult TestSoundResult { get; set; } = TestSoundResult.Played;

    public void Raise(EngineSnapshot snapshot) => SnapshotPublished?.Invoke(snapshot);

    public void StartSharing() => Calls.Add("StartSharing");

    public void StopSharing() => Calls.Add("StopSharing");

    public void RequestSnapshot() => Calls.Add("RequestSnapshot");

    public void SetLiveUpdates(bool live) => Calls.Add($"SetLiveUpdates {live}");

    public void DismissNotice(int noticeId) => Calls.Add($"DismissNotice {noticeId}");

    public void SetSource(string deviceId) => Calls.Add($"SetSource {deviceId}");

    public void MakeSourceWindowsOutput() => Calls.Add("MakeSourceWindowsOutput");

    public void AddOutput(string deviceId) => Calls.Add($"AddOutput {deviceId}");

    public void RemoveOutput(OutputKey key) => Calls.Add($"RemoveOutput {key.Value}");

    public void BindOutput(OutputKey key, string deviceId) => Calls.Add($"BindOutput {key.Value} {deviceId}");

    public void RetryOutput(OutputKey key) => Calls.Add($"RetryOutput {key.Value}");

    public void SetVolume(OutputKey key, int percent) => Calls.Add($"SetVolume {key.Value} {percent}");

    public void SetDelay(OutputKey key, int milliseconds) => Calls.Add($"SetDelay {key.Value} {milliseconds}");

    public Task<TestSoundResult> PlayTestSoundAsync(OutputKey key)
    {
        Calls.Add($"PlayTestSound {key.Value}");
        return Task.FromResult(TestSoundResult);
    }

    public void SetKeepWindowsOutput(bool keep) => Calls.Add($"SetKeepWindowsOutput {keep}");

    public void SetStartWithWindows(bool start) => Calls.Add($"SetStartWithWindows {start}");

    public void CompleteFirstRun(string sourceId, IReadOnlyList<string> outputIds, bool makeWindowsOutput) =>
        Calls.Add($"CompleteFirstRun {sourceId} [{string.Join(",", outputIds)}] {makeWindowsOutput}");
}

internal sealed class FakeAutostart : IAutostart
{
    public List<bool> Calls { get; } = [];

    /// <summary>False makes every call fail, like a Run key that can't be written.</summary>
    public bool Succeeds { get; set; } = true;

    public bool SetEnabled(bool enabled)
    {
        Calls.Add(enabled);
        return Succeeds;
    }
}

internal sealed class TestClock
{
    public long Now { get; set; } = 10_000;

    public Func<long> Read => () => Now;
}

/// <summary>Snapshot builders: Headphones A is the source; My Earbuds, Speaker C (switched off) and a digital output exist.</summary>
internal static class Snap
{
    public static readonly IReadOnlyList<ListedDevice> Devices =
    [
        Device("src", "Headphones A"),
        Device("b", "My Earbuds"),
        Device("c", "Speaker C", active: false),
        Device("spdif", "Digital Output (USB Audio)", formFactor: EndpointFormFactor.Spdif, connection: ConnectionKind.Usb),
    ];

    public static ListedDevice Device(
        string id,
        string name,
        bool active = true,
        EndpointFormFactor formFactor = EndpointFormFactor.Unknown,
        ConnectionKind connection = ConnectionKind.Unknown) =>
        new(new DeviceInfo(id, name, active ? EndpointState.Active : EndpointState.Unplugged, formFactor, null, connection), name);

    public static OutputSnapshot Output(
        int key,
        string deviceId,
        string name,
        OutputState state = OutputState.Playing,
        int volume = 100,
        int delay = 0,
        string? error = null,
        bool isSource = false,
        IReadOnlyList<ListedDevice>? candidates = null,
        ConnectionKind connection = ConnectionKind.Unknown,
        int? sampleRate = null,
        int dropouts = 0,
        double? latency = null) =>
        new(new OutputKey(key), deviceId, name, name, volume, delay, state, error, isSource, candidates ?? [], connection, sampleRate, dropouts, latency);

    public static SourceSnapshot Source(
        string deviceId = "src",
        string name = "Headphones A",
        CaptureStatus status = CaptureStatus.Running,
        bool isWindowsOutput = true,
        float peak = 0,
        int losses = 0,
        string? error = null) =>
        new(deviceId, name, status, error, isWindowsOutput, peak, losses, Resumes: 0, ProAudioPriority: true);

    public static EngineSnapshot Sharing(params OutputSnapshot[] outputs) =>
        new(false, true, Source(), outputs, Devices, "src", true, false, null);

    public static EngineSnapshot FirstRun(IReadOnlyList<ListedDevice>? devices = null) =>
        new(true, false, null, [], devices ?? Devices, "src", true, false, null);
}
