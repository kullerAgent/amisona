using Amisona.Core.Devices;
using Amisona.Core.Engine;

namespace Amisona.Core.Hosting;

/// <summary>The log of what changed (spec 6.8; section 8: errors with device name and HRESULT), written from the snapshots.</summary>
public sealed partial class EngineHost
{
    private EngineSnapshot? lastPublished;

    /// <summary>Internal so a test can feed it snapshots the Router never produces, such as a reason that clears alone.</summary>
    internal void LogChanges(EngineSnapshot? before, EngineSnapshot after)
    {
        // At launch only a resumed sharing is worth a line.
        if (before?.Sharing != after.Sharing && (before is not null || after.Sharing))
        {
            log.Info(after.Sharing ? "Sharing started" : "Sharing stopped");
        }

        var oldSource = before?.Source;
        if (oldSource is { Status: CaptureStatus.Running }
            && (after.Source is not { Status: CaptureStatus.Running } || after.Source.DeviceId != oldSource.DeviceId))
        {
            LogCaptureEnded(oldSource);
        }

        if (after.Source is { } source)
        {
            if (oldSource is null || oldSource.Status != source.Status || oldSource.DeviceId != source.DeviceId || IsNewError(oldSource.Error, source.Error))
            {
                Write($"Source {source.Name}: {source.Status}", source.Error);
            }

            if (oldSource is not null && source.Losses > oldSource.Losses)
            {
                log.Info($"Source {source.Name}: audio lost before it could be captured (total {source.Losses})");
            }
        }

        foreach (var output in after.Outputs)
        {
            var old = before?.Outputs.FirstOrDefault(o => o.Key == output.Key);
            if (old is null || old.State != output.State || old.DeviceId != output.DeviceId || IsNewError(old.Error, output.Error))
            {
                Write($"Output {output.Name}: {output.State}", output.Error);
            }

            if (old is not null && output.Dropouts > old.Dropouts)
            {
                log.Info($"Output {output.Name}: dropout (total {output.Dropouts})");
            }
        }

        foreach (var removed in before?.Outputs.Where(o => after.Outputs.All(a => a.Key != o.Key)) ?? [])
        {
            log.Info($"Output {removed.Name}: removed");
        }
    }

    /// <summary>
    /// A reason that wasn't there before. One that only clears, with the state unchanged, adds nothing worth a line
    /// (addendum 4.3): the log said "Missing (reason)" and then "Missing" again.
    /// </summary>
    private static bool IsNewError(string? before, string? after) => after is not null && after != before;

    /// <summary>
    /// One line for every output start that failed. A "Try again" or timed retry that fails the same way changes
    /// nothing a snapshot shows, and Waiting shows no reason, so without this the log would miss them.
    /// </summary>
    private void LogOutputStartFailed(OutputStartFailure failed)
    {
        if (router.Outputs.FirstOrDefault(slot => slot.Key == failed.Key) is not { } slot)
        {
            return;
        }

        // A short exclusive-mode error (addendum 4.1) is retried on a timer although its device wasn't lost.
        var next = failed switch
        {
            { RetryIn: { } wait } => $"Trying again in {wait.TotalSeconds:0} s.",
            { RetryPending: true } => "A retry is already scheduled.",
            { Failure.DeviceLost: false } => "Press Try again.",
            _ => "Waiting for it to come back.",
        };
        log.Error($"Output {OutputName(slot)}: couldn't start: {failed.Failure.Reason.TrimEnd('.')}. {next}");
    }

    /// <summary>The output's name as the window shows it, found the way the snapshots find it.</summary>
    private string OutputName(OutputSlot slot)
    {
        var deviceId = slot.Output?.DeviceId ?? slot.Settings.Id;
        return DisplayNames.Build(catalog.Devices).TryGetValue(deviceId, out var name) ? name : UnlistedName(deviceId, slot.Settings.Name);
    }

    /// <summary>
    /// Spec 6.3's capture details, as of the last snapshot while it ran: the window shows losses, the log keeps the
    /// rest for a look after a hands-on check.
    /// </summary>
    private void LogCaptureEnded(SourceSnapshot source) =>
        log.Info($"Source {source.Name}: capture ended (losses {source.Losses}, resumes {source.Resumes}, "
            + $"Pro Audio priority {(source.ProAudioPriority ? "yes" : "no")})");

    private void Write(string message, string? error)
    {
        if (error is null)
        {
            log.Info(message);
        }
        else
        {
            log.Error($"{message} ({error})");
        }
    }
}
