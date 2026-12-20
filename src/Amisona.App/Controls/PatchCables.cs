using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Amisona.App.Motion;

namespace Amisona.App.Controls;

/// <summary>Something whose port a cable connects to, and whether sound flows through it.</summary>
public interface ISignalEnd
{
    /// <summary>The port's element; the cable meets its centre.</summary>
    FrameworkElement Port { get; }

    bool IsFlowing { get; }
}

/// <summary>
/// The patch bay (addendum 2.1): a bus runs down from the source's port, and each output's port branches off it with
/// a rounded elbow; the Add output slot has its own idle branch at the end. While sound flows from the source to an
/// output, its branch and the bus above it are the signal colour with a soft glow and a slow travelling light;
/// otherwise they're a dotted idle line. Drawn behind the cards; it takes no clicks. Ports scrolled out of view get no
/// branch. A new branch fades in as its tile grows in. Without motion the light stands still and branches show at
/// once; in a high-contrast theme (no palette) the cables are plain lines, without glow or light (addendum 2.4).
/// </summary>
public sealed class PatchCables : FrameworkElement
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ISignalEnd), typeof(PatchCables), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OutputsProperty = DependencyProperty.Register(
        nameof(Outputs), typeof(ItemsControl), typeof(PatchCables), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SlotProperty = DependencyProperty.Register(
        nameof(Slot), typeof(ISignalEnd), typeof(PatchCables), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The scrolling area the outputs sit in: a port scrolled out of it gets no branch.</summary>
    public static readonly DependencyProperty ViewportProperty = DependencyProperty.Register(
        nameof(Viewport), typeof(FrameworkElement), typeof(PatchCables), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SignalBrushProperty = DependencyProperty.Register(
        nameof(SignalBrush), typeof(Brush), typeof(PatchCables), new FrameworkPropertyMetadata(Brushes.SeaGreen, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IdleBrushProperty = DependencyProperty.Register(
        nameof(IdleBrush), typeof(Brush), typeof(PatchCables), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The palette in use (an object, so XAML can set it from a resource); null in a high-contrast theme.</summary>
    public static readonly DependencyProperty PaletteProperty = DependencyProperty.Register(
        nameof(Palette), typeof(object), typeof(PatchCables), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How long a new branch takes to fade in: as long as its tile takes to grow in.</summary>
    internal static readonly TimeSpan BranchFade = MotionTimings.Normal.TimeSpan;

    /// <summary>How far an elbow reaches up the bus and out from it.</summary>
    internal const double Bend = 12;

    private const double Thickness = 2;

    /// <summary>The travelling light: a short bright dash every <see cref="LightPeriod"/>, moving this many pixels a second.</summary>
    private const double LightPeriod = 84;
    private const double LightSpeed = 52;

    /// <summary>A slow check for outputs starting or stopping while nothing moves (the clock is off then).</summary>
    private static readonly TimeSpan IdleCheck = TimeSpan.FromMilliseconds(250);

    private readonly DispatcherTimer idle = new() { Interval = IdleCheck };

    /// <summary>When each end's branch first showed, for its fade.</summary>
    private readonly Dictionary<ISignalEnd, TimeSpan> appeared = [];
    private AmbientClock? clock;
    private bool drewBefore;
    private bool ticking;
    private Window? window;

    /// <summary>The ports and flow states last drawn: redrawing forces a layout pass, so it only happens on a change.</summary>
    private string drawn = "";

    public PatchCables()
    {
        IsHitTestVisible = false;
        idle.Tick += (_, _) => Redraw(force: false);
        IsVisibleChanged += (_, _) => UpdateIdleCheck();
        Loaded += (_, _) =>
        {
            LayoutUpdated += OnLayoutUpdated;
            Attach(MotionKit.GetClock(this));
            Watch(Window.GetWindow(this));
            Redraw(force: false);
        };
        Unloaded += (_, _) =>
        {
            LayoutUpdated -= OnLayoutUpdated;
            Attach(null);
            Watch(null);
        };
    }

    public ISignalEnd? Source
    {
        get => (ISignalEnd?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>The output tiles; each item's view implements <see cref="ISignalEnd"/>.</summary>
    public ItemsControl? Outputs
    {
        get => (ItemsControl?)GetValue(OutputsProperty);
        set => SetValue(OutputsProperty, value);
    }

    /// <summary>The Add output slot: always plugged in, always idle.</summary>
    public ISignalEnd? Slot
    {
        get => (ISignalEnd?)GetValue(SlotProperty);
        set => SetValue(SlotProperty, value);
    }

    public FrameworkElement? Viewport
    {
        get => (FrameworkElement?)GetValue(ViewportProperty);
        set => SetValue(ViewportProperty, value);
    }

    public Brush SignalBrush
    {
        get => (Brush)GetValue(SignalBrushProperty);
        set => SetValue(SignalBrushProperty, value);
    }

    public Brush IdleBrush
    {
        get => (Brush)GetValue(IdleBrushProperty);
        set => SetValue(IdleBrushProperty, value);
    }

    public object? Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    /// <summary>A branch's opacity <paramref name="age"/> after it first showed: eased in over <see cref="BranchFade"/>.</summary>
    internal static double BranchOpacity(TimeSpan age) => MotionTimings.Out.Ease(Math.Clamp(age / BranchFade, 0, 1));

    /// <summary>An elbow: down the bus to <see cref="Bend"/> above the port, round the corner, then out to the port.</summary>
    internal static (Point Start, Point Corner, Point Turned, Point End) Elbow(double busX, Point port) =>
        (new Point(busX, port.Y - Bend), new Point(busX, port.Y), new Point(busX + Bend, port.Y), port);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Source?.Port is not { IsVisible: true } sourcePort)
        {
            return;
        }

        var top = Centre(sourcePort);
        var now = clock?.Now ?? TimeSpan.Zero;
        var moving = clock?.Policy.AnimationsAllowed == true;
        var shown = Ends().ToList();
        NoteAppearances(shown, now, moving);
        var (viewTop, viewBottom) = Visible();
        var ends = shown.Select(end => (Point: Centre(end.Port), Flowing: Source.IsFlowing && end.IsFlowing, Opacity: moving ? BranchOpacity(now - appeared[end]) : 1))
            .Where(end => end.Point.Y >= viewTop && end.Point.Y <= viewBottom)
            .ToList();
        if (ends.Count == 0)
        {
            return;
        }

        var dotted = new Pen(IdleBrush, Thickness) { DashStyle = new DashStyle([0, 3], 0), DashCap = PenLineCap.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var glow = new Pen(SignalBrush, Thickness * 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var solid = new Pen(SignalBrush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var light = new Pen(Brushes.White, Thickness) { DashStyle = new DashStyle([5 / Thickness, (LightPeriod - 5) / Thickness], LightOffset()), DashCap = PenLineCap.Round };

        // The bus: dotted all the way down, signal down to the lowest output that plays.
        var busEnd = new Point(top.X, ends[^1].Point.Y - Bend);
        drawingContext.DrawLine(dotted, top, busEnd);
        var lowestFlowing = ends.LastOrDefault(end => end.Flowing);
        var live = new List<(Geometry Geometry, double Opacity)>();
        if (lowestFlowing.Flowing)
        {
            live.Add((new LineGeometry(top, new Point(top.X, lowestFlowing.Point.Y - Bend)), 1));
        }

        foreach (var (point, flowing, opacity) in ends)
        {
            var (start, corner, turned, end) = Elbow(top.X, point);
            var figure = new PathFigure { StartPoint = start };
            figure.Segments.Add(new QuadraticBezierSegment(corner, turned, isStroked: true));
            figure.Segments.Add(new LineSegment(end, isStroked: true));
            var path = new PathGeometry([figure]);
            if (flowing)
            {
                live.Add((path, opacity));
            }
            else
            {
                Draw(drawingContext, dotted, path, opacity);
            }
        }

        var plain = Palette is null;
        if (!plain)
        {
            foreach (var (geometry, opacity) in live)
            {
                Draw(drawingContext, glow, geometry, 0.25 * opacity);
            }
        }

        foreach (var (geometry, opacity) in live)
        {
            Draw(drawingContext, solid, geometry, opacity);
        }

        if (moving && !plain)
        {
            foreach (var (geometry, opacity) in live)
            {
                Draw(drawingContext, light, geometry, 0.7 * opacity);
            }
        }
    }

    private static void Draw(DrawingContext context, Pen pen, Geometry geometry, double opacity)
    {
        context.PushOpacity(opacity);
        context.DrawGeometry(null, pen, geometry);
        context.Pop();
    }

    /// <summary>
    /// Keeps track of the ends shown. A new one starts its fade, unless it's among the first ones drawn or nothing
    /// moves: those show at once.
    /// </summary>
    private void NoteAppearances(List<ISignalEnd> shown, TimeSpan now, bool moving)
    {
        foreach (var gone in appeared.Keys.Except(shown).ToList())
        {
            appeared.Remove(gone);
        }

        foreach (var end in shown)
        {
            var fades = drewBefore && moving;
            if (appeared.TryAdd(end, fades ? now : now - BranchFade) && fades)
            {
                // OnRender runs after Redraw's UpdateTicking: make sure the clock ticks for this fade.
                Dispatcher.BeginInvoke(UpdateTicking, DispatcherPriority.Render);
            }
        }

        drewBefore = true;
    }

    private double LightOffset() =>
        clock is null ? 0 : -(clock.Now.TotalSeconds * LightSpeed % LightPeriod) / Thickness;

    private IEnumerable<ISignalEnd> Ends()
    {
        if (Outputs is { } outputs)
        {
            for (var i = 0; i < outputs.Items.Count; i++)
            {
                if (outputs.ItemContainerGenerator.ContainerFromIndex(i) is DependencyObject container
                    && FindEnd(container) is { Port.IsVisible: true } end)
                {
                    yield return end;
                }
            }
        }

        if (Slot is { Port.IsVisible: true } slot)
        {
            yield return slot;
        }
    }

    private static ISignalEnd? FindEnd(DependencyObject parent)
    {
        if (parent is ISignalEnd end)
        {
            return end;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            if (FindEnd(VisualTreeHelper.GetChild(parent, i)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The band, top to bottom in this control, where ports can be seen.</summary>
    private (double Top, double Bottom) Visible()
    {
        if (Viewport is not { IsVisible: true } viewport)
        {
            return (0, ActualHeight);
        }

        var top = viewport.TranslatePoint(new Point(0, 0), this).Y;
        return (top, top + viewport.ActualHeight);
    }

    private Point Centre(FrameworkElement port) =>
        port.TranslatePoint(new Point(port.ActualWidth / 2, port.ActualHeight / 2), this);

    private void Attach(AmbientClock? newClock)
    {
        if (clock is not null)
        {
            clock.Tick -= OnTick;
            clock.PolicyChanged -= OnPolicyChanged;
        }

        ticking = false;
        clock = newClock;
        if (clock is not null)
        {
            clock.PolicyChanged += OnPolicyChanged;
        }

        UpdateTicking();
    }

    /// <summary>The clock ticks for the cables only while sound flows or a branch fades in: still cables cost nothing.</summary>
    private void UpdateTicking()
    {
        if (clock is null)
        {
            return;
        }

        var fading = appeared.Values.Any(start => clock.Now - start < BranchFade);
        var wanted = fading || (Source?.IsFlowing == true && Ends().Any(end => end.IsFlowing));
        if (wanted == ticking)
        {
            return;
        }

        ticking = wanted;
        if (wanted)
        {
            clock.Tick += OnTick;
        }
        else
        {
            clock.Tick -= OnTick;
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

        UpdateIdleCheck();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateIdleCheck();

    /// <summary>The slow check runs only while the cables can be seen: not hidden in the tray, not minimised.</summary>
    private void UpdateIdleCheck() => idle.IsEnabled = IsVisible && window?.WindowState != WindowState.Minimized;

    private void OnTick(object? sender, EventArgs e) => Redraw(force: true);

    private void OnPolicyChanged(object? sender, EventArgs e) => Redraw(force: true);

    /// <summary>Cards move when one expands or the list scrolls; the cables follow.</summary>
    private void OnLayoutUpdated(object? sender, EventArgs e) => Redraw(force: false);

    private void Redraw(bool force)
    {
        var now = Describe();
        if (force || now != drawn)
        {
            drawn = now;
            UpdateTicking();
            InvalidateVisual();
        }
    }

    private string Describe()
    {
        if (Source?.Port is not { IsVisible: true } sourcePort)
        {
            return "";
        }

        var from = Centre(sourcePort);
        return string.Join(
            ";",
            Ends().Select(end => (Point: Centre(end.Port), end.IsFlowing))
                .Select(end => $"{end.Point.X:0},{end.Point.Y:0},{end.IsFlowing}")
                .Prepend($"{from.X:0},{from.Y:0},{Source.IsFlowing}"));
    }
}
