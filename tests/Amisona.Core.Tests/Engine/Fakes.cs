using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;

namespace Amisona.Core.Tests.Engine;

/// <summary>Runs posted work immediately; scheduled work waits for <see cref="RunScheduled"/>.</summary>
internal sealed class ImmediateDispatcher : IEngineDispatcher
{
    public List<(TimeSpan Delay, Action Action)> Scheduled { get; } = [];

    public void Post(Action action) => action();

    public void Schedule(TimeSpan delay, Action action) => Scheduled.Add((delay, action));

    public void RunScheduled()
    {
        var due = Scheduled.ToList();
        Scheduled.Clear();
        foreach (var (_, action) in due)
        {
            action();
        }
    }
}

/// <summary>
/// Like the real engine thread: posted work waits in order until <see cref="RunPending"/>, so tests can line up
/// events and faults the way they race in practice.
/// </summary>
internal sealed class QueuedDispatcher : IEngineDispatcher
{
    private readonly Queue<Action> pending = new();

    public List<(TimeSpan Delay, Action Action)> Scheduled { get; } = [];

    /// <summary>Posted work that hasn't run yet.</summary>
    public int PendingCount => pending.Count;

    public void Post(Action action) => pending.Enqueue(action);

    public void Schedule(TimeSpan delay, Action action) => Scheduled.Add((delay, action));

    /// <summary>Runs every pending item in order, including work posted meanwhile.</summary>
    public void RunPending()
    {
        while (pending.TryDequeue(out var action))
        {
            action();
        }
    }

    /// <summary>Lets the scheduled work fall due: it joins the queue, then everything pending runs.</summary>
    public void RunScheduled()
    {
        var due = Scheduled.ToList();
        Scheduled.Clear();
        foreach (var (_, action) in due)
        {
            Post(action);
        }

        RunPending();
    }
}

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public void Advance(double seconds) => UtcNow = UtcNow.AddSeconds(seconds);
}

internal sealed class FakeCatalog : IDeviceCatalog
{
    private readonly List<DeviceInfo> devices = [];

    public IReadOnlyList<DeviceInfo> Devices => devices;

    public string? DefaultOutputId { get; private set; }

    public event Action<DeviceInfo>? DeviceBecameActive;

    public event Action<DeviceInfo>? DeviceBecameInactive;

    public event Action<string?>? DefaultOutputChanged;

    public event Action<string>? DeviceFormatChanged;

    /// <summary>Whether anything still listens to the device events.</summary>
    public bool HasDeviceSubscribers =>
        DeviceBecameActive is not null || DeviceBecameInactive is not null || DeviceFormatChanged is not null
        || DefaultOutputChanged is not null;

    public DeviceInfo Add(string id, string name, EndpointState state = EndpointState.Active)
    {
        var device = new DeviceInfo(id, name, state);
        devices.Add(device);
        return device;
    }

    /// <summary>Changes a device's state and raises the event a real catalog would.</summary>
    public void SetState(string id, EndpointState state)
    {
        var index = devices.FindIndex(d => d.Id == id);
        var old = devices[index];
        var updated = old with { State = state };
        devices[index] = updated;
        if (!old.IsActive && updated.IsActive)
        {
            DeviceBecameActive?.Invoke(updated);
        }
        else if (old.IsActive && !updated.IsActive)
        {
            DeviceBecameInactive?.Invoke(updated);
        }
    }

    /// <summary>Adds a device with every detail given (form factor, mix format, connection).</summary>
    public DeviceInfo Add(DeviceInfo device)
    {
        devices.Add(device);
        return device;
    }

    public void AddAndActivate(string id, string name)
    {
        Add(id, name, EndpointState.Unplugged);
        SetState(id, EndpointState.Active);
    }

    public void ChangeDefault(string? id)
    {
        DefaultOutputId = id;
        DefaultOutputChanged?.Invoke(id);
    }

    public void RaiseFormatChanged(string id) => DeviceFormatChanged?.Invoke(id);
}

internal sealed class FakeCapture(DeviceInfo device, AudioFormat format) : IAudioCapture
{
    public DeviceInfo Device { get; } = device;

    public AudioFormat Format { get; } = format;

    public int Starts { get; private set; }

    public bool Disposed { get; private set; }

    /// <summary>When set, Stop throws like a capture whose device already vanished.</summary>
    public bool StopThrows { get; set; }

    public int Losses { get; set; }

    public int Resumes { get; set; }

    public bool ProAudioPriority { get; set; }

    /// <summary>Runs when the capture starts, so a test can see what the outputs were doing at that moment.</summary>
    public Action? OnStart { get; init; }

    public event SamplesHandler? FramesCaptured;

    public event Action<string>? Faulted;

    public void Start()
    {
        Starts++;
        OnStart?.Invoke();
    }

    public void Stop()
    {
        if (StopThrows)
        {
            throw new InvalidOperationException("device invalidated");
        }
    }

    public void Dispose() => Disposed = true;

    public void Emit(float[] samples) => FramesCaptured?.Invoke(samples);

    public void Fail(string reason) => Faulted?.Invoke(reason);
}

internal sealed class FakeOutput(DeviceInfo device) : IAudioOutput
{
    public string DeviceId { get; } = device.Id;

    public OutputState State { get; private set; } = OutputState.Stopped;

    /// <summary>What a real output's pipeline would report; null like an output that never started.</summary>
    public PipelineStats? Stats { get; set; }

