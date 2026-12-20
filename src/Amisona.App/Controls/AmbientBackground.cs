using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Amisona.App.Motion;
using Amisona.App.Theme;

namespace Amisona.App.Controls;

/// <summary>
/// The window's background (addendum 2.4): the base colour with its colour fields drifting slowly, the signal field
/// while sound flows, and the soft light of click pulses and the start bloom, all behind the glass. While sharing is
/// off the fields fade to 60 %. Without motion it draws a still frame and makes no pulses. In a high-contrast theme
/// (no palette) it's the plain window colour. The clock and policy are read when it loads, so
/// <c>MotionKit.Clock</c> and <c>Policy</c> must be set on the window before it shows (the window does, in its constructor).
/// </summary>
public sealed class AmbientBackground : FrameworkElement
{
    /// <summary>The <see cref="EmberPalette"/> to draw (an object, so XAML can set it from a resource); null in high contrast.</summary>
    public static readonly DependencyProperty PaletteProperty = DependencyProperty.Register(
        nameof(Palette), typeof(object), typeof(AmbientBackground), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnPaletteChanged));

    public static readonly DependencyProperty IsSharingProperty = DependencyProperty.Register(
        nameof(IsSharing), typeof(bool), typeof(AmbientBackground), new PropertyMetadata(false, OnStrengthChanged));

    public static readonly DependencyProperty IsFlowingProperty = DependencyProperty.Register(
        nameof(IsFlowing), typeof(bool), typeof(AmbientBackground), new PropertyMetadata(false, OnStrengthChanged));

    /// <summary>The colour fields' strength: 1 while sharing, 0.6 while not; animated between.</summary>
    private static readonly DependencyProperty FieldStrengthProperty = DependencyProperty.Register(
        "FieldStrength", typeof(double), typeof(AmbientBackground), new FrameworkPropertyMetadata(EmberPalette.StoppedFieldStrength, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The signal field's strength: 1 while sound flows, 0 otherwise; animated between.</summary>
    private static readonly DependencyProperty SignalStrengthProperty = DependencyProperty.Register(
        "SignalStrength", typeof(double), typeof(AmbientBackground), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How far the crossfade from the last palette to this one has gone, 0 to 1.</summary>
    private static readonly DependencyProperty PaletteMixProperty = DependencyProperty.Register(
        "PaletteMix", typeof(double), typeof(AmbientBackground), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Duration StrengthChange = new(TimeSpan.FromSeconds(1.2));
    private static readonly TimeSpan PulseLength = TimeSpan.FromMilliseconds(900);
    private static readonly TimeSpan BloomLength = TimeSpan.FromMilliseconds(1700);
    private const double PulseDiameter = 300;
    private const double BloomDiameter = 760;

    private readonly List<Light> lights = [];
    private EmberPalette? previous;
    private AmbientClock? clock;

    public AmbientBackground()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => Attach(MotionKit.GetClock(this));
        Unloaded += (_, _) => Attach(null);
    }

    public object? Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    public bool IsSharing
    {
        get => (bool)GetValue(IsSharingProperty);
        set => SetValue(IsSharingProperty, value);
    }

    public bool IsFlowing
    {
        get => (bool)GetValue(IsFlowingProperty);
        set => SetValue(IsFlowingProperty, value);
    }

    /// <summary>A click: a soft pulse of accent light from <paramref name="at"/>, behind the glass.</summary>
    public void Pulse(Point at) => AddLight(at, PulseDiameter, PulseLength, palette => palette.ClickPulsePeak);

    /// <summary>Sharing started: a slower, wider bloom of accent light from <paramref name="at"/> (the halo button).</summary>
    public void Bloom(Point at) => AddLight(at, BloomDiameter, BloomLength, palette => palette.BloomPeak);

    /// <summary>How much of a light's life it takes to swell to its strength: about 90 ms for a click's pulse.</summary>
    internal const double LightAttack = 0.1;

    /// <summary>
    /// A light's strength at its centre, <paramref name="progress"/> of the way through its life: it swells to the cap
    /// over the first tenth, then fades out, never brighter than the contrast test allows. The swell also keeps the
    /// lights' shared cap (<see cref="Capped"/>) from dimming the others in a single frame when a new light starts.
    /// </summary>
    internal static double LightStrength(double peak, double progress)
    {
        var at = Math.Clamp(progress, 0, 1);
        return at < LightAttack ? peak * at / LightAttack : peak * (1 - at) / (1 - LightAttack);
    }

    /// <summary>
    /// The lights' strengths as drawn. Lights overlap, so while several are alive (quick clicks, or a click's pulse
    /// under the start bloom) they're scaled down together to add up to no more than <paramref name="cap"/>: no point
    /// is ever lit more than the strongest single light, which is what the contrast test covers.
    /// </summary>
    internal static double[] Capped(IReadOnlyList<double> strengths, double cap)
    {
        var total = strengths.Sum();
        var scale = total > cap ? cap / total : 1;
        return [.. strengths.Select(strength => strength * scale)];
    }

    /// <summary>A light's size, as a share of its full diameter: it grows quickly from 15 %, then slows.</summary>
    internal static double LightSize(double progress) => 0.15 + 0.85 * MotionTimings.Out.Ease(Math.Clamp(progress, 0, 1));

    /// <summary>Where the drift is drawn without motion: halfway, so the still frame is the drift's middle.</summary>
    internal const double StillPhase = 0.5;

    /// <summary>The lights alive now, for tests.</summary>
    internal int LightCount => lights.Count;

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = new Size(ActualWidth, ActualHeight);
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        if (Palette is not EmberPalette palette)
        {
            drawingContext.DrawRectangle(SystemColors.WindowBrush, null, new Rect(size));
            return;
        }

        var moving = clock?.Policy.AnimationsAllowed == true;
        var now = clock?.Now ?? TimeSpan.Zero;
        var mix = (double)GetValue(PaletteMixProperty);
        if (previous is not null && mix < 1)
        {
            DrawFields(drawingContext, previous, size, now, moving);
            drawingContext.PushOpacity(mix);
            DrawFields(drawingContext, palette, size, now, moving);
            drawingContext.Pop();
        }
        else
        {
            DrawFields(drawingContext, palette, size, now, moving);
        }

        DrawLights(drawingContext, palette, now);
    }

    private static void OnPaletteChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var background = (AmbientBackground)d;
        background.previous = e.OldValue as EmberPalette;
        if (background.previous is not null && e.NewValue is EmberPalette && background.Moving())
        {
            background.BeginAnimation(PaletteMixProperty, new DoubleAnimation(0, 1, MotionTimings.PaletteChange) { EasingFunction = MotionTimings.Out });
        }
        else
        {
            background.BeginAnimation(PaletteMixProperty, null);
            background.SetValue(PaletteMixProperty, 1.0);
        }
    }

    private static void OnStrengthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((AmbientBackground)d).UpdateStrengths(animate: true);

    private bool Moving() => clock?.Policy.AnimationsAllowed == true;

    private void UpdateStrengths(bool animate)
    {
        Fade(FieldStrengthProperty, IsSharing ? 1 : EmberPalette.StoppedFieldStrength, animate);
        Fade(SignalStrengthProperty, IsFlowing ? 1 : 0, animate);
    }

    private void Fade(DependencyProperty property, double to, bool animate)
    {
        if (animate && Moving())
        {
            BeginAnimation(property, new DoubleAnimation(to, StrengthChange) { EasingFunction = MotionTimings.Out });
        }
        else
        {
            BeginAnimation(property, null);
            SetValue(property, to);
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
            clock.Tick += OnTick;
            clock.PolicyChanged += OnPolicyChanged;
        }

        UpdateStrengths(animate: false);
        InvalidateVisual();
    }

    private void OnTick(object? sender, EventArgs e) => InvalidateVisual();

    /// <summary>Motion went off (or on): drop the lights and draw the still frame.</summary>
    private void OnPolicyChanged(object? sender, EventArgs e)
    {
        lights.Clear();
        UpdateStrengths(animate: false);
        InvalidateVisual();
    }

    private void AddLight(Point at, double diameter, TimeSpan length, Func<EmberPalette, double> peak)
    {
        if (!Moving() || Palette is not EmberPalette palette || clock is null)
        {
            return;
        }

        lights.Add(new Light(at, diameter, clock.Now, length, peak(palette)));
        InvalidateVisual();
    }

    private void DrawFields(DrawingContext context, EmberPalette palette, Size size, TimeSpan now, bool moving)
    {
        context.DrawRectangle(new SolidColorBrush(palette.Base), null, new Rect(size));
        var strength = (double)GetValue(FieldStrengthProperty);
        var signal = (double)GetValue(SignalStrengthProperty);
        foreach (var field in palette.Fields)
        {
            var opacity = field.OnlyWhileFlowing ? signal : strength;
            if (opacity <= 0)
            {
                continue;
            }

            var (centre, radius) = field.At(moving ? field.PhaseAt(now) : StillPhase, size);
            DrawGlow(context, field.Color, field.Peak * opacity, centre, radius);
        }
    }

    private void DrawLights(DrawingContext context, EmberPalette palette, TimeSpan now)
    {
        lights.RemoveAll(light => now - light.Start >= light.Length);
        var accent = palette["AppAccentBrush"];
        var progress = lights.Select(light => (now - light.Start) / light.Length).ToList();
        var strengths = Capped([.. lights.Select((light, i) => LightStrength(light.Peak, progress[i]))], Math.Max(palette.ClickPulsePeak, palette.BloomPeak));
        for (var i = 0; i < lights.Count; i++)
        {
            DrawGlow(context, accent, strengths[i], lights[i].At, lights[i].Diameter / 2 * LightSize(progress[i]));
        }
    }

    /// <summary>A disc that fades from <paramref name="opacity"/> at its centre to nothing at its edge.</summary>
    private static void DrawGlow(DrawingContext context, Color color, double opacity, Point centre, double radius)
    {
        var inner = Color.FromArgb((byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255), color.R, color.G, color.B);
        var brush = new RadialGradientBrush(inner, Color.FromArgb(0, color.R, color.G, color.B));
        brush.Freeze();
        context.DrawEllipse(brush, null, centre, radius, radius);
    }

    private readonly record struct Light(Point At, double Diameter, TimeSpan Start, TimeSpan Length, double Peak);
}
