using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Logging;
using Amisona.Core.Settings;

namespace Amisona.Core.Hosting;

/// <summary>
/// The app's engine (spec 6.8): one Router and OutputGuard, the settings file, notices, and the snapshots the window
/// shows. Create and dispose it on the engine dispatcher. Its commands can be called from any thread: each is posted
/// to the engine dispatcher. <see cref="SnapshotPublished"/> is raised there after every change, and while sharing
/// also on a tick: ten times a second while the window shows (for the level meter and the live numbers), once a
/// second while it is hidden (so the log still hears about dropouts).
/// </summary>
public sealed partial class EngineHost : IDisposable
{
    internal static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);
    internal static readonly TimeSpan HiddenTickInterval = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private readonly IDeviceCatalog catalog;
    private readonly IDefaultOutputSetter defaultOutputSetter;
    private readonly IEngineDispatcher dispatcher;
    private readonly ISettingsStore settingsStore;
    private readonly ILog log;
    private readonly Router router;
    private readonly OutputGuard guard;
    private readonly Debouncer saves;
    private readonly Action<DeviceInfo> onDeviceChanged;
    private readonly Action<string?> onDefaultChanged;
    private readonly Action<string> onFormatChanged;

    /// <summary>False when the settings file couldn't be read: saving would overwrite the user's settings.</summary>
    private readonly bool canSave;

    /// <summary>What the settings file holds (or held when it was read).</summary>
    private AppSettings saved;
    private bool firstRun;
    private bool keepWindowsOutput;

    /// <summary>
    /// "Keep Windows on …" is off only because the source isn't the Windows output yet: picking a source that isn't
    /// turned it off, or the first run's "Make it the Windows output" didn't happen (Windows refused, or the device
    /// wasn't connected). It comes back on once the user makes the source the Windows output (spec 6.6). Not saved:
    /// after a restart the switch is just off.
    /// </summary>
    private bool keepWaitsForSource;

    /// <summary>The notice that says the switch is off.</summary>
    private int keepNoticeId;

    /// <summary>
    /// The removal sentence (spec 7) that notice also carries, if any: what it shrinks to once the switch is back on.
    /// </summary>
    private string? keepNoticeRemoval;

    /// <summary>The notice that says Windows refused a switch; a switch that works makes it wrong.</summary>
    private int switchNoticeId;
    private bool startWithWindows;
    private bool resumeSharing;
    private bool liveUpdates = true;
    private bool ticking;
    private int tickGeneration;
    private bool saveFailed;
    private int saveNoticeId;
    private bool disposed;

    /// <summary>The capture level taken at the last tick; other snapshots repeat it rather than steal the next one.</summary>
    private float peak;
    private Notice? notice;
    private int lastNoticeId;
    private CaptureStatus lastCaptureStatus = CaptureStatus.Stopped;
    private int captureNoticeId;

    public EngineHost(
        IDeviceCatalog catalog,
        IAudioCaptureFactory captureFactory,
        IAudioOutputFactory outputFactory,
        IDefaultOutputSetter defaultOutputSetter,
        IClock clock,
        IEngineDispatcher dispatcher,
        ISettingsStore settingsStore,
        ILog log)
    {
        this.catalog = catalog;
        this.defaultOutputSetter = defaultOutputSetter;
        this.dispatcher = dispatcher;
        this.settingsStore = settingsStore;
        this.log = log;
        saves = new Debouncer(dispatcher, SaveDelay);

        var read = settingsStore.Read();
        log.Info($"Settings: {read.State}");
        canSave = read.State != SettingsFileState.Unreadable;
        saved = read.Settings;
        firstRun = saved.CaptureDevice is null;
        keepWindowsOutput = saved.KeepWindowsOutput;
        startWithWindows = saved.StartWithWindows;
        resumeSharing = saved.ResumeSharing;

        // The Router first: it subscribes to the catalog first, so on a device event it rebinds the source before
        // the guard looks, and the guard follows the source's new endpoint (see Refresh).
        router = new Router(catalog, captureFactory, outputFactory, dispatcher, clock);
        guard = new OutputGuard(catalog, defaultOutputSetter, clock, dispatcher);
        router.Configure(saved.CaptureDevice, saved.Outputs);
        router.Changed += OnRouterChanged;
        router.OutputStartFailed += LogOutputStartFailed;
        guard.Acted += OnGuardActed;
        guard.Failed += OnGuardFailed;

        // The Router ignores device events while sharing is off, but the window's device lists still change, and a
        // format change shows up as an output's new sample rate.
        onDeviceChanged = _ => dispatcher.Post(Refresh);
        onDefaultChanged = _ => dispatcher.Post(Refresh);
        onFormatChanged = _ => dispatcher.Post(Refresh);
        catalog.DeviceBecameActive += onDeviceChanged;
        catalog.DeviceBecameInactive += onDeviceChanged;
        catalog.DefaultOutputChanged += onDefaultChanged;
        catalog.DeviceFormatChanged += onFormatChanged;

        if (read.State == SettingsFileState.Unreadable)
        {
            SetNotice("Couldn't read your settings file, so changes this time won't be saved. Close any program that has settings.json open, then restart Amisona.");
        }
        else if (read.State == SettingsFileState.Corrupt)
        {
            SetNotice("Your settings file was damaged, so Amisona started fresh. The old file is kept as settings.bad.json.");
        }

        if (!firstRun && resumeSharing)
        {
            router.Start();
        }

        Refresh();
    }

    /// <summary>Raised on the engine dispatcher; handlers must not block it.</summary>
    public event Action<EngineSnapshot>? SnapshotPublished;

    public void StartSharing() => Run(() =>
    {
        if (firstRun || router.IsRunning)
        {
            return;
        }

        resumeSharing = true;
        router.Start();
    });

    public void StopSharing() => Run(() =>
    {
        resumeSharing = false;

        // A source that isn't connected no longer holds anything up. Cleared first, so the snapshot the stop
        // publishes doesn't carry it.
        if (notice?.Id == captureNoticeId)
        {
            notice = null;
        }

        router.Stop();
        Refresh();
    });

    /// <summary>Publishes a snapshot now, e.g. once the window has subscribed.</summary>
    public void RequestSnapshot() => Run(Refresh);

    /// <summary>Ten snapshots a second while the window shows; one a second while it is hidden.</summary>
    public void SetLiveUpdates(bool live) => Run(() =>
    {
        if (liveUpdates == live)
        {
            return;
        }

        // The tick already scheduled keeps the old pace: drop it and start over at the new one.
        liveUpdates = live;
        tickGeneration++;
        ticking = false;
        KeepTicking();
    });

    public void DismissNotice(int noticeId) => Run(() =>
    {
        if (notice?.Id == noticeId)
        {
            notice = null;
            Refresh();
        }
    });

    /// <summary>
    /// Saves anything not saved yet and releases the engine. Sharing stops, but <see cref="AppSettings.ResumeSharing"/>
    /// keeps its value: closing the app isn't turning sharing off, so the next launch resumes it.
    /// </summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        router.Changed -= OnRouterChanged;
        router.OutputStartFailed -= LogOutputStartFailed;
        guard.Acted -= OnGuardActed;
        guard.Failed -= OnGuardFailed;
        catalog.DeviceBecameActive -= onDeviceChanged;
        catalog.DeviceBecameInactive -= onDeviceChanged;
        catalog.DefaultOutputChanged -= onDefaultChanged;
        catalog.DeviceFormatChanged -= onFormatChanged;
        SaveNow();
        if (lastPublished?.Source is { Status: CaptureStatus.Running } source)
        {
            LogCaptureEnded(source);
        }

        guard.Dispose();
        router.Dispose();
    }

    /// <summary>Posts work to the engine dispatcher; nothing runs once the host is disposed.</summary>
    private void Run(Action action) => dispatcher.Post(() =>
    {
        if (!disposed)
        {
            action();
        }
    });

    private void OnRouterChanged()
    {
        // The notice first, so the snapshot Refresh publishes already carries it.
        NoticeCaptureChange();
        Refresh();
    }

    /// <summary>After any change: the guard follows the source, settings are saved, and the window hears about it.</summary>
    private void Refresh()
    {
        if (disposed)
        {
            return;
        }

        // Spec 6.6: the guard only acts while sharing. It follows the source: when the Router rebinds it to another
        // endpoint of the same device, and when the user picks another source (one that isn't the Windows output
        // turns the switch off first; see SetSource).
        guard.Enabled = keepWindowsOutput && router.IsRunning;
        guard.CaptureDeviceId = router.CaptureDevice?.Id;
        SaveSoon();
        Publish();
        KeepTicking();
    }

    private void SetNotice(string text)
    {
        notice = new Notice(++lastNoticeId, text);
        log.Info($"Notice: {text}");
    }

    private void ShowNotice(string text)
    {
        SetNotice(text);
        Refresh();
    }

    /// <summary>
    /// The source stopped delivering while sharing: say why; the outputs are paused meanwhile. The cause can show only
    /// later (a device's fault and its unplug event come in either order), so while the notice stands it follows the
    /// cause, keeping its ID. It goes once the source runs again, unless something newer replaced it.
    /// </summary>
    private void NoticeCaptureChange()
    {
        var status = router.CaptureStatus;
        if (router.IsRunning && status == CaptureStatus.Missing)
        {
            var text = router.CaptureError is { } error && SourceEndpoint() is { IsActive: true }
                ? $"Can't get sound from {SourceName()}: {error.TrimEnd('.')}. Trying again."
                : $"{SourceName()} isn't connected. Sharing resumes when it's back.";
            if (lastCaptureStatus == CaptureStatus.Running)
            {
                SetNotice(text);
                captureNoticeId = lastNoticeId;
            }
            else if (notice is { } current && current.Id == captureNoticeId && current.Text != text)
            {
                notice = current with { Text = text };
                log.Info($"Notice: {text}");
            }
        }
        else if (status == CaptureStatus.Running && notice?.Id == captureNoticeId)
        {
            notice = null;
        }

        lastCaptureStatus = status;
    }

    private void OnGuardActed(string? movedTo)
    {
        var source = SourceName();
        ShowNotice(movedTo is null
            ? $"{source} is back, so it's the Windows output again."
            : $"Windows switched its output to {DeviceName(movedTo)} when it connected. Moved it back to {source}.");
    }

    private void OnGuardFailed(string reason)
    {
        log.Error($"Couldn't switch the Windows output back: {reason}");
        ShowNotice($"Couldn't move the Windows output back to {SourceName()}: {reason}");
    }

    /// <summary>Saves after changes have stopped for <see cref="SaveDelay"/>, so a slider drag is one write.</summary>
    private void SaveSoon()
    {
        if (canSave && !firstRun && !SameSettings(CurrentSettings(), saved))
        {
            saves.Push("settings", () =>
            {
                if (!disposed)
                {
                    SaveNow();
                }
            });
        }
    }

    private void SaveNow()
    {
        var current = CurrentSettings();
        if (!canSave || firstRun || SameSettings(current, saved))
        {
            return;
        }

        if (settingsStore.Save(current))
        {
            saved = current;
            saveFailed = false;

            // A save that works makes the failure's notice wrong, unless something newer replaced it.
            if (notice?.Id == saveNoticeId)
            {
                notice = null;
                if (!disposed)
                {
                    Publish();
                }
            }
        }
        else if (!saveFailed)
        {
            saveFailed = true;
            log.Error("Couldn't save settings");
            SetNotice("Couldn't save your settings. Check that settings.json isn't open in another program.");
            saveNoticeId = lastNoticeId;
            if (!disposed)
            {
                Publish(); // the save runs after the change was published: show the notice now
            }
        }
    }

    /// <summary>The Router updates endpoint IDs when it rebinds a device, so its outputs and source are the truth.</summary>
    private AppSettings CurrentSettings() => saved with
    {
        CaptureDevice = router.CaptureDevice,
        Outputs = router.Outputs.Select(slot => slot.Settings).ToList(),
        KeepWindowsOutput = keepWindowsOutput,
        StartWithWindows = startWithWindows,
        ResumeSharing = resumeSharing,
    };

    /// <summary>Field by field: the record's own equality compares the outputs list by reference.</summary>
    private static bool SameSettings(AppSettings a, AppSettings b) =>
        a.Version == b.Version
        && Equals(a.CaptureDevice, b.CaptureDevice)
        && a.Outputs.SequenceEqual(b.Outputs)
        && a.KeepWindowsOutput == b.KeepWindowsOutput
        && a.StartWithWindows == b.StartWithWindows
        && a.ResumeSharing == b.ResumeSharing;

    private void KeepTicking()
    {
        if (ticking || disposed || !router.IsRunning)
        {
            return;
        }

        ticking = true;
        var generation = tickGeneration;
        dispatcher.Schedule(liveUpdates ? TickInterval : HiddenTickInterval, () =>
        {
            if (generation != tickGeneration)
            {
                return;
            }

            ticking = false;
            if (!disposed && router.IsRunning)
            {
                peak = router.TakeCapturePeak();
                Publish();
                KeepTicking();
            }
        });
    }

    private void Publish()
    {
        var snapshot = BuildSnapshot();
        LogChanges(lastPublished, snapshot);
        lastPublished = snapshot;
        SnapshotPublished?.Invoke(snapshot);
    }

    /// <summary>The endpoint the source uses, or would use, as the Router finds it (spec 6.2).</summary>
    private DeviceInfo? SourceEndpoint() => router.CaptureEndpoint;

    private string SourceName() =>
        SourceEndpoint() is { } endpoint
            ? DeviceName(endpoint.Id)
            : router.CaptureDevice is { } device ? UnlistedName(device.Id, device.Name) : "the source";

    /// <summary>
    /// A device Windows doesn't list (anymore) gets its name by the same rule as the listed ones, so it can't take a
    /// name a listed device already shows.
    /// </summary>
    private string UnlistedName(string deviceId, string savedName) =>
        DisplayNames.Build([.. catalog.Devices, new DeviceInfo(deviceId, savedName, EndpointState.Unplugged)])[deviceId];

    private string DeviceName(string deviceId)
    {
        var names = DisplayNames.Build(catalog.Devices);
        return names.TryGetValue(deviceId, out var name) ? name : "another device";
    }

    private EngineSnapshot BuildSnapshot()
    {
        var devices = catalog.Devices;
        var names = DisplayNames.Build(devices);
        string NameOf(string deviceId, string savedName) => names.TryGetValue(deviceId, out var name) ? name : UnlistedName(deviceId, savedName);
        ListedDevice Listed(DeviceInfo device) => new(device, NameOf(device.Id, device.Name));

        SourceSnapshot? source = null;
        if (router.CaptureDevice is { } capture)
        {
            var endpoint = SourceEndpoint();
            var deviceId = endpoint?.Id ?? capture.Id;
            if (router.CaptureStatus != CaptureStatus.Running)
            {
                peak = 0;
            }

            source = new SourceSnapshot(
                deviceId,
                NameOf(deviceId, capture.Name),
                router.CaptureStatus,
                router.CaptureError,
                endpoint is not null && endpoint.Id == catalog.DefaultOutputId,
                peak,
                router.CaptureLosses,
                router.CaptureResumes,
                router.CaptureProAudioPriority);
        }

        var outputs = router.Outputs.Select(slot =>
        {
            var deviceId = slot.Output?.DeviceId ?? slot.Settings.Id;
            var device = devices.FirstOrDefault(d => d.Id == deviceId);
            var stats = slot.Output?.Stats;
            return new OutputSnapshot(
                slot.Key,
                deviceId,
                NameOf(deviceId, slot.Settings.Name),
                slot.Settings.Name,
                slot.Settings.Volume,
                slot.Settings.DelayMs,
                slot.State,
                slot.Error,
                slot.IsCaptureDevice,
                slot.Candidates.Select(Listed).ToList(),
                device?.Connection ?? ConnectionKind.Unknown,
                device?.MixFormat?.SampleRate,
                stats?.Dropouts ?? 0,
                slot.State == OutputState.Playing && stats is { } playing ? LatencyEstimate.Milliseconds(playing, slot.Settings.DelayMs) : null,
                slot.Connecting);
        }).ToList();

        return new EngineSnapshot(
            firstRun,
            router.IsRunning,
            source,
            outputs,
            devices.Select(Listed).OrderBy(d => d.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList(),
            catalog.DefaultOutputId,
            keepWindowsOutput,
            startWithWindows,
            notice);
    }
}
