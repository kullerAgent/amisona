using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Amisona.App.Motion;

/// <summary>
/// Press (addendum 2.5): an element shrinks a little while the mouse button or Space holds it down, and springs back
/// when let go. Set <see cref="PressScaleProperty"/> to the size it shrinks to: 0.90 for small round buttons, 0.94 to
/// 0.98 for text buttons, menu rows and the Add output slot, and only 0.985 to 0.995 for the first run's pick tiles and
/// the output tiles' fader rows, where a little goes a long way.
/// </summary>
public static partial class MotionKit
{
    public static readonly DependencyProperty PressScaleProperty = DependencyProperty.RegisterAttached(
        "PressScale", typeof(double), typeof(MotionKit), new PropertyMetadata(1.0, OnPressScaleChanged));

    /// <summary>
    /// An element's size about its render-transform origin, as one number (1 is its own size). Press and popup motion
    /// animate this. It owns the element's render transform: an element that zooms uses no other render transform, so
    /// a turn or a slide goes on a child.
    /// </summary>
    public static readonly DependencyProperty ZoomProperty = DependencyProperty.RegisterAttached(
        "Zoom", typeof(double), typeof(MotionKit), new PropertyMetadata(1.0, OnZoomChanged));

    /// <summary>Counts presses and releases, so a finished spring that a newer press replaced does nothing.</summary>
    private static readonly DependencyProperty PressVersionProperty = DependencyProperty.RegisterAttached(
        "PressVersion", typeof(int), typeof(MotionKit), new PropertyMetadata(0));

    public static double GetZoom(DependencyObject element) => (double)element.GetValue(ZoomProperty);

    public static void SetZoom(DependencyObject element, double value) => element.SetValue(ZoomProperty, value);

    public static double GetPressScale(DependencyObject element) => (double)element.GetValue(PressScaleProperty);

    public static void SetPressScale(DependencyObject element, double value) => element.SetValue(PressScaleProperty, value);

    private static void OnPressScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        element.RenderTransformOrigin = new Point(0.5, 0.5);
        element.PreviewMouseLeftButtonDown -= OnPressed;
        element.PreviewMouseLeftButtonUp -= OnReleased;
        element.MouseLeave -= OnReleased;
        element.LostMouseCapture -= OnReleased;
        element.PreviewKeyDown -= OnPressKey;
        element.PreviewKeyUp -= OnReleaseKey;
        element.LostKeyboardFocus -= OnReleased;
        if ((double)e.NewValue < 1)
        {
            element.PreviewMouseLeftButtonDown += OnPressed;
            element.PreviewMouseLeftButtonUp += OnReleased;
            element.MouseLeave += OnReleased;
            element.LostMouseCapture += OnReleased;
            element.PreviewKeyDown += OnPressKey;
            element.PreviewKeyUp += OnReleaseKey;
            element.LostKeyboardFocus += OnReleased;
        }
    }

    private static void OnPressed(object sender, MouseButtonEventArgs e) => Press((UIElement)sender, down: true);

    private static void OnReleased(object sender, EventArgs e) => Press((UIElement)sender, down: false);

    private static void OnPressKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && !e.IsRepeat)
        {
            Press((UIElement)sender, down: true);
        }
    }

    private static void OnReleaseKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space)
        {
            Press((UIElement)sender, down: false);
        }
    }

    private static void Press(UIElement element, bool down)
    {
        if (!Allowed(element))
        {
            element.BeginAnimation(ZoomProperty, null);
            return;
        }

        var version = (int)element.GetValue(PressVersionProperty) + 1;
        element.SetValue(PressVersionProperty, version);
        if (down)
        {
            element.BeginAnimation(
                ZoomProperty,
                new DoubleAnimation(GetPressScale(element), MotionTimings.Fast) { EasingFunction = MotionTimings.Out });
            return;
        }

        var back = new DoubleAnimation(1, MotionTimings.Normal) { EasingFunction = MotionTimings.Spring };
        back.Completed += (_, _) =>
        {
            // Let go of the animation, unless a newer press began meanwhile.
            if ((int)element.GetValue(PressVersionProperty) == version)
            {
                element.BeginAnimation(ZoomProperty, null);
            }
        };
        element.BeginAnimation(ZoomProperty, back);
    }

    private static void OnZoomChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is UIElement element)
        {
            var zoom = (double)e.NewValue;
            element.RenderTransform = zoom == 1 ? Transform.Identity : new ScaleTransform(zoom, zoom);
        }
    }
}
