using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Settings;

namespace Amisona.Core.Engine;

public enum CaptureStatus
{
    Stopped,
    Running,
    Missing,
}

public enum TestSoundResult
{
    Played,
    NotConnected,
    Failed,
}

/// <summary>
/// An output that couldn't start. <see cref="RetryIn"/> is the wait before the timed retry this failure scheduled;
/// <see cref="RetryPending"/> says a timed retry will try it again, this one or one scheduled earlier.
/// </summary>
public readonly record struct OutputStartFailure(OutputKey Key, OutputFailure Failure, TimeSpan? RetryIn, bool RetryPending);

/// <summary>
/// Owns the capture and the outputs and moves outputs between states (spec 6.5).
/// Every public member must be used on the engine dispatcher; device and fault events are posted there too.
/// Captured audio goes straight from the capture thread to the playing outputs.
/// </summary>
public sealed partial class Router : IDisposable
{
    internal static readonly TimeSpan FirstOutputRetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan FirstCaptureRetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a start has to keep going before a device that kept failing counts as working again. A real output
    /// fails on its play thread a moment after Start returns, so "Start returned Playing" proves nothing.
    /// </summary>
    internal static readonly TimeSpan StableAfter = TimeSpan.FromSeconds(10);

    private readonly IDeviceCatalog catalog;
    private readonly IAudioCaptureFactory captureFactory;
    private readonly IAudioOutputFactory outputFactory;
    private readonly IEngineDispatcher dispatcher;
    private readonly Action<DeviceInfo> onActive;
    private readonly Action<DeviceInfo> onInactive;
    private readonly Action<string> onFormat;
    private readonly List<OutputSlot> slots = [];
    private readonly PeakMeter level = new();
    private readonly SettleWindows settle;

    /// <summary>
    /// Every endpoint the capture device has had since <see cref="Configure"/>, the saved one included: one device
    /// has an endpoint per connection type (classic Bluetooth and LE Audio, say), and all of them are the source.
    /// </summary>
    private readonly HashSet<string> captureIds = new(StringComparer.Ordinal);

    /// <summary>The playing outputs, read by the capture thread. Replaced (never changed) on the engine thread.</summary>
    private LiveOutput[] live = [];
    private IAudioCapture? capture;
    private DeviceInfo? captureDevice;
    private SavedDevice? captureSaved;
    private bool running;
    private bool retryPending;

    /// <summary>Bumped when sharing stops or the source changes: a capture retry scheduled before then is stale.</summary>
    private int captureRetryGeneration;
    private TimeSpan nextCaptureRetryDelay = FirstCaptureRetryDelay;
    private int lastKey;

    /// <param name="clock">Times the settle windows (addendum 4.1); the system clock when left out.</param>
    public Router(IDeviceCatalog catalog, IAudioCaptureFactory captureFactory, IAudioOutputFactory outputFactory, IEngineDispatcher dispatcher, IClock? clock = null)
    {
        this.catalog = catalog;
        this.captureFactory = captureFactory;
        this.outputFactory = outputFactory;
        this.dispatcher = dispatcher;
        settle = new SettleWindows(clock ?? new UtcClock());
        onActive = device =>
        {
            // Addendum 4.1: recorded as the catalog reports it, even while sharing is off. An earlier device's queued
            // handler may start this one before its own handler runs, and that start must already be in its window.
            settle.EndpointBecameActive(device.Id);
            dispatcher.Post(() => OnDeviceBecameActive(device));
        };
        onInactive = device => dispatcher.Post(() => OnDeviceBecameInactive(device));
        onFormat = id => dispatcher.Post(() => OnDeviceFormatChanged(id));
        catalog.DeviceBecameActive += onActive;
        catalog.DeviceBecameInactive += onInactive;
        catalog.DeviceFormatChanged += onFormat;
    }

    public IReadOnlyList<OutputSlot> Outputs => slots;

    public SavedDevice? CaptureDevice => captureSaved;

    /// <summary>
    /// The endpoint the source uses, or would use, found the way the Router finds it (spec 6.2): never another
    /// output's endpoint, and by its own ID only when another configured device has the same name.
    /// </summary>
    public DeviceInfo? CaptureEndpoint => captureDevice ?? (captureSaved is null ? null : MatchCapture(captureSaved).Device);

