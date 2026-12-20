using System.Diagnostics;
using System.Windows.Threading;

namespace Amisona.App.Motion;

/// <summary>
/// One ticker for everything that moves on its own (addendum 2.5): the background's drift, the cables' light, the
/// halo rings, the breathing dot. About 30 frames a second, and only while the policy allows motion and someone
/// listens: hidden, minimised or with animation effects off, it costs nothing.
/// </summary>
public sealed class AmbientClock : IDisposable
{
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(33);

    private readonly IMotionPolicy policy;
    private readonly DispatcherTimer timer;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private EventHandler? tick;
    private bool disposed;

    public AmbientClock(IMotionPolicy policy)
    {
        this.policy = policy;
        timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = Frame };
        timer.Tick += (_, _) => tick?.Invoke(this, EventArgs.Empty);
        policy.Changed += OnPolicyChanged;
    }

    public IMotionPolicy Policy => policy;

    /// <summary>Time since the clock was made: what ambient motion is drawn from, so a late tick never slows it.</summary>
    public TimeSpan Now => clock.Elapsed;

    public bool IsRunning => timer.IsEnabled;

    /// <summary>A frame: draw again. Raised on the UI thread.</summary>
    public event EventHandler? Tick
    {
        add
        {
            tick += value;
            Update();
        }

        remove
        {
            tick -= value;
            Update();
        }
    }

    /// <summary>Raised when the policy changes, so ambient things can draw their still frame.</summary>
    public event EventHandler? PolicyChanged;

    public void Dispose()
    {
        disposed = true;
        tick = null;
        policy.Changed -= OnPolicyChanged;
        timer.Stop();
    }

    private void OnPolicyChanged(object? sender, EventArgs e)
    {
        Update();
        PolicyChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Update()
    {
        if (disposed)
        {
            return;
        }

        timer.IsEnabled = policy.AnimationsAllowed && tick is not null;
    }
}
