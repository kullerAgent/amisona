using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace Amisona.App.Tests;

/// <summary>WPF needs an STA thread with a dispatcher: each test that makes WPF objects runs on one of its own.</summary>
internal static class Sta
{
    /// <summary>Runs <paramref name="test"/> on its own STA thread and rethrows whatever it throws.</summary>
    public static void Run(Action test)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    /// <summary>Lets the dispatcher run what is queued (bindings, timers, animations) for <paramref name="time"/>.</summary>
    public static void Pump(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(time, DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }
}

/// <summary>A motion policy a test can switch.</summary>
internal sealed class FakeMotionPolicy(bool allowed = true) : Amisona.App.Motion.IMotionPolicy
{
    private bool allowed = allowed;

    public bool AnimationsAllowed
    {
        get => allowed;
        set
        {
            allowed = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? Changed;
}
