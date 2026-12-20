using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Amisona.App.Motion;

/// <summary>
/// Reveal (addendum 2.5): a region opens and closes by animating its height and opacity together, then lets go of the
/// height, so later changes to its content (an error text appearing, say) still resize it. Appear does the same when
/// a list item is first shown. Without motion, both apply at once. The revealed element's own margin isn't animated:
/// put spacing inside it. Reveal owns the element's Height, Opacity and Visibility (it sets them as local values), so
/// don't bind or style those on a revealed element: wrap it instead.
/// </summary>
public static partial class MotionKit
{
    public static readonly DependencyProperty IsRevealedProperty = DependencyProperty.RegisterAttached(
        "IsRevealed", typeof(bool), typeof(MotionKit), new PropertyMetadata(true, OnIsRevealedChanged));

    public static readonly DependencyProperty AppearsProperty = DependencyProperty.RegisterAttached(
        "Appears", typeof(bool), typeof(MotionKit), new PropertyMetadata(false, OnAppearsChanged));

    /// <summary>Counts reveals, so a finished animation that a newer one replaced does nothing.</summary>
    private static readonly DependencyProperty RevealVersionProperty = DependencyProperty.RegisterAttached(
        "RevealVersion", typeof(int), typeof(MotionKit), new PropertyMetadata(0));

    public static bool GetIsRevealed(DependencyObject element) => (bool)element.GetValue(IsRevealedProperty);

    public static void SetIsRevealed(DependencyObject element, bool value) => element.SetValue(IsRevealedProperty, value);

    public static bool GetAppears(DependencyObject element) => (bool)element.GetValue(AppearsProperty);

    public static void SetAppears(DependencyObject element, bool value) => element.SetValue(AppearsProperty, value);

    private static void OnIsRevealedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element)
        {
            Reveal(element, (bool)e.NewValue);
        }
    }

    private static void OnAppearsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && (bool)e.NewValue)
        {
            element.Loaded += OnAppearingLoaded;
        }
    }

    /// <summary>A new list item grows in from nothing, once, when it first shows.</summary>
    private static void OnAppearingLoaded(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        element.Loaded -= OnAppearingLoaded;
        if (Allowed(element) && GetIsRevealed(element))
        {
            element.ClipToBounds = true;
            Animate(element, open: true, from: 0, fromOpacity: 0);
        }
    }

    private static void Reveal(FrameworkElement element, bool open)
    {
        element.ClipToBounds = true;
        if (!element.IsLoaded || !Allowed(element))
        {
            Settle(element, open);
            return;
        }

        // From where it is now: mid-animation, the animated height, which the laid-out height can trail by a frame.
        var shown = element.Visibility == Visibility.Visible;
        var now = double.IsNaN(element.Height) ? element.ActualHeight : element.Height;
        Animate(element, open, from: shown ? now : 0, fromOpacity: shown ? element.Opacity : 0);
    }

    private static void Animate(FrameworkElement element, bool open, double from, double fromOpacity)
    {
        var version = (int)element.GetValue(RevealVersionProperty) + 1;
        element.SetValue(RevealVersionProperty, version);
        var to = open ? NaturalHeight(element) : 0; // measured only when opening
        element.Visibility = Visibility.Visible;

        var height = new DoubleAnimation(from, to, MotionTimings.Normal) { EasingFunction = MotionTimings.Out };
        height.Completed += (_, _) =>
        {
            if ((int)element.GetValue(RevealVersionProperty) == version)
            {
                Settle(element, open);
            }
        };
        element.BeginAnimation(FrameworkElement.HeightProperty, height);
        element.BeginAnimation(
            UIElement.OpacityProperty,
            new DoubleAnimation(fromOpacity, open ? 1 : 0, MotionTimings.Normal) { EasingFunction = MotionTimings.Out });
    }

    /// <summary>
    /// The height the element takes at its width with nothing holding it, its margin left out. Made visible again, a
    /// collapsed element reports the width it last had; one that never showed is measured at its parent's width, so
    /// a revealed element sits alone in a StackPanel (no padding, no columns beside it).
    /// </summary>
    internal static double NaturalHeight(FrameworkElement element)
    {
        element.BeginAnimation(FrameworkElement.HeightProperty, null);
        element.Height = double.NaN;
        element.Visibility = Visibility.Visible;
        var width = element.ActualWidth > 0
            ? element.ActualWidth + element.Margin.Left + element.Margin.Right
            : (VisualTreeHelper.GetParent(element) as FrameworkElement)?.ActualWidth ?? double.PositiveInfinity;
        element.Measure(new Size(width, double.PositiveInfinity));
        return Math.Max(0, element.DesiredSize.Height - element.Margin.Top - element.Margin.Bottom);
    }

    private static void Settle(FrameworkElement element, bool open)
    {
        element.SetValue(RevealVersionProperty, (int)element.GetValue(RevealVersionProperty) + 1);
        element.BeginAnimation(FrameworkElement.HeightProperty, null);
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Height = double.NaN;
        element.Opacity = 1;
        element.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
    }
}
