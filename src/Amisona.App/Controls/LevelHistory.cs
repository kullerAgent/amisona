using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Amisona.App.Controls;

/// <summary>
/// The source's level over the last few seconds (addendum 2.1): rounded bars, newest on the right, sampled from
/// <see cref="Level"/> ten times a second. It's live data, so it keeps moving with animation effects off; it stops
/// only while it can't be seen, hidden or minimised. While nothing flows, the bars rest at their lowest in
/// <see cref="IdleBrush"/>. In a narrow window it shows only the newest bars that fit.
/// </summary>
public sealed class LevelHistory : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelHistory), new PropertyMetadata(0.0));

    public static readonly DependencyProperty IsLiveProperty = DependencyProperty.Register(
        nameof(IsLive), typeof(bool), typeof(LevelHistory), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LitBrushProperty = DependencyProperty.Register(
        nameof(LitBrush), typeof(Brush), typeof(LevelHistory), new FrameworkPropertyMetadata(Brushes.SeaGreen, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IdleBrushProperty = DependencyProperty.Register(
        nameof(IdleBrush), typeof(Brush), typeof(LevelHistory), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>About 3.4 s at ten samples a second.</summary>
    internal const int Bars = 34;

    private const double BarWidth = 4;
    private const double MinimumBar = 4;

    private readonly double[] levels = new double[Bars];
    private readonly DispatcherTimer sampler = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private Window? window;
    private int newest = -1;

    public LevelHistory()
    {
        IsHitTestVisible = false;
        sampler.Tick += (_, _) => Sample();
        IsVisibleChanged += (_, _) => UpdateSampling();
        Loaded += (_, _) => Watch(Window.GetWindow(this));
        Unloaded += (_, _) => Watch(null);
    }

    /// <summary>0–1, as the view model computes it (decibel scale).</summary>
    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public bool IsLive
    {
        get => (bool)GetValue(IsLiveProperty);
        set => SetValue(IsLiveProperty, value);
    }

    public Brush LitBrush
    {
        get => (Brush)GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }

    public Brush IdleBrush
    {
        get => (Brush)GetValue(IdleBrushProperty);
        set => SetValue(IdleBrushProperty, value);
    }

    /// <summary>The levels oldest first, as the bars show them.</summary>
    internal IReadOnlyList<double> History =>
        Enumerable.Range(1, Bars).Select(i => levels[(newest + i) % Bars]).ToList();

    /// <summary>How many bars fit in <paramref name="width"/>, at least a pixel apart: all of them, or the newest few.</summary>
    internal static int BarsThatFit(double width) =>
        Math.Clamp((int)Math.Floor((width + 1) / (BarWidth + 1)), 0, Bars);

    /// <summary>A bar's height: at least <see cref="MinimumBar"/>, at most the full height.</summary>
    internal static double BarHeight(double level, double height) =>
        Math.Max(MinimumBar, Math.Clamp(level, 0, 1) * height);

    /// <summary>Takes the current level as the newest bar.</summary>
    internal void Sample()
    {
        var level = IsLive ? Level : 0;
        var unchanged = level == 0 && levels.All(known => known == 0);
        newest = (newest + 1) % Bars;
        levels[newest] = level;
        if (!unchanged)
        {
            InvalidateVisual();
        }
    }

    /// <summary>Forgets the stored levels, so bars from before a pause don't pass for current.</summary>
    internal void Clear()
    {
        Array.Clear(levels);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var count = BarsThatFit(ActualWidth);
        if (count == 0)
        {
            return;
        }

        var gap = count > 1 ? Math.Max(1, (ActualWidth - count * BarWidth) / (count - 1)) : 0;
        var history = History;
        for (var i = 0; i < count; i++)
        {
            var height = BarHeight(IsLive ? history[Bars - count + i] : 0, ActualHeight);
            var x = i * (BarWidth + gap);
            var rect = new Rect(x, (ActualHeight - height) / 2, BarWidth, height);
            drawingContext.DrawRoundedRectangle(IsLive ? LitBrush : IdleBrush, null, rect, BarWidth / 2, BarWidth / 2);
        }
    }

    private void Watch(Window? newWindow)
    {
        if (window is not null)
        {
            window.StateChanged -= OnWindowStateChanged;
        }

        window = newWindow;
        if (window is not null)
        {
            window.StateChanged += OnWindowStateChanged;
        }

        UpdateSampling();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateSampling();

    private void UpdateSampling()
    {
        var wanted = IsVisible && window?.WindowState != WindowState.Minimized;
        if (wanted && !sampler.IsEnabled)
        {
            Clear();
        }

        sampler.IsEnabled = wanted;
    }
}