    public List<AudioFormat> StartFormats { get; } = [];

    public int StopCalls { get; private set; }

    public int WaitingCalls { get; private set; }

    public int SamplesWritten { get; private set; }

    /// <summary>Every Write call, whatever the state and whether it throws.</summary>
    public int WriteCalls { get; private set; }

    public int Volume { get; private set; } = 100;

    public int Delay { get; private set; }

    public bool Disposed { get; private set; }

    public bool TestSoundSucceeds { get; set; } = true;

    public int TestSounds { get; private set; }

    /// <summary>When set, Write throws, like an output with a bug.</summary>
    public bool WriteThrows { get; set; }

    /// <summary>
    /// When set, Start fails the way a real output does: it doesn't throw, it marks itself failed and returns
    /// (reason, deviceLost) at once, without raising <see cref="Faulted"/>.
    /// </summary>
    public (string Reason, bool DeviceLost)? StartFault { get; set; }

    /// <summary>What <see cref="AudioErrors"/> says for 0x8889000A.</summary>
    public const string InUseReason = "Another app is using this device on its own (exclusive mode). Close that app or turn off its exclusive mode. (0x8889000A)";

    /// <summary>How many of the next starts fail with exclusive mode (0x8889000A), before <see cref="StartFault"/>.</summary>
    public int InUseStarts { get; set; }

    public event Action<string, bool>? Faulted;

    public OutputFailure? Start(AudioFormat sourceFormat)
    {
        StartFormats.Add(sourceFormat);
        if (InUseStarts > 0)
        {
            InUseStarts--;
            State = OutputState.Error;
            return new OutputFailure(InUseReason, DeviceLost: false, DeviceInUse: true);
        }

        if (StartFault is { } fault)
        {
            State = OutputState.Error;
            return new OutputFailure(fault.Reason, fault.DeviceLost);
        }

        State = OutputState.Playing;
        return null;
    }

    public void Stop()
    {
        StopCalls++;
        State = OutputState.Stopped;
    }

    public void Pause() => State = OutputState.Paused;

    public void MarkWaiting()
    {
        WaitingCalls++;
        State = OutputState.Waiting;
    }

    public void MarkError(string reason) => State = OutputState.Error;

    public void Write(ReadOnlySpan<float> samples)
    {
        WriteCalls++;
        if (WriteThrows)
        {
            throw new InvalidOperationException("write failed");
        }

        if (State == OutputState.Playing)
        {
            SamplesWritten += samples.Length;
        }
    }

    public void SetVolume(int percent) => Volume = percent;

    public void SetDelay(int milliseconds) => Delay = milliseconds;

    public bool PlayTestSound()
    {
        TestSounds++;
        return TestSoundSucceeds;
    }

    /// <summary>
    /// Like a real output failing after a start that worked: a playing output marks itself failed, then reports. On an
    /// output that isn't playing it only reports, like a late report of a failure the Router already knows.
    /// </summary>
    public void Fail(string reason, bool deviceLost)
    {
        if (State == OutputState.Playing)
        {
            State = OutputState.Error;
        }

        Faulted?.Invoke(reason, deviceLost);
    }

    /// <summary>A fault from a player that a restart already replaced: the output is playing again.</summary>
    public void RaiseStaleFault(string reason) => Faulted?.Invoke(reason, true);

    public void Dispose() => Disposed = true;
}

internal sealed class FakeCaptureFactory(AudioFormat format) : IAudioCaptureFactory
{
    public AudioFormat Format { get; set; } = format;

    /// <summary>When set, Create throws like a device that can't be opened.</summary>
    public bool Fails { get; set; }

    public List<FakeCapture> Created { get; } = [];

    /// <summary>Given to every capture created from now on: see <see cref="FakeCapture.OnStart"/>.</summary>
    public Action? OnStart { get; set; }

    public IAudioCapture Create(DeviceInfo device)
    {
        if (Fails)
        {
            throw new InvalidOperationException("device busy");
        }

        var capture = new FakeCapture(device, Format) { OnStart = OnStart };
        Created.Add(capture);
        return capture;
    }
}

internal sealed class FakeOutputFactory : IAudioOutputFactory
{
    /// <summary>When set, Create throws like a device that can't be opened.</summary>
    public bool Fails { get; set; }

    /// <summary>Given to every output created from now on: see <see cref="FakeOutput.StartFault"/>.</summary>
    public (string Reason, bool DeviceLost)? StartFault { get; set; }

    /// <summary>Given to every output created from now on: see <see cref="FakeOutput.InUseStarts"/>.</summary>
    public int InUseStarts { get; set; }

    public List<FakeOutput> Created { get; } = [];

    public IAudioOutput Create(DeviceInfo device)
    {
        if (Fails)
        {
            throw new InvalidOperationException("device busy");
        }

        var output = new FakeOutput(device) { StartFault = StartFault, InUseStarts = InUseStarts };
        Created.Add(output);
        return output;
    }

    public FakeOutput For(string deviceId) => Created.Last(o => o.DeviceId == deviceId);
}

/// <summary>Like Windows: setting the default raises the change event twice.</summary>
internal sealed class FakeDefaultSetter(FakeCatalog catalog) : IDefaultOutputSetter
{
    public List<string> Calls { get; } = [];

    public void SetDefault(string deviceId)
    {
        Calls.Add(deviceId);
        catalog.ChangeDefault(deviceId);
        catalog.ChangeDefault(deviceId);
    }
}