    public CaptureStatus CaptureStatus { get; private set; } = CaptureStatus.Stopped;

    public string? CaptureError { get; private set; }

    /// <summary>The running capture's <see cref="IAudioCapture.Losses"/>; 0 without one. Each new capture starts at 0.</summary>
    public int CaptureLosses => capture?.Losses ?? 0;

    /// <summary>The running capture's <see cref="IAudioCapture.Resumes"/>; 0 without one. Each new capture starts at 0.</summary>
    public int CaptureResumes => capture?.Resumes ?? 0;

    /// <summary>The running capture's <see cref="IAudioCapture.ProAudioPriority"/>; false without one.</summary>
    public bool CaptureProAudioPriority => capture?.ProAudioPriority ?? false;

    public bool IsRunning => running;

    /// <summary>Raised on the dispatcher after any change to the capture or an output.</summary>
    public event Action? Changed;

    /// <summary>
    /// Raised on the dispatcher for every output start that failed, "Try again" and timed retries included. A start
    /// that fails the same way again leaves the output as it was, so <see cref="Changed"/> alone can't tell.
    /// </summary>
    public event Action<OutputStartFailure>? OutputStartFailed;

    public void Configure(SavedDevice? captureDeviceToUse, IEnumerable<OutputSettings> outputSettings)
    {
        var wasRunning = running;
        Stop();
        foreach (var slot in slots)
        {
            slot.Output?.Dispose();
        }

        captureSaved = captureDeviceToUse;
        captureIds.Clear();
        if (captureDeviceToUse is not null)
        {
            captureIds.Add(captureDeviceToUse.Id);
        }

        foreach (var slot in slots)
        {
            settle.Forget(slot.Key);
        }

        slots.Clear();
        slots.AddRange(outputSettings.Select(NewSlot));
        if (wasRunning)
        {
            Start();
        }
        else
        {
            Notify();
        }
    }

    public void Start()
    {
        if (running)
        {
            return;
        }

        running = true;
        nextCaptureRetryDelay = FirstCaptureRetryDelay;

        // Addendum 4.1: at sign-in, Bluetooth devices come up with the app and raise no event, so starting opens
        // every output's settle window.
        foreach (var slot in slots)
        {
            settle.OpenFor(slot.Key);
        }

        TryStartCapture();
        foreach (var slot in slots)
        {
            Resolve(slot);
        }

        Notify();
    }

    public void Stop()
    {
        if (!running)
        {
            return;
        }

        running = false;
        StopCapture();
        CancelCaptureRetry();
        CaptureStatus = CaptureStatus.Stopped;
        CaptureError = null;
        foreach (var slot in slots)
        {
            slot.Output?.Dispose();
            slot.Output = null;
            slot.State = OutputState.Stopped;
            slot.Error = null;
            slot.Candidates = [];
            slot.IsCaptureDevice = false;

            // Starting again is a fresh start: no stale timed retry, and the wait begins at 2 s again.
            slot.RetryGeneration++;
            slot.RetryPending = false;
            slot.NextRetryDelay = FirstOutputRetryDelay;
            EndInUseWait(slot);
            slot.GaveUpOn = null;
        }

        Notify();
    }

    /// <summary>
    /// The loudest captured sample since the last call (spec 7's level meter); 0 when nothing came. Unlike the
    /// other members, safe on any thread. Each call starts a new measurement, so only one reader should call it.
    /// </summary>
    public float TakeCapturePeak() => level.TakePeak();

    public void SetVolume(OutputKey key, int percent)
    {
        if (Find(key) is not { } slot)
        {
            return;
        }

        slot.Settings = slot.Settings with { Volume = Math.Clamp(percent, 0, 100) };
        slot.Output?.SetVolume(slot.Settings.Volume);
        Notify();
    }

    public void SetDelay(OutputKey key, int milliseconds)
    {
        if (Find(key) is not { } slot)
        {
            return;
        }

        slot.Settings = slot.Settings with { DelayMs = Math.Clamp(milliseconds, 0, 500) };
        slot.Output?.SetDelay(slot.Settings.DelayMs);
        Notify();
    }

