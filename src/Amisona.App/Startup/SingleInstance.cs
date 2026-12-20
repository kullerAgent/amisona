using System.Runtime.InteropServices;

namespace Amisona.App.Startup;

/// <summary>
/// One copy of the app at a time (spec 6.8). The first copy owns a named event and waits on it; a second launch
/// signals it and exits, and the first copy brings its window to the front.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const int AnyProcess = -1; // ASFW_ANY

    private readonly EventWaitHandle signal;
    private readonly ManualResetEvent stop = new(false);
    private readonly Thread listener;

    private SingleInstance(EventWaitHandle signal, Action onActivate)
    {
        this.signal = signal;
        listener = new Thread(() => Listen(onActivate)) { IsBackground = true, Name = "One copy" };
        listener.Start();
    }

    /// <summary>
    /// Claims <paramref name="name"/> for this process. Null when another copy has it, and this one should exit; with
    /// <paramref name="activateExisting"/>, that copy has been asked to show its window, unless Windows doesn't let this
    /// process reach it (it runs as administrator and this one doesn't). A launch at sign-in (with --minimized) passes
    /// false: the running copy stays as it is. <paramref name="onActivate"/> runs on a thread-pool thread.
    /// </summary>
    public static SingleInstance? TryClaim(string name, Action onActivate, bool activateExisting = true)
    {
        EventWaitHandle signal;
        bool createdNew;
        try
        {
            signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out createdNew);
        }
        catch (UnauthorizedAccessException)
        {
            // The name exists, but this process may not open it, so another copy has it.
            return null;
        }

        if (createdNew)
        {
            return new SingleInstance(signal, onActivate);
        }

        if (activateExisting)
        {
            // Windows only lets the process the user just started bring a window to the front; pass that on.
            AllowSetForegroundWindow(AnyProcess);
            signal.Set();
        }

        signal.Dispose();
        return null;
    }

    /// <summary>The name is free once this returns. Calling it again does nothing.</summary>
    public void Dispose()
    {
        if (signal.SafeWaitHandle.IsClosed)
        {
            return;
        }

        // Windows keeps the name while any thread still waits on the event, so the wait must end first. The thread
        // pool's own waits can't promise that: they may hold the event a moment longer, even after Unregister.
        stop.Set();
        listener.Join();
        signal.Dispose();
        stop.Dispose();
    }

    private void Listen(Action onActivate)
    {
        WaitHandle[] handles = [stop, signal];
        while (WaitHandle.WaitAny(handles) != 0)
        {
            // Not on this thread: Dispose waits for it, and must never wait for onActivate.
            ThreadPool.QueueUserWorkItem(_ => onActivate());
        }
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
