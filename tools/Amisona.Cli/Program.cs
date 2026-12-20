using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Settings;
using Amisona.Core.Windows;

using var dispatcher = new SerialDispatcher(ex => Console.Error.WriteLine($"engine error: {ex.Message}"));

// Created inside the try: if the Windows Audio service is stopped this throws, and the error should print, not crash.
WasapiDeviceCatalog? catalog = null;
try
{
    catalog = dispatcher.Invoke(() => new WasapiDeviceCatalog(dispatcher));
    return args.FirstOrDefault() switch
    {
        "list" when args.Length == 1 => ListDevices(),
        "test" => TestSound(args[1..]),
        "run" => Run(args[1..]),
        _ => Usage(),
    };
}
catch (UsageException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}
catch (Exception ex)
{
    // Caught rather than left unhandled: an unhandled exception ends the process without running the cleanup below.
    Console.Error.WriteLine($"error: {ex}");
    return 1;
}
finally
{
    if (catalog is not null)
    {
        dispatcher.Invoke(catalog.Dispose);
    }
}

List<DeviceInfo> ActiveDevices() => dispatcher.Invoke(() => catalog.Devices
    .Where(d => d.IsActive)
    .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
    .ThenBy(d => d.Id, StringComparer.Ordinal)
    .ToList());

int ListDevices()
{
    var defaultId = dispatcher.Invoke(() => catalog.DefaultOutputId);
    var active = ActiveDevices();
    for (var i = 0; i < active.Count; i++)
    {
        var device = active[i];
        var mix = device.MixFormat is { } format ? $"{format.SampleRate} Hz, {format.Channels} ch" : "-";
        var mark = device.Id == defaultId ? "  [Windows output]" : "";
        var connection = device.Connection == ConnectionKind.Unknown ? "" : $", {device.Connection}";
        Console.WriteLine($"{i,3}  {device.Name}{mark}  ({device.FormFactor}, {mix}{connection})");
    }

    return 0;
}

DeviceInfo Resolve(string token)
{
    var active = ActiveDevices();
    if (int.TryParse(token, out var index))
    {
        return index >= 0 && index < active.Count
            ? active[index]
            : throw new UsageException($"No active device with index {index}. Run 'list'.");
    }

    var matches = active
        .Where(d => d.Name.Contains(token, StringComparison.OrdinalIgnoreCase) ||
                    FriendlyName.Normalize(d.Name).Contains(token, StringComparison.OrdinalIgnoreCase))
        .ToList();
    return matches.Count == 1
        ? matches[0]
        : throw new UsageException(matches.Count == 0
            ? $"No active device name contains '{token}'. Run 'list'."
            : $"'{token}' matches {matches.Count} devices; use the index from 'list'.");
}

(DeviceInfo Device, int Value) DeviceValue(string text)
{
    var split = text.LastIndexOf('=');
    if (split <= 0 || !int.TryParse(text[(split + 1)..], out var value))
    {
        throw new UsageException($"Expected <device>=<number>, got '{text}'.");
    }

    return (Resolve(text[..split]), value);
}

// Plays the test sound on one device with nothing else running, through the same output class the engine uses.
int TestSound(string[] options)
{
    if (options.Length != 1)
    {
        throw new UsageException("Usage: test <device>");
    }

    var device = Resolve(options[0]);
    var output = dispatcher.Invoke(() => new WasapiOutputFactory(catalog).Create(device));
    try
    {
        var played = dispatcher.Invoke(output.PlayTestSound);
        Console.WriteLine(played ? "played" : "failed");
        if (!played)
        {
            return 1;
        }

        // The chime (240 ms) plays on its own player, which closes itself once the chime is out; the process must
        // outlive it, including a Bluetooth device's slow start.
        Thread.Sleep(1500);
        return 0;
    }
    finally
    {
        dispatcher.Invoke(output.Dispose);
    }
}

