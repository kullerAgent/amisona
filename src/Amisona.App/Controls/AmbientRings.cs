using System.Windows;
using System.Windows.Media;
using Amisona.App.Motion;

namespace Amisona.App.Controls;

public enum RingStyle
{
    /// <summary>Two rings half a cycle apart, each taking 3.6 s to leave the shape's edge and fade, so one sets out every 1.8 s: the halo button.</summary>
    Halo,

    /// <summary>A soft ring that swells and settles every 2.4 s: the status chip's dot while sound flows.</summary>
    Breathe,
}

/// <summary>
/// Ambient rings around a round button, a pill or a dot (addendum 2.5), drawn on the ambient clock. Placed over or
/// under the shape, the same size; they take no clicks. Nothing is drawn while inactive or without motion, and so
/// nothing in a high-contrast theme, where the clock's policy allows no ambient motion (addendum 2.4).
/// </summary>
public sealed class AmbientRings : FrameworkElement
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(AmbientRings), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((AmbientRings)d).UpdateTicking()));

    public static readonly DependencyProperty RingStyleProperty = DependencyProperty.Register(
        nameof(RingStyle), typeof(RingStyle), typeof(AmbientRings), new FrameworkPropertyMetadata(RingStyle.Halo, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(
        nameof(Brush), typeof(Brush), typeof(AmbientRings), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    internal static readonly TimeSpan HaloCycle = TimeSpan.FromSeconds(3.6);
    internal static readonly TimeSpan BreatheCycle = TimeSpan.FromSeconds(2.4);

    private AmbientClock? clock;

    public AmbientRings()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => Attach(MotionKit.GetClock(this));
        Unloaded += (_, _) => Attach(null);
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public RingStyle RingStyle
    {
        get => (RingStyle)GetValue(RingStyleProperty);
        set => SetValue(RingStyleProperty, value);
    }

    public Brush Brush
    {
        get => (Brush)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    /// <summary>A halo ring <paramref name="progress"/> of the way out: from 94 % of the shape to 150 %, fading out.</summary>
    internal static (double Size, double Opacity) HaloRing(double progress) =>
        (0.94 + 0.56 * progress, 0.75 * (1 - progress));

    /// <summary>How far the breathing ring reaches past the dot, in pixels: 0 to 5 and back each cycle.</summary>
    internal static double BreatheReach(TimeSpan time)
    {
        var phase = time.TotalSeconds % BreatheCycle.TotalSeconds / BreatheCycle.TotalSeconds;
        return 5 * Math.Sin(phase * Math.PI);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (!IsActive || clock is not { Policy.AnimationsAllowed: true } || ActualWidth <= 0)
        {
            return;
        }

        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        if (RingStyle == RingStyle.Breathe)
        {
            var reach = BreatheReach(clock.Now);
            drawingContext.PushOpacity(0.22);
            drawingContext.DrawEllipse(Brush, null, centre, ActualWidth / 2 + reach, ActualHeight / 2 + reach);
            drawingContext.Pop();
            return;
        }

        var pen = new Pen(Brush, 1.5);
        foreach (var offset in new[] { 0.0, 0.5 })
        {
            var progress = (clock.Now.TotalSeconds / HaloCycle.TotalSeconds + offset) % 1;
            var (size, opacity) = HaloRing(progress);
            var width = ActualWidth * size;
            var height = ActualHeight * size;
            var radius = Math.Min(width, height) / 2;
            drawingContext.PushOpacity(opacity);
            drawingContext.DrawRoundedRectangle(null, pen, new Rect(centre.X - width / 2, centre.Y - height / 2, width, height), radius, radius);
            drawingContext.Pop();
        }
    }

    private void Attach(AmbientClock? newClock)
    {
        if (clock is not null)
        {
            clock.Tick -= OnTick;
            clock.PolicyChanged -= OnPolicyChanged;
        }

        clock = newClock;
        if (clock is not null)
        {
            clock.PolicyChanged += OnPolicyChanged;
        }

        UpdateTicking();
    }

    private void UpdateTicking()
    {
        if (clock is null)
        {
            return;
        }

        clock.Tick -= OnTick;
        if (IsActive)
        {
            clock.Tick += OnTick;
        }

        InvalidateVisual();
    }

    private void OnTick(object? sender, EventArgs e) => InvalidateVisual();

    private void OnPolicyChanged(object? sender, EventArgs e) => InvalidateVisual();
}
