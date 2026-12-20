namespace Amisona.Core.Windows;

/// <summary>Runs a call that might hang (a driver call on a dying device) without letting it hold up the caller.</summary>
internal static class Bounded
{
    /// <summary>
    /// Runs <paramref name="action"/> on a thread of its own and waits for it at most <paramref name="timeout"/>.
    /// False when it is still running then: it is left to finish on its own. The action must not throw.
    /// <para>
    /// Not the thread pool: a call that never returns would hold a pool thread for good, and a pool short of threads
    /// starts work late, the engine's retry timers included.
    /// </para>
    /// </summary>
    public static bool Run(Action action, TimeSpan timeout)
    {
        var thread = new Thread(() => action()) { IsBackground = true, Name = "Amisona bounded call" };
        thread.Start();
        return thread.Join(timeout);
    }
}