int Run(string[] options)
{
    DeviceInfo? from = null;
    var to = new List<DeviceInfo>();
    var volumes = new Dictionary<string, int>();
    var delays = new Dictionary<string, int>();
    var testSounds = new List<(DeviceInfo Device, int Seconds)>();
    var useGuard = false;
    int? seconds = null;
    for (var i = 0; i < options.Length; i++)
    {
        var option = options[i];
        string Next() => i + 1 < options.Length ? options[++i] : throw new UsageException($"{option} needs a value.");
        switch (option)
        {
            case "--from":
                from = Resolve(Next());
                break;
            case "--to":
                to.Add(Resolve(Next()));
                break;
            case "--volume":
                {
                    var (device, value) = DeviceValue(Next());
                    volumes[device.Id] = Clamped(option, device, value, 0, 100);
                    break;
                }

            case "--delay":
                {
                    var (device, value) = DeviceValue(Next());
                    delays[device.Id] = Clamped(option, device, value, 0, 500);
                    break;
                }

            case "--test-sound":
                {
                    var (device, at) = DeviceValue(Next());
                    testSounds.Add(at >= 0 ? (device, at) : throw new UsageException("--test-sound needs <device>=<seconds>, 0 or more."));
                    break;
                }

            case "--guard":
                useGuard = true;
                break;
            case "--seconds":
                seconds = int.TryParse(Next(), out var s) && s > 0 ? s : throw new UsageException("--seconds needs a positive whole number.");
                break;
            default:
                throw new UsageException($"Unknown option '{option}'.");
        }
    }

    if (from is null || to.Count == 0)
    {
        throw new UsageException("Usage: run --from <device> --to <device> [--to <device> ...]");
    }

    if (testSounds.Select(t => t.Device).FirstOrDefault(d => to.All(o => o.Id != d.Id)) is { } stray)
    {
        throw new UsageException($"--test-sound: '{stray.Name}' isn't one of the --to devices.");
    }

    if (seconds is null && Console.IsInputRedirected)
    {
        throw new UsageException("No keyboard input available: pass --seconds N.");
    }

    DeviceInfo source = from;
    var outputs = to
        .DistinctBy(d => d.Id)
        .Select(d => new OutputSettings(d.Id, d.Name, volumes.GetValueOrDefault(d.Id, 100), delays.GetValueOrDefault(d.Id, 0)))
        .ToList();

    // The first Ctrl+C stops the run cleanly (outputs closed, Windows output left alone); a second one ends the
    // process as usual. Registered before anything starts, so there is no moment where Ctrl+C skips the cleanup.
    var stopRequested = new ManualResetEventSlim();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = !stopRequested.IsSet;
        stopRequested.Set();
    };

    var (router, guard, keys) = dispatcher.Invoke(() =>
    {
        var newRouter = new Router(catalog, new WasapiCaptureFactory(catalog), new WasapiOutputFactory(catalog), dispatcher);
        var newGuard = new OutputGuard(catalog, new PolicyConfigDefaultOutputSetter(), new SystemClock(), dispatcher)
        {
            Enabled = useGuard,
            CaptureDeviceId = source.Id,
        };

        // Raised on the engine thread, so the catalog can be read here. No device means the source itself came back.
        newGuard.Acted += movedTo =>
        {
            var what = movedTo is null
                ? "the source came back; made it the Windows output again"
                : $"Windows moved its output to {catalog.Devices.FirstOrDefault(d => d.Id == movedTo)?.Name ?? "another device"}; switched it back";
            Console.WriteLine($"{DateTime.Now:HH:mm:ss}  guard: {what}");
        };
        newGuard.Failed += reason => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  guard: couldn't switch the output back: {reason}");

        // The Router may rebind the source to a new endpoint ID (same name); the guard must follow it.
        newRouter.Changed += () => newGuard.CaptureDeviceId = newRouter.CaptureDevice?.Id ?? newGuard.CaptureDeviceId;
        newRouter.Configure(new SavedDevice(source.Id, source.Name), outputs);

        // Taken before Start: a name match can change an output's device ID later, never its key.
        var outputKeys = newRouter.Outputs.ToDictionary(slot => slot.Settings.Id, slot => slot.Key);
        newRouter.Start();
        return (newRouter, newGuard, outputKeys);
    });

    // Each test sound runs on the engine thread at its time into the run; none plays once the run has ended.
    var ended = false;
    foreach (var (device, at) in testSounds)
    {
        dispatcher.Schedule(TimeSpan.FromSeconds(at), () =>
        {
            if (!ended)
            {
                Console.WriteLine($"{DateTime.Now:HH:mm:ss}  test sound on {device.Name} ({at} s): {router.PlayTestSound(keys[device.Id])}");
            }
        });
    }

    try
    {
        Console.WriteLine(seconds is int limit ? $"Running for {limit} s (Ctrl+C stops early)." : "Press Enter or Ctrl+C to stop.");
        var stopAt = seconds is int total ? DateTime.UtcNow.AddSeconds(total) : DateTime.MaxValue;
        if (seconds is null)
        {
            _ = Task.Run(() =>
            {
                Console.ReadLine();
                stopRequested.Set();
            });
        }

        var driftAverages = new Dictionary<string, (double Sum, int Count)>();
        var captureSeen = new CaptureSeen();
        while (DateTime.UtcNow < stopAt && !stopRequested.Wait(TimeSpan.FromSeconds(2)))
        {
            foreach (var line in dispatcher.Invoke(() => StatusLines(router, driftAverages, captureSeen)))
            {
                Console.WriteLine(line);
            }
        }
    }
    finally
    {
        // Always before the catalog goes (the caller disposes it), and on the engine thread like everything else.
        dispatcher.Invoke(() =>
        {
            ended = true;
            guard.Dispose();
            router.Dispose();
        });
    }

    return 0;
}

