namespace Amisona.App.Infrastructure;

/// <summary>
/// Hands values from the engine thread to the UI thread without a backlog (Plan 2's note: BeginInvoke, never
/// Invoke). While one hand-over waits, newer values replace the waiting one instead of queueing behind it, so a busy
/// UI thread only ever gets the latest snapshot.
/// </summary>
/// <param name="post">Queues an action on the UI thread without waiting, like Dispatcher.BeginInvoke.</param>
/// <param name="apply">Runs on the UI thread with the latest value.</param>
public sealed class LatestValuePump<T>(Action<Action> post, Action<T> apply)
    where T : class
{
    private T? waiting;

    /// <summary>Any thread.</summary>
    public void Push(T value)
    {
        if (Interlocked.Exchange(ref waiting, value) is null)
        {
            post(Deliver);
        }
    }

    private void Deliver()
    {
        if (Interlocked.Exchange(ref waiting, null) is { } value)
        {
            apply(value);
        }
    }
}
