using System.Windows;

namespace Amisona.App.Motion;

/// <summary>
/// Everything in the window moves only with Windows' animation effects on, and only while the window shows: hidden in
/// the tray or minimised, nothing in it animates (addendum 2.5).
/// </summary>
public sealed class WindowMotionPolicy : IMotionPolicy, IDisposable
{
    private readonly IMotionPolicy system;
    private readonly Window window;
    private bool allowed;

    public WindowMotionPolicy(IMotionPolicy system, Window window)
    {
        this.system = system;
        this.window = window;
        allowed = Read();
        system.Changed += OnSystemChanged;
        window.IsVisibleChanged += OnVisibleChanged;
        window.StateChanged += OnStateChanged;
    }

    public bool AnimationsAllowed => allowed;

    public event EventHandler? Changed;

    public void Dispose()
    {
        system.Changed -= OnSystemChanged;
        window.IsVisibleChanged -= OnVisibleChanged;
        window.StateChanged -= OnStateChanged;
    }

    internal static bool Allows(bool setting, bool visible, WindowState state) =>
        setting && visible && state != WindowState.Minimized;

    private bool Read() => Allows(system.AnimationsAllowed, window.IsVisible, window.WindowState);

    private void OnSystemChanged(object? sender, EventArgs e) => Refresh();

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => Refresh();

    private void OnStateChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        var now = Read();
        if (now == allowed)
        {
            return;
        }

        allowed = now;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