    public TestSoundResult PlayTestSound(OutputKey key)
    {
        if (Find(key) is not { } slot || slot.State == OutputState.Waiting || slot.IsCaptureDevice)
        {
            return TestSoundResult.NotConnected;
        }

        if (slot.Output is not null)
        {
            return slot.Output.PlayTestSound() ? TestSoundResult.Played : TestSoundResult.Failed;
        }

        // Nothing is open for this output (sharing is off, or opening it failed): open the device just for the
        // chime. The output isn't kept, so the next test sound finds the device again.
        var captureEndpointId = CaptureEndpointId();
        var match = MatchOutput(slot, captureEndpointId);
        if (!match.IsActive || match.Device!.Id == captureEndpointId)
        {
            return TestSoundResult.NotConnected;
        }

        IAudioOutput chimeOnly;
        try
        {
            chimeOnly = outputFactory.Create(match.Device);
        }
        catch (Exception)
        {
            return TestSoundResult.Failed;
        }

        // The chime plays on its own player, which closes itself when done, so the output can go at once.
        using (chimeOnly)
        {
            chimeOnly.SetVolume(slot.Settings.Volume);
            return chimeOnly.PlayTestSound() ? TestSoundResult.Played : TestSoundResult.Failed;
        }
    }

    public void Dispose()
    {
        Stop();
        foreach (var slot in slots)
        {
            slot.Output?.Dispose();
        }

        catalog.DeviceBecameActive -= onActive;
        catalog.DeviceBecameInactive -= onInactive;
        catalog.DeviceFormatChanged -= onFormat;
    }

    private OutputSlot NewSlot(OutputSettings settings) => new(new OutputKey(++lastKey), settings);

    private OutputSlot? Find(OutputKey key) => slots.FirstOrDefault(slot => slot.Key == key);

