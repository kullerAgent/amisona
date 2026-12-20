using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Amisona.App.Motion;

/// <summary>
/// Windows' "Animation effects" setting (<see cref="SystemParameters.ClientAreaAnimation"/>), followed live. The tray
/// menu uses it alone: it usually opens while the window is hidden (addendum 2.5).
/// </summary>
public sealed class SystemMotionPolicy : IMotionPolicy, IDisposable
{
    private readonly Func<bool> read;
    private readonly Dispatcher dispatcher;
    private readonly bool listening;
    private bool allowed;
    private bool disposed;

    public SystemMotionPolicy()
        : this(() => SystemParameters.ClientAreaAnimation, listen: true)
    {
    }

    /// <summary>For tests: reads the setting from <paramref name="read"/> and listens to nothing.</summary>
    internal SystemMotionPolicy(Func<bool> read, bool listen = false)
    {
        this.read = read;
        dispatcher = Dispatcher.CurrentDispatcher;
        allowed = read();
        listening = listen;
        if (listen)
        {
            SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }
    }

    public bool AnimationsAllowed => allowed;

    public event EventHandler? Changed;

    public void Dispose()
    {
        disposed = true;
        if (listening)
        {
            SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        }
    }

    /// <summary>Reads the setting again; raises <see cref="Changed"/> only when it changed.</summary>
    internal void Refresh()
    {
        if (disposed)
        {
            return;
        }

        var now = read();
        if (now == allowed)
        {
            return;
        }

        allowed = now;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>WPF raises this once it has read the new setting from Windows' own message: the direct signal.</summary>
    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
        {
            Refresh();
        }
    }

    /// <summary>A fallback, a moment later; <see cref="Refresh"/> ignores it when nothing changed.</summary>
    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) =>
        dispatcher.BeginInvoke(Refresh, DispatcherPriority.Background);
}
