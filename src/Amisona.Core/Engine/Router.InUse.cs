namespace Amisona.Core.Engine;

/// <summary>
/// Addendum 4.1: a short exclusive-mode error (0x8889000A) right after a device appears is waited out with timed
/// retries after 1, 2 and 4 s, as "Connecting…", before it shows as an error.
/// </summary>
public sealed partial class Router
{
    /// <summary>The waits before the timed retries of a short exclusive-mode error.</summary>
    private static readonly TimeSpan[] InUseRetryDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)];

    /// <summary>
    /// Addendum 4.1: an exclusive-mode failure (0x8889000A) inside the settle window is waited out. The output waits
    /// as "Connecting…" and is tried again after 1, 2 and 4 s, and only the third failure shows the error. One wait
    /// runs at a time; a start that isn't one of its timed retries (a device event re-resolving the output, say)
    /// doesn't count. False when the failure is a real error: outside the window, from Try again, after a wait gave up on
    /// this endpoint, or the last retry.
    /// </summary>
    private bool WaitOutInUse(OutputSlot slot, IAudioOutput output, out TimeSpan? retryIn)
    {
        retryIn = null;
        if (slot.InUseRetriesMade is int made)
        {
            if (slot.RunningInUseRetry && made >= InUseRetryDelays.Length)
            {
                EndInUseWait(slot);
                slot.GaveUpOn = output.DeviceId;
                return false;
            }

            ToWaiting(slot);
            if (slot.RunningInUseRetry)
            {
                retryIn = ScheduleInUseRetry(slot);
            }

            return true;
        }

        // A wait that gave up on this endpoint shows the error again, as Try again does, until something new happens.
        if (slot.RunningTryAgain || slot.GaveUpOn == output.DeviceId || !settle.IsOpen(slot.Key, output.DeviceId))
        {
            return false;
        }

        slot.InUseRetriesMade = 0;
        ToWaiting(slot);
        retryIn = ScheduleInUseRetry(slot);
        return true;
    }

    private TimeSpan ScheduleInUseRetry(OutputSlot slot)
    {
        var delay = InUseRetryDelays[slot.InUseRetriesMade!.Value];
        var generation = slot.InUseGeneration;
        dispatcher.Schedule(delay, () => RetryInUse(slot, generation));
        return delay;
    }

    private void RetryInUse(OutputSlot slot, int generation)
    {
        if (generation != slot.InUseGeneration || slot.InUseRetriesMade is not int made)
        {
            return;
        }

        if (!running || !slots.Contains(slot) || slot.State != OutputState.Waiting)
        {
            EndInUseWait(slot);
            return;
        }

        slot.InUseRetriesMade = made + 1;
        slot.RunningInUseRetry = true;
        try
        {
            Resolve(slot);
        }
        finally
        {
            slot.RunningInUseRetry = false;
        }

        Notify();
    }

    /// <summary>Ends a short exclusive-mode wait, if one runs: its pending retry does nothing.</summary>
    private static void EndInUseWait(OutputSlot slot)
    {
        slot.InUseRetriesMade = null;
        slot.InUseGeneration++;
    }
}