    /// <summary>The endpoints the outputs are bound to (saved and open), optionally leaving one slot out.</summary>
    private HashSet<string> OutputEndpoints(OutputSlot? except = null)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var slot in slots.Where(slot => !ReferenceEquals(slot, except)))
        {
            if (slot.Settings.Id.Length > 0)
            {
                ids.Add(slot.Settings.Id);
            }

            if (slot.Output is { } output)
            {
                ids.Add(output.DeviceId);
            }
        }

        return ids;
    }

    /// <summary>
    /// Finds the capture device. A name match never takes an output's endpoint, or the capture would play into
    /// itself; its own saved ID still wins, so a device configured as both source and output stays the source.
    /// An output saved on one of the capture's own endpoints is the source itself, so it claims nothing: the
    /// capture can still follow the source back to that endpoint.
    /// </summary>
    private MatchResult MatchCapture(SavedDevice saved)
    {
        var claimed = OutputEndpoints();
        claimed.ExceptWith(captureIds);
        return DeviceMatcher.Match(saved, catalog.Devices, claimed, nameIsShared: CaptureNameIsShared());
    }

    /// <summary>Finds an output's device; see <see cref="ClaimedAgainst"/> for the endpoints it can't take.</summary>
    private MatchResult MatchOutput(OutputSlot slot, string? captureEndpointId) =>
        DeviceMatcher.Match(slot.Saved, catalog.Devices, ClaimedAgainst(slot, captureEndpointId), nameIsShared: OutputNameIsShared(slot));

    /// <summary>
    /// Spec 6.2: another configured entry has the capture's name and is a different device (its ID isn't one of
    /// the capture's), so a name match can't tell whose endpoint it found. Only the capture's own ID binds it then.
    /// </summary>
    private bool CaptureNameIsShared() =>
        captureSaved is { } saved
        && slots.Any(slot => !captureIds.Contains(slot.Settings.Id) && FriendlyName.AreSame(slot.Settings.Name, saved.Name));

    /// <summary>
    /// Spec 6.2: the capture or another output has this output's name and is a different device, so only the
    /// output's own ID binds it; same-named endpoints become candidates for the user to pick.
    /// </summary>
    private bool OutputNameIsShared(OutputSlot slot) =>
        (captureSaved is { } saved
            && !captureIds.Contains(slot.Settings.Id)
            && FriendlyName.AreSame(saved.Name, slot.Settings.Name))
        || slots.Any(other => !ReferenceEquals(other, slot)
            && other.Settings.Id != slot.Settings.Id
            && FriendlyName.AreSame(other.Settings.Name, slot.Settings.Name));

    /// <summary>The capture's endpoint: the running capture's device, or else where its saved entry points.</summary>
    private string? CaptureEndpointId() =>
        captureDevice?.Id ?? (captureSaved is null ? null : MatchCapture(captureSaved).Device?.Id);

    /// <summary>
    /// The endpoints a name match for this output must not take: the other outputs' and the capture's.
    /// The output's own saved ID is still looked up first.
    /// </summary>
    private HashSet<string> ClaimedAgainst(OutputSlot slot, string? captureEndpointId)
    {
        var claimed = OutputEndpoints(except: slot);
        if (captureEndpointId is not null)
        {
            claimed.Add(captureEndpointId);
        }

        return claimed;
    }

    private void TryStartCapture()
    {
        if (captureSaved is null)
        {
            CaptureStatus = CaptureStatus.Missing;
            return;
        }

        var match = MatchCapture(captureSaved);
        if (!match.IsActive)
        {
            CaptureStatus = CaptureStatus.Missing;
            return;
        }

        var device = match.Device!;
        try
        {
            var created = captureFactory.Create(device);
            created.FramesCaptured += OnFramesCaptured;
            created.Faulted += reason => dispatcher.Post(() => OnCaptureFaulted(created, reason));
            capture = created;
            captureDevice = device;
            captureSaved = captureSaved with { Id = device.Id };
            captureIds.Add(device.Id);
            created.Start();
            CaptureStatus = CaptureStatus.Running;
            CaptureError = null;
        }
        catch (Exception ex)
        {
            StopCapture();
            CaptureStatus = CaptureStatus.Missing;
            CaptureError = AudioErrors.Describe(ex);
            ScheduleCaptureRetry();
            return;
        }

        // After failures, the wait between retries starts over only once this capture has kept running a while.
        if (nextCaptureRetryDelay != FirstCaptureRetryDelay)
        {
            var started = capture;
            dispatcher.Schedule(StableAfter, () =>
            {
                if (ReferenceEquals(capture, started))
                {
                    nextCaptureRetryDelay = FirstCaptureRetryDelay;
                }
            });
        }

        // Last guard against feedback: nothing may stay open on the endpoint now being captured.
        foreach (var slot in slots.Where(s => s.Settings.Id == device.Id || s.Output?.DeviceId == device.Id).ToList())
        {
            Resolve(slot);
        }
    }

    /// <summary>
    /// One pending retry at most, however many device events fail to start the capture meanwhile. The wait doubles
    /// from 2 s up to 30 s while the capture keeps failing, like an output's.
    /// </summary>
    private void ScheduleCaptureRetry()
    {
        if (retryPending)
        {
            return;
        }

        retryPending = true;
        var delay = nextCaptureRetryDelay;
        nextCaptureRetryDelay = Longer(delay);
        var generation = captureRetryGeneration;
        dispatcher.Schedule(delay, () => RetryCapture(generation));
    }

    /// <summary>Makes a pending capture retry stale, so the next failure schedules a fresh one.</summary>
    private void CancelCaptureRetry()
    {
        captureRetryGeneration++;
        retryPending = false;
    }

    private static TimeSpan Longer(TimeSpan delay) => TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxRetryDelay.Ticks));

    /// <summary>Forgets the capture first, so a capture that throws while stopping is still gone.</summary>
    private void StopCapture()
    {
        var old = capture;
        capture = null;
        captureDevice = null;
        if (old is null)
        {
            return;
        }

        old.FramesCaptured -= OnFramesCaptured;
        try
        {
            try
            {
                old.Stop();
            }
            finally
            {
                old.Dispose();
            }
        }
        catch (Exception)
        {
            // Its device is often already gone; the capture is being dropped either way.
        }
    }

    /// <summary>Runs on the capture's thread, where an exception would end the process.</summary>
    private void OnFramesCaptured(ReadOnlySpan<float> samples)
    {
        level.Measure(samples);
        foreach (var entry in Volatile.Read(ref live))
        {
            try
            {
                entry.Output.Write(samples);
            }
            catch (Exception ex)
            {
                // One failing output must not starve the others. The engine thread hears about it once, not per block.
                if (entry.FirstFailure())
                {
                    var reason = ex.Message;
                    dispatcher.Post(() => OnOutputWriteFailed(entry.Slot, entry.Output, reason));
                }
            }
        }
    }

    /// <summary>
    /// Writes to a playing output threw. Unlike a fault, this isn't stale while the output says Playing: the output
    /// never stopped, it just can't take audio, so it goes to Error like any other failure.
    /// </summary>
    private void OnOutputWriteFailed(OutputSlot slot, IAudioOutput output, string reason)
    {
        if (!running || !ReferenceEquals(slot.Output, output) || slot.State != OutputState.Playing)
        {
            return;
        }

        output.MarkError(reason);
        slot.State = OutputState.Error;
        slot.Error = reason;
        Notify();
    }

    private void Resolve(OutputSlot slot)
    {
        if (!running)
        {
            return;
        }

        var captureEndpointId = CaptureEndpointId();
        var match = MatchOutput(slot, captureEndpointId);

        // An output saved on any of the capture's endpoints is the source itself, even while the source uses
        // another one. The capture's endpoint is claimed, so only the output's own saved ID can match it.
        slot.IsCaptureDevice = captureIds.Contains(slot.Settings.Id)
            || (match.Device is { } matched && matched.Id == captureEndpointId);
        slot.Candidates = !slot.IsCaptureDevice && match.Kind == MatchKind.Ambiguous ? match.Candidates : [];
        if (slot.IsCaptureDevice)
        {
            EndInUseWait(slot);
            slot.Output?.Dispose();
            slot.Output = null;
            slot.State = OutputState.Stopped;
            slot.Error = null;
            return;
        }

        if (!match.IsActive)
        {
            // Nothing to start on: a short exclusive-mode wait ends here; the device coming back opens a new window.
            EndInUseWait(slot);
            ToWaiting(slot);
            return;
        }

        var device = match.Device!;
        if (device.Id != slot.Settings.Id)
        {
            slot.Settings = slot.Settings with { Id = device.Id };
        }

        if (slot.Output is not null && slot.Output.DeviceId != device.Id)
        {
            slot.Output.Dispose();
            slot.Output = null;
        }

        try
        {
            slot.Output ??= CreateOutput(slot, device);
        }
        catch (Exception ex)
        {
            EndInUseWait(slot);
            slot.State = OutputState.Error;
            slot.Error = AudioErrors.Describe(ex);
            return;
        }

        StartOrPause(slot);
    }

    private void StartOrPause(OutputSlot slot)
    {
        slot.Error = null;
        if (capture is null)
        {
            EndInUseWait(slot);
            slot.Output!.Pause();
            slot.State = OutputState.Paused;
            return;
        }

        var output = slot.Output!;
        var start = ++slot.Starts;

        // A start that fails is handled here, not left to a posted fault: the caller publishes as soon as this
        // returns, and a fault would run only after that, so the window and the log would show Playing first.
        if (output.Start(capture.Format) is { } failure)
        {
            var retryIn = ToFailed(slot, output, failure);
            var retryPending = failure.DeviceLost ? slot.RetryPending : slot.Connecting;
            OutputStartFailed?.Invoke(new OutputStartFailure(slot.Key, failure, retryIn, retryPending));
            return;
        }

        slot.State = OutputState.Playing;
        EndInUseWait(slot);
        slot.GaveUpOn = null;

        // After failures, the wait between retries starts over only once this start has kept playing a while.
        if (output.State == OutputState.Playing && slot.NextRetryDelay != FirstOutputRetryDelay)
        {
            dispatcher.Schedule(StableAfter, () =>
            {
                if (slot.Starts == start && ReferenceEquals(slot.Output, output)
                    && slot.State == OutputState.Playing && output.State == OutputState.Playing)
                {
                    slot.NextRetryDelay = FirstOutputRetryDelay;
                }
            });
        }
    }

    /// <summary>
    /// Idempotent: a device's unplug and its player's device-lost fault both lead here (spec 6.5). The output is
    /// marked by its own state, not the slot's: one that just failed to start from Waiting still needs marking.
    /// </summary>
    private void ToWaiting(OutputSlot slot)
    {
        if (slot.Output is { } output && output.State != OutputState.Waiting)
        {
            output.MarkWaiting();
        }

        slot.State = OutputState.Waiting;
        slot.Error = null;
    }

    private IAudioOutput CreateOutput(OutputSlot slot, DeviceInfo device)
    {
        var output = outputFactory.Create(device);
        output.SetVolume(slot.Settings.Volume);
        output.SetDelay(slot.Settings.DelayMs);
        output.Faulted += (reason, deviceLost) =>
            dispatcher.Post(() => OnOutputFaulted(slot, output, new OutputFailure(reason, deviceLost)));
        return output;
    }

    private void OnOutputFaulted(OutputSlot slot, IAudioOutput output, OutputFailure failure)
    {
        // A playing output means a restart (format change) replaced the player that failed: the fault is stale.
        if (!running || !ReferenceEquals(slot.Output, output) || output.State == OutputState.Playing)
        {
            return;
        }

        ToFailed(slot, output, failure);
        Notify();
    }

    /// <summary>
    /// An output failed, while starting or later: it waits for its device when the device went away, and shows the
    /// error otherwise. Doing it again for the same failure changes nothing: the waiting transition happens once, and
    /// the pending retry is kept rather than doubled. Returns the wait of the timed retry it scheduled, if any.
    /// </summary>
    private TimeSpan? ToFailed(OutputSlot slot, IAudioOutput output, OutputFailure failure)
    {
        if (failure.DeviceInUse && WaitOutInUse(slot, output, out var inUseRetryIn))
        {
            return inUseRetryIn;
        }

        // Any other failure ends a short exclusive-mode wait: its pending retry must not leave "Connecting…" behind.
        EndInUseWait(slot);
        if (!failure.DeviceLost)
        {
            output.MarkError(failure.Reason);
            slot.State = OutputState.Error;
            slot.Error = failure.Reason;
            return null;
        }

        ToWaiting(slot);

        // The device never left Active, so no activation event will come to restart it.
        return catalog.Devices.Any(device => device.Id == output.DeviceId && device.IsActive) ? ScheduleOutputRetry(slot) : null;
    }

    /// <summary>
    /// One pending retry per output at most. Never immediate: a device that keeps failing would loop. The wait
    /// doubles from 2 s up to 30 s while the device keeps failing, and starts over once a start has kept playing
    /// for <see cref="StableAfter"/>. Returns the wait it scheduled; null when a retry was already pending.
    /// </summary>
    private TimeSpan? ScheduleOutputRetry(OutputSlot slot)
    {
        if (slot.RetryPending)
        {
            return null;
        }

        slot.RetryPending = true;
        var delay = slot.NextRetryDelay;
        slot.NextRetryDelay = Longer(delay);
        var generation = slot.RetryGeneration;
        dispatcher.Schedule(delay, () => RetryOutput(slot, generation));
        return delay;
    }

    private void RetryOutput(OutputSlot slot, int generation)
    {
        if (generation != slot.RetryGeneration)
        {
            return;
        }

        slot.RetryPending = false;
        if (!running || !slots.Contains(slot) || slot.State != OutputState.Waiting)
        {
            return;
        }

        Resolve(slot);
        Notify();
    }

    private void OnCaptureFaulted(IAudioCapture faulted, string reason)
    {
        if (!running || !ReferenceEquals(capture, faulted))
        {
            return;
        }

        StopCapture();
        CaptureStatus = CaptureStatus.Missing;
        CaptureError = reason;
        PauseAll();
        ScheduleCaptureRetry();
        Notify();
    }

    private void RetryCapture(int generation)
    {
        if (generation != captureRetryGeneration)
        {
            return;
        }

        retryPending = false;
        if (!running || capture is not null)
        {
            return;
        }

        Reconcile();
        Notify();
    }

    /// <summary>
    /// Brings the capture and the outputs in line with the catalog after a device event or a capture retry.
    /// Device events can arrive in any order (a new endpoint's activation before the old one's unplug, say),
    /// so this looks at every device, not only the one in the event.
    /// </summary>
    /// <param name="leftDeviceId">The device that just went inactive, if any.</param>
    private void Reconcile(string? leftDeviceId = null)
    {
        if (leftDeviceId is not null && leftDeviceId == (captureDevice?.Id ?? captureSaved?.Id))
        {
            // The device went away normally: the capture is missing, not failed.
            StopCapture();
            CaptureStatus = CaptureStatus.Missing;
            CaptureError = null;
            PauseAll();
        }

        var resume = false;
        if (capture is null)
        {
            TryStartCapture();
            resume = capture is not null;
        }

        // While the capture is missing, a retry could only pause an output in Error, which would hide its error;
        // those wait for the capture to return. One whose device just left still goes to Waiting. Listed before
        // the paused outputs resume: one whose resume fails has had its try for now, and isn't started again at once.
        var toResolve = slots
            .Where(slot => (slot.State is not (OutputState.Playing or OutputState.Paused)
                    && !(capture is null && slot.State == OutputState.Error))
                || (leftDeviceId is not null && slot.Output?.DeviceId == leftDeviceId))
            .ToList();
        if (resume)
        {
            ResumeAll();
        }

        foreach (var slot in toResolve)
        {
            Resolve(slot);
        }
    }

    private void PauseAll()
    {
        foreach (var slot in slots.Where(s => s.State == OutputState.Playing))
        {
            slot.Output!.Pause();
            slot.State = OutputState.Paused;
        }
    }

    private void ResumeAll()
    {
        foreach (var slot in slots.Where(s => s.State == OutputState.Paused).ToList())
        {
            StartOrPause(slot);
        }
    }

    private void OnDeviceBecameActive(DeviceInfo device)
    {
        if (!running)
        {
            return;
        }

        // A new activation opens a new window: a wait that gave up on this endpoint may wait again.
        foreach (var slot in slots.Where(slot => slot.GaveUpOn == device.Id))
        {
            slot.GaveUpOn = null;
        }

        Reconcile();
        Notify();
    }

    private void OnDeviceBecameInactive(DeviceInfo device)
    {
        if (!running)
        {
            return;
        }

        Reconcile(leftDeviceId: device.Id);
        Notify();
    }

    private void OnDeviceFormatChanged(string deviceId)
    {
        if (!running)
        {
            return;
        }

        if (captureDevice?.Id == deviceId)
        {
            // Paused first: the new capture may deliver its format before every output has restarted on it.
            StopCapture();
            PauseAll();
            TryStartCapture();
            foreach (var slot in slots.Where(s => s.State == OutputState.Paused).ToList())
            {
                slot.Output!.Stop();
                StartOrPause(slot);
            }
        }
        else
        {
            var deviceActive = catalog.Devices.Any(d => d.Id == deviceId && d.IsActive);
            foreach (var slot in slots.Where(s => s.Output?.DeviceId == deviceId).ToList())
            {
                if (slot.State == OutputState.Playing)
                {
                    slot.Output!.Stop();
                    StartOrPause(slot);
                }
                else if (slot.State is OutputState.Waiting or OutputState.Error && deviceActive)
                {
                    // A stream hit by the renegotiation failed as "device lost", but the device never left
                    // Active, so no activation event will come to restart it.
                    Resolve(slot);
                }
            }
        }

        Notify();
    }

    private void Notify()
    {
        // An output that stays playing keeps its entry, so a write failure already reported isn't reported again.
        var previous = live;
        Volatile.Write(ref live, slots
            .Where(slot => slot.State == OutputState.Playing && slot.Output is not null)
            .Select(slot => Array.Find(previous, entry => ReferenceEquals(entry.Output, slot.Output))
                ?? new LiveOutput(slot, slot.Output!))
            .ToArray());
        Changed?.Invoke();
    }

    // Not Windows/SystemClock: the Engine namespace stays free of the Windows namespace.
    private sealed class UtcClock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    /// <summary>A playing output as the capture thread sees it.</summary>
    private sealed class LiveOutput(OutputSlot slot, IAudioOutput output)
    {
        private int failed;

        public OutputSlot Slot { get; } = slot;

        public IAudioOutput Output { get; } = output;

        /// <summary>True for the first failed write only; safe on any thread.</summary>
        public bool FirstFailure() => Interlocked.Exchange(ref failed, 1) == 0;
    }
}
