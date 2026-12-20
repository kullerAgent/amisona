using Amisona.Core.Devices;

namespace Amisona.Core.Engine;

/// <summary>
/// Undoes Windows switching its output when a device connects (spec 6.6). Rules 1 and 2 only act while the
/// capture device is active. Default events that report the capture device (including those its own switch
/// causes), duplicates, and stale ones (for a device that is no longer the default by the time they are handled)
/// are ignored. Use on the engine dispatcher.
/// </summary>
public sealed class OutputGuard : IDisposable
{
    private readonly IDeviceCatalog catalog;
    private readonly IDefaultOutputSetter setter;
    private readonly TimeSpan window;
    private readonly Action<DeviceInfo> onActive;
    private readonly Action<string?> onDefault;
    private DateTimeOffset? lastActivation;
    private (string Id, DateTimeOffset At)? pendingChange;
    private string? lastDefault;
    private volatile bool disposed;

    public OutputGuard(
        IDeviceCatalog catalog,
        IDefaultOutputSetter setter,
        IClock clock,
        IEngineDispatcher dispatcher,
        TimeSpan? window = null)
    {
        this.catalog = catalog;
        this.setter = setter;
        this.window = window ?? TimeSpan.FromSeconds(3);
        lastDefault = catalog.DefaultOutputId;

        // An event is timed when the catalog raises it, not when the guard's own posted handler gets to run.
        onActive = device =>
        {
            var at = clock.UtcNow;
            dispatcher.Post(() => OnDeviceBecameActive(device, at));
        };
        onDefault = id =>
        {
            var at = clock.UtcNow;
            dispatcher.Post(() => OnDefaultOutputChanged(id, at));
        };
        catalog.DeviceBecameActive += onActive;
        catalog.DefaultOutputChanged += onDefault;
    }

    public bool Enabled { get; set; }

    public string? CaptureDeviceId { get; set; }

    /// <summary>The guard switched the output back; the argument is the device Windows had moved to (null for rule 2).</summary>
    public event Action<string?>? Acted;

    public event Action<string>? Failed;

    /// <summary>Stops listening. Events that were already queued on the dispatcher are dropped, too.</summary>
    public void Dispose()
    {
        disposed = true;
        catalog.DeviceBecameActive -= onActive;
        catalog.DefaultOutputChanged -= onDefault;
    }

    private bool CaptureIsActive =>
        CaptureDeviceId is not null && catalog.Devices.Any(d => d.Id == CaptureDeviceId && d.IsActive);

    private void OnDeviceBecameActive(DeviceInfo device, DateTimeOffset now)
    {
        if (disposed)
        {
            return;
        }

        lastActivation = now;
        var pending = pendingChange;
        pendingChange = null;
        if (!Enabled || !CaptureIsActive)
        {
            return;
        }

        if (device.Id == CaptureDeviceId)
        {
            if (catalog.DefaultOutputId != CaptureDeviceId)
            {
                SwitchBack(null);
            }

            return;
        }

        if (pending is { } change && now - change.At <= window && catalog.DefaultOutputId == change.Id)
        {
            SwitchBack(change.Id);
        }
    }

    private void OnDefaultOutputChanged(string? deviceId, DateTimeOffset now)
    {
        // Stale: the default has moved on since this event was raised. That happens when Windows moves twice while
        // the engine thread is busy (to one device, then another): only the move that stuck is acted on. It relies
        // on the catalog's contract: DefaultOutputId is updated before DefaultOutputChanged is raised, once per
        // change, so the event for the current default is still queued or has already been handled.
        if (disposed || deviceId == lastDefault || deviceId != catalog.DefaultOutputId)
        {
            return;
        }

        lastDefault = deviceId;
        if (!Enabled || deviceId is null || deviceId == CaptureDeviceId || !CaptureIsActive)
        {
            pendingChange = null;
            return;
        }

        if (lastActivation is { } activated && now - activated <= window)
        {
            SwitchBack(deviceId);
            return;
        }

        pendingChange = (deviceId, now);
    }

    private void SwitchBack(string? switchedTo)
    {
        try
        {
            setter.SetDefault(CaptureDeviceId!);
            lastDefault = CaptureDeviceId;
        }
        catch (Exception ex)
        {
            Failed?.Invoke(ex.Message);
            return;
        }

        // Raised outside the try: a subscriber that throws must not be reported as a failed switch.
        Acted?.Invoke(switchedTo);
    }
}
