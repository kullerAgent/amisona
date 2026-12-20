using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Amisona.App.Motion;

namespace Amisona.App.Controls;

/// <summary>
/// An output tile's top row, which is its volume fader (addendum 2.2). The fill runs from the left edge to the volume;
/// <see cref="Control.Background"/> paints it, brightening from a quarter of its strength at the left edge to all of it
/// at the handle. The row clips itself to the tile's inner corners (<see cref="CornerRadius"/>): all four while the
/// details are closed, the top two while they're open, so the fill never pokes out of the glass, even at 100 %. Dragging across the row (past 4 px) sets the volume to the pointer's
/// place; a click without a drag, Enter or Space opens and closes the details. Arrow keys change the volume by 5, Page
/// Up and Down by 10, Home and End set 0 and 100. To screen readers it's one slider that also expands and collapses:
/// its name and status come from AutomationProperties, not from the text inside it. The row's content is the name,
/// status and number; it holds nothing a user can click or tab to, so the details (a sibling) take no drags.
/// </summary>
[TemplatePart(Name = FillPart, Type = typeof(FrameworkElement))]
[ContentProperty(nameof(Content))]
public sealed class FaderRow : RangeBase
{
    public const string FillPart = "PART_Fill";

    public static readonly DependencyProperty ContentProperty = DependencyProperty.Register(
        nameof(Content), typeof(object), typeof(FaderRow));

    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
        nameof(IsExpanded), typeof(bool), typeof(FaderRow), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnIsExpandedChanged));

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(double), typeof(FaderRow), new PropertyMetadata(0.0, (d, _) => ((FaderRow)d).UpdateClip()));

    /// <summary>How far the pointer moves before a press is a drag, not a click.</summary>
    internal const double DragThreshold = 4;

    private FrameworkElement? fill;

    /// <summary>Rounds the bottom corners once the details have collapsed.</summary>
    private DispatcherTimer? collapsed;

    /// <summary>True while that timer runs: size changes keep the bottom corners square until it fires.</summary>
    private bool closing;
    private double? pressedAt;
    private bool dragging;

    static FaderRow()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(FaderRow), new FrameworkPropertyMetadata(typeof(FaderRow)));
        FocusableProperty.OverrideMetadata(typeof(FaderRow), new FrameworkPropertyMetadata(true));
        MinimumProperty.OverrideMetadata(typeof(FaderRow), new FrameworkPropertyMetadata(0.0));
        MaximumProperty.OverrideMetadata(typeof(FaderRow), new FrameworkPropertyMetadata(100.0));
        SmallChangeProperty.OverrideMetadata(typeof(FaderRow), new FrameworkPropertyMetadata(5.0));
        LargeChangeProperty.OverrideMetadata(typeof(FaderRow), new FrameworkPropertyMetadata(10.0));
    }

    public FaderRow() => SizeChanged += (_, _) =>
    {
        UpdateFill();
        UpdateClip();
    };

    public object? Content
    {
        get => GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <summary>The tile's inner corner radius.</summary>
    public double CornerRadius
    {
        get => (double)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        fill = GetTemplateChild(FillPart) as FrameworkElement;
        UpdateFill();
    }

    /// <summary>The volume at <paramref name="x"/> across a row <paramref name="width"/> wide, in whole steps.</summary>
    internal static double ValueAt(double x, double width, double minimum, double maximum) =>
        width <= 0 ? minimum : Math.Round(minimum + Math.Clamp(x / width, 0, 1) * (maximum - minimum), MidpointRounding.AwayFromZero);

    internal void PointerDown(double x)
    {
        pressedAt = x;
        dragging = false;
    }

    internal void PointerMove(double x)
    {
        if (pressedAt is not double start)
        {
            return;
        }

        if (!dragging && Math.Abs(x - start) > DragThreshold)
        {
            dragging = true;
        }

        if (dragging)
        {
            Value = ValueAt(x, ActualWidth, Minimum, Maximum);
        }
    }

    internal void PointerUp()
    {
        if (pressedAt is not null && !dragging)
        {
            IsExpanded = !IsExpanded;
        }

        pressedAt = null;
        dragging = false;
    }

    /// <summary>The row's keys; true when the key was its own. A held Enter or Space (<paramref name="isRepeat"/>) is its own but does nothing.</summary>
    internal bool HandleKey(Key key, bool isRepeat = false)
    {
        switch (key)
        {
            case Key.Right or Key.Up:
                Value = Math.Min(Maximum, Value + SmallChange);
                return true;
            case Key.Left or Key.Down:
                Value = Math.Max(Minimum, Value - SmallChange);
                return true;
            case Key.PageUp:
                Value = Math.Min(Maximum, Value + LargeChange);
                return true;
            case Key.PageDown:
                Value = Math.Max(Minimum, Value - LargeChange);
                return true;
            case Key.Home:
                Value = Minimum;
                return true;
            case Key.End:
                Value = Maximum;
                return true;
            case Key.Enter or Key.Space:
                if (!isRepeat)
                {
                    IsExpanded = !IsExpanded;
                }

                return true;
            default:
                return false;
        }
    }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        UpdateFill();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (!CaptureMouse())
        {
            return;
        }

        PointerDown(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured)
        {
            PointerMove(e.GetPosition(this).X);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured)
        {
            // First: releasing the capture raises LostMouseCapture at once, which forgets the press.
            PointerUp();
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        pressedAt = null;
        dragging = false;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && HandleKey(e.Key, e.IsRepeat))
        {
            e.Handled = true;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FaderRowAutomationPeer(this);

    private static void OnIsExpandedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var row = (FaderRow)d;
        row.UpdateClipAfterToggle();
        if (UIElementAutomationPeer.FromElement(row) is FaderRowAutomationPeer peer)
        {
            peer.RaiseExpandedChanged((bool)e.OldValue, (bool)e.NewValue);
        }
    }

    /// <summary>
    /// The row's rounded shape. While the details are open it reaches a radius below the row, so only the top corners
    /// round off.
    /// </summary>
    private void UpdateClip()
    {
        var radius = CornerRadius;
        Clip = radius <= 0 || ActualWidth <= 0
            ? null
            : new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight + (IsExpanded || closing ? radius : 0)), radius, radius);
    }

    /// <summary>
    /// Opening squares the bottom corners at once. Closing, the details collapse over the reveal's time below the row,
    /// so the bottom corners round off only once they have.
    /// </summary>
    private void UpdateClipAfterToggle()
    {
        collapsed?.Stop();
        closing = false;
        if (IsExpanded || !IsLoaded || !MotionKit.Allowed(this))
        {
            UpdateClip();
            return;
        }

        if (collapsed is null)
        {
            collapsed = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = MotionTimings.Normal.TimeSpan };
            collapsed.Tick += (_, _) =>
            {
                collapsed.Stop();
                closing = false;
                UpdateClip();
            };
        }

        closing = true;
        collapsed.Start();
    }

    private void UpdateFill()
    {
        if (fill is not null)
        {
            var range = Maximum - Minimum;
            fill.Width = range <= 0 ? 0 : ActualWidth * (Value - Minimum) / range;
        }
    }
}

/// <summary>The fader row to screen readers: a slider with the volume, that also expands and collapses its details.</summary>
public sealed class FaderRowAutomationPeer(FaderRow owner) : RangeBaseAutomationPeer(owner), IExpandCollapseProvider
{
    public ExpandCollapseState ExpandCollapseState =>
        owner.IsExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    public void Expand() => owner.IsExpanded = true;

    public void Collapse() => owner.IsExpanded = false;

    public override object? GetPattern(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPattern(patternInterface);

    internal void RaiseExpandedChanged(bool before, bool after) => RaisePropertyChangedEvent(
        ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
        before ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed,
        after ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed);

    protected override string GetClassNameCore() => nameof(FaderRow);

    /// <summary>None: the name, status and number inside are already the slider's name, help text and value.</summary>
    protected override List<AutomationPeer>? GetChildrenCore() => null;

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
}
