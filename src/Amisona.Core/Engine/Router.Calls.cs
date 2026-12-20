using Amisona.Core.Devices;
using Amisona.Core.Settings;

namespace Amisona.Core.Engine;

/// <summary>The calls the window makes on a running Router (Plan 3); the others keep playing.</summary>
public sealed partial class Router
{
    /// <summary>
    /// Adds an output; while sharing it starts at once and the other outputs keep playing. Null when the device is
    /// already an output or is the source.
    /// </summary>
    public OutputKey? AddOutput(OutputSettings settings)
    {
        if (settings.Id.Length > 0
            && (captureIds.Contains(settings.Id)
                || slots.Any(slot => slot.Settings.Id == settings.Id || slot.Output?.DeviceId == settings.Id)))
        {
            return null;
        }

        var slot = NewSlot(settings);
        slots.Add(slot);
        settle.OpenFor(slot.Key);
        Resolve(slot);
        ResolveWaiting(except: slot);
        Notify();
        return slot.Key;
    }

    /// <summary>Removes an output and closes its device; the other outputs keep playing.</summary>
    public bool RemoveOutput(OutputKey key)
    {
        if (Find(key) is not { } slot)
        {
            return false;
        }

        slots.Remove(slot);
        EndInUseWait(slot);
        settle.Forget(slot.Key);
        slot.Output?.Dispose();
        slot.Output = null;
        slot.State = OutputState.Stopped;

        // An output that waited because it shared its name with this one may match by name now, the removed
        // output's endpoint included: with two same-named devices, nothing tells which one that endpoint was.
        ResolveWaiting();
        Notify();
        return true;
    }

    /// <summary>
    /// Binds an output to an endpoint the user picked, usually one of its <see cref="OutputSlot.Candidates"/>.
    /// False when the endpoint is unknown, is the source, or belongs to another output.
    /// </summary>
    public bool Bind(OutputKey key, string deviceId)
    {
        if (Find(key) is not { } slot
            || captureIds.Contains(deviceId)
            || catalog.Devices.All(device => device.Id != deviceId)
            || slots.Any(other => !ReferenceEquals(other, slot)
                && (other.Settings.Id == deviceId || other.Output?.DeviceId == deviceId)))
        {
            return false;
        }

        slot.Settings = slot.Settings with { Id = deviceId };
        slot.Candidates = [];
        EndInUseWait(slot);
        slot.GaveUpOn = null;
        settle.OpenFor(slot.Key);
        Resolve(slot);
        ResolveWaiting(except: slot);
        Notify();
        return true;
    }

    /// <summary>
    /// Tries an output in Error again ("Try again" in the window). Nothing happens while the capture is missing:
    /// outputs in Error are retried when it returns.
    /// </summary>
    public void Retry(OutputKey key)
    {
        if (!running || capture is null || Find(key) is not { State: OutputState.Error } slot)
        {
            return;
        }

        // Addendum 4.1: the user's own retry shows a real error at once, even inside a settle window.
        slot.RunningTryAgain = true;
        try
        {
            Resolve(slot);
        }
        finally
        {
            slot.RunningTryAgain = false;
        }

        Notify();
    }

    /// <summary>
    /// Uses another device as the sound source, or none. The outputs stay; while sharing they restart on the new
    /// capture's format, or pause until it can be opened.
    /// </summary>
    public void SetCaptureDevice(SavedDevice? device)
    {
        StopCapture();
        CancelCaptureRetry();
        captureSaved = device;
        captureIds.Clear();
        if (device is not null)
        {
            captureIds.Add(device.Id);
        }

        nextCaptureRetryDelay = FirstCaptureRetryDelay;
        CaptureError = null;
        if (running)
        {
            // Paused first: the new capture may deliver its format before every output has restarted on it.
            PauseAll();
            TryStartCapture();

            // Like a capture format change, plus the old source listed as an output may now play. While the new
            // capture is missing, outputs in Error keep their error (see Reconcile).
            foreach (var slot in slots.Where(s => !(capture is null && s.State == OutputState.Error)).ToList())
            {
                Resolve(slot);
            }
        }

        Notify();
    }

    /// <summary>
    /// The waiting outputs match again after another output takes or frees an endpoint: a same-named output's
    /// candidates change with it, and no device event would say so.
    /// </summary>
    private void ResolveWaiting(OutputSlot? except = null)
    {
        foreach (var waiting in slots.Where(s => s.State == OutputState.Waiting && !ReferenceEquals(s, except)).ToList())
        {
            Resolve(waiting);
        }
    }
}
