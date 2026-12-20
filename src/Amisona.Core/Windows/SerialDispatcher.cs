using System.Collections.Concurrent;
using Amisona.Core.Engine;

namespace Amisona.Core.Windows;

/// <summary>The engine thread: runs posted work one item at a time, in order.</summary>
public sealed class SerialDispatcher : IEngineDispatcher, IDisposable
{
    private readonly BlockingCollection<Action> queue = new();
    private readonly HashSet<Timer> timers = [];
    private readonly Action<Exception> onError;
    private readonly Thread thread;

    public SerialDispatcher(Action<Exception>? onError = null)
    {
        this.onError = onError ?? (_ => { });
        thread = new Thread(Run) { IsBackground = true, Name = "Amisona engine" };
        thread.Start();
    }

    public bool IsEngineThread => Thread.CurrentThread == thread;

    public void Post(Action action) => TryPost(action);

    public void Schedule(TimeSpan delay, Action action)
    {
        // A delay that is already negative means "due now". Timer.Change would throw for it (and treat -1 ms as never).
        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        Timer? timer = null;
        timer = new Timer(_ =>
        {
            lock (timers)
            {
                timers.Remove(timer!);
            }

            timer!.Dispose();
            Post(action);
        });

        // Pending timers are tracked so Dispose can cancel them.
        lock (timers)
        {
            timers.Add(timer);
        }

        timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Runs a function on the engine thread and waits for its result (for setup and status snapshots).
    /// Never call it from an audio thread or from a thread the engine waits on: that deadlocks.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The dispatcher was disposed.</exception>
    public T Invoke<T>(Func<T> function)
    {
        if (IsEngineThread)
        {
            return function();
        }

        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var posted = TryPost(() =>
        {
            try
            {
                result.SetResult(function());
            }
            catch (Exception ex)
            {
                result.SetException(ex);
            }
        });
        if (!posted)
        {
            throw new ObjectDisposedException(nameof(SerialDispatcher));
        }

        return result.Task.GetAwaiter().GetResult();
    }

    public void Invoke(Action action) => Invoke(() =>
    {
        action();
        return 0;
    });

    /// <summary>
    /// Stops the engine thread. Work queued before Dispose still runs (Dispose waits up to 2 s for it); scheduled work
    /// that hasn't fired yet is cancelled, and later posts are dropped.
    /// </summary>
    public void Dispose()
    {
        lock (timers)
        {
            foreach (var timer in timers)
            {
                timer.Dispose();
            }

            timers.Clear();
        }

        queue.CompleteAdding();
        if (!IsEngineThread)
        {
            thread.Join(TimeSpan.FromSeconds(2));
        }
    }

    /// <summary>False once disposed: late work from device callbacks is dropped.</summary>
    private bool TryPost(Action action)
    {
        try
        {
            queue.Add(action);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private void Run()
    {
        foreach (var action in queue.GetConsumingEnumerable())
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                try
                {
                    onError(ex);
                }
                catch
                {
                    // The error sink must never kill the engine thread.
                }
            }
        }
    }
}
