using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Settings;

namespace Amisona.Core.Hosting;

/// <summary>The window's commands. Each runs on the engine dispatcher; the Router raises Changed, which refreshes.</summary>
public sealed partial class EngineHost : ISharingEngine
{
    public void SetSource(string deviceId) => Run(() =>
    {
        // The first run picks its source with CompleteFirstRun.
        if (firstRun || Device(deviceId) is not { } device || router.CaptureDevice?.Id == deviceId)
        {
            return;
        }

        // Spec 7: picking a device that is an output removes it from the outputs, with a notice.
        string? removed = null;
        if (router.Outputs.FirstOrDefault(slot => slot.Settings.Id == deviceId || slot.Output?.DeviceId == deviceId) is { } output)
        {
            router.RemoveOutput(output.Key);
            removed = $"{DeviceName(deviceId)} is now the sound source, so it was removed from outputs.";
        }

        // Spec 6.6: the guard keeps Windows only on a source the user made the Windows output, so a reconnect never
        // moves Windows onto a device it wasn't playing into. Picking one that isn't turns the switch off until it is.
        if (device.Id != catalog.DefaultOutputId && (keepWindowsOutput || keepWaitsForSource))
        {
            keepWindowsOutput = false;
            keepWaitsForSource = true;
            var keepOff = $"Keep Windows on {DeviceName(deviceId)} is off until you make it the Windows output.";
            SetNotice(removed is null ? keepOff : $"{removed} {keepOff}");
            keepNoticeId = lastNoticeId;
            keepNoticeRemoval = removed;
        }
        else
        {
            if (keepWaitsForSource && device.Id == catalog.DefaultOutputId)
            {
                // Picked back a source that is the Windows output: the switch is on again, as it was.
                keepWindowsOutput = true;
                StopKeepWaiting();
            }

            if (removed is not null)
            {
                SetNotice(removed);
            }
        }

        // A source the user just picked isn't "lost" if it can't start: the source card says so, and the notice
        // above stays.
        lastCaptureStatus = CaptureStatus.Stopped;
        if (notice?.Id == captureNoticeId)
        {
            notice = null;
        }

        router.SetCaptureDevice(new SavedDevice(device.Id, device.Name));
    });

    public void MakeSourceWindowsOutput() => Run(() =>
    {
        if (SourceEndpoint() is not { IsActive: true } endpoint || !SwitchWindowsOutput(endpoint))
        {
            return;
        }

        // Spec 6.6: the switch was off only until the source became the Windows output.
        if (keepWaitsForSource)
        {
            keepWindowsOutput = true;
            StopKeepWaiting();
        }

        Refresh();
    });

    public void AddOutput(string deviceId) => Run(() =>
    {
        if (!firstRun && Device(deviceId) is { } device && device.Id != SourceEndpoint()?.Id)
        {
            router.AddOutput(new OutputSettings(device.Id, device.Name));
        }
    });

    public void RemoveOutput(OutputKey key) => Run(() => router.RemoveOutput(key));

    public void BindOutput(OutputKey key, string deviceId) => Run(() =>
    {
        if (!firstRun)
        {
            router.Bind(key, deviceId);
        }
    });

    public void RetryOutput(OutputKey key) => Run(() => router.Retry(key));

    public void SetVolume(OutputKey key, int percent) => Run(() => router.SetVolume(key, percent));

    public void SetDelay(OutputKey key, int milliseconds) => Run(() => router.SetDelay(key, milliseconds));

    /// <summary>
    /// Completes on the engine thread, so the caller's await resumes on a pool thread unless it captured a context
    /// (the UI's does). Never faults: an exception becomes <see cref="TestSoundResult.Failed"/>. Once the engine
    /// thread has closed (the app is quitting), the request is dropped and the task never completes.
    /// </summary>
    public Task<TestSoundResult> PlayTestSoundAsync(OutputKey key)
    {
        var result = new TaskCompletionSource<TestSoundResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(() =>
        {
            try
            {
                result.TrySetResult(disposed ? TestSoundResult.NotConnected : router.PlayTestSound(key));
            }
            catch (Exception ex)
            {
                log.Error("Test sound failed", ex);
                result.TrySetResult(TestSoundResult.Failed);
            }
        });
        return result.Task;
    }

    public void SetKeepWindowsOutput(bool keep) => Run(() =>
    {
        // The user's own choice stands: making the source the Windows output later doesn't change it.
        keepWindowsOutput = keep;
        StopKeepWaiting();
        Refresh();
    });

    public void SetStartWithWindows(bool start) => Run(() =>
    {
        startWithWindows = start;
        Refresh();
    });

    public void CompleteFirstRun(string sourceId, IReadOnlyList<string> outputIds, bool makeWindowsOutput) => Run(() =>
    {
        if (!firstRun || Device(sourceId) is not { } source)
        {
            return;
        }

        var outputs = outputIds
            .Where(id => id != sourceId)
            .Distinct()
            .Select(Device)
            .OfType<DeviceInfo>()
            .Select(device => new OutputSettings(device.Id, device.Name))
            .ToList();
        var switched = makeWindowsOutput && source.IsActive && catalog.DefaultOutputId != source.Id && SwitchWindowsOutput(source);

        // Spec 6.6: keep Windows on the source only when it is (or was just made) the Windows output. If the user asked
        // for it but it didn't happen, "Make it the Windows output" turns the switch on later.
        keepWindowsOutput = switched || catalog.DefaultOutputId == source.Id;
        keepWaitsForSource = makeWindowsOutput && !keepWindowsOutput;
        firstRun = false;
        resumeSharing = true;
        router.Configure(new SavedDevice(source.Id, source.Name), outputs);
        router.Start();
    });

    private DeviceInfo? Device(string deviceId) => catalog.Devices.FirstOrDefault(device => device.Id == deviceId);

    /// <summary>
    /// The switch no longer waits for the source to become the Windows output. Its notice, if still showing, would now
    /// be wrong: it shrinks to the removal sentence it carried, or goes.
    /// </summary>
    private void StopKeepWaiting()
    {
        keepWaitsForSource = false;
        if (notice?.Id == keepNoticeId)
        {
            notice = keepNoticeRemoval is { } removal ? notice with { Text = removal } : null;
        }
    }

    /// <summary>False when Windows refused; the notice says so, until a switch works or something newer replaces it.</summary>
    private bool SwitchWindowsOutput(DeviceInfo device)
    {
        try
        {
            defaultOutputSetter.SetDefault(device.Id);
            log.Info($"Made {DeviceName(device.Id)} the Windows output");
            if (notice?.Id == switchNoticeId)
            {
                notice = null;
            }

            return true;
        }
        catch (Exception ex)
        {
            log.Error($"Couldn't make {DeviceName(device.Id)} the Windows output", ex);
            SetNotice($"Couldn't make {DeviceName(device.Id)} the Windows output: {ex.Message}");
            switchNoticeId = lastNoticeId;
            Refresh();
            return false;
        }
    }
}
