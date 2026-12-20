using System.ComponentModel;
using System.Windows;

namespace Amisona.App.Motion;

/// <summary>
/// What may move on its own, the <see cref="AmbientClock"/>'s policy: what the window allows, and never in a
/// high-contrast theme, where the gradient, glows and ambient motion step back (addendum 2.4). Reveals, presses and
/// popups don't use it, so they still move in high contrast.
/// </summary>
public sealed class AmbientMotionPolicy : IMotionPolicy, IDisposable
{
    private readonly IMotionPolicy window;
    private readonly Func<bool> highContrast;
    private readonly bool listening;
    private bool allowed;
    private bool disposed;

    public AmbientMotionPolicy(IMotionPolicy window)
        : this(window, () => SystemParameters.HighContrast, listen: true)
    {
    }

    /// <summary>For tests: reads the theme from <paramref name="highContrast"/>; <see cref="Refresh"/> reads it again.</summary>
    internal AmbientMotionPolicy(IMotionPolicy window, Func<bool> highContrast, bool listen = false)
    {
        this.window = window;
        this.highContrast = highContrast;
        listening = listen;
        allowed = Read();
        window.Changed += OnWindowChanged;
        if (listen)
        {
            SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        }
    }

    public bool AnimationsAllowed => allowed;

    public event EventHandler? Changed;

    public void Dispose()
    {
        disposed = true;
        window.Changed -= OnWindowChanged;
        if (listening)
        {
            SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
        }
    }

    /// <summary>Reads both again; raises <see cref="Changed"/> only when the answer changed.</summary>
    internal void Refresh()
    {
        if (disposed)
        {
            return;
        }

        var now = Read();
        if (now == allowed)
        {
            return;
        }

        allowed = now;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private bool Read() => window.AnimationsAllowed && !highContrast();

    private void OnWindowChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>WPF raises this once it has read the new theme from Windows' own message.</summary>
    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
        {
            Refresh();
        }
    }
}