static int Clamped(string option, DeviceInfo device, int value, int min, int max)
{
    var clamped = Math.Clamp(value, min, max);
    if (clamped != value)
    {
        Console.Error.WriteLine($"warning: {option} {value} for {device.Name} is outside {min}-{max}; clamped to {clamped}.");
    }

    return clamped;
}

// Single drift readings swing by about ±2 000 ppm around the true value, so the status shows their average since start.
static List<string> StatusLines(Router router, Dictionary<string, (double Sum, int Count)> driftAverages, CaptureSeen captureSeen)
{
    var now = DateTime.Now.ToString("HH:mm:ss");
    var lines = CaptureEventLines(router, captureSeen, now);
    var running = router.CaptureStatus == CaptureStatus.Running;
    var captureCounts = running ? $" (lost {router.CaptureLosses}, resumes after silence {router.CaptureResumes})" : "";
    var captureError = router.CaptureError is { } error ? $" ({error})" : "";
    lines.Add($"{now}  capture: {router.CaptureStatus}{captureCounts}{captureError}");
    foreach (var slot in router.Outputs)
    {
        var stats = "";
        if (slot.Output?.Stats is { } s)
        {
            var (sum, count) = driftAverages.GetValueOrDefault(slot.Settings.Id);
            sum += (s.Correction - 1) * 1_000_000;
            count++;
            driftAverages[slot.Settings.Id] = (sum, count);
            stats = $"buffer {s.FillMilliseconds,4:0} ms (avg {s.SmoothedFillMilliseconds,4:0}), drift avg {sum / count,6:0} ppm, underruns {s.Underruns} (dropouts {s.Dropouts}), overruns {s.Overruns}";
        }

        var slotError = slot.Error is { } reason ? $" ({reason})" : "";
        lines.Add($"{now}  {slot.Settings.Name}: {slot.State}{slotError}  {stats}");
    }

    return lines;
}

// A line for each change since the last status, so capture losses can be lined up with output underruns. The counts
// start over with every new capture.
static List<string> CaptureEventLines(Router router, CaptureSeen seen, string now)
{
    var lines = new List<string>();
    if (router.CaptureStatus != CaptureStatus.Running)
    {
        seen.Running = false;
        seen.Losses = 0;
        seen.Resumes = 0;
        return lines;
    }

    if (!seen.Running)
    {
        seen.Running = true;
        lines.Add($"{now}  capture thread: Pro Audio priority {(router.CaptureProAudioPriority ? "yes" : "no")}");
    }

    var losses = router.CaptureLosses;
    if (losses != seen.Losses && losses > 0)
    {
        lines.Add($"{now}  capture: lost data (total {losses})");
    }

    var resumes = router.CaptureResumes;
    if (resumes != seen.Resumes && resumes > 0)
    {
        lines.Add($"{now}  capture: audio resumed after silence (total {resumes})");
    }

    seen.Losses = losses;
    seen.Resumes = resumes;
    return lines;
}

static int Usage()
{
    Console.WriteLine("""
        Usage:
          list
          test <device>
          run --from <device> --to <device> [--to <device> ...] [--volume <device>=<percent>]
              [--delay <device>=<ms>] [--test-sound <device>=<seconds>] [--guard] [--seconds N]
        <device> is an index from 'list' or part of a device name.
        test plays the test sound on one device. In a run, --test-sound plays it on one of the --to devices
        that many seconds in (repeatable). A run stops after --seconds N, on Enter, or on Ctrl+C.
        """);
    return 1;
}

/// <summary>A mistake on the command line: printed without a stack trace, exit code 2.</summary>
file sealed class UsageException(string message) : Exception(message);

/// <summary>The capture as the last status saw it; used on the engine thread only.</summary>
file sealed class CaptureSeen
{
    public bool Running { get; set; }

    public int Losses { get; set; }

    public int Resumes { get; set; }
}
