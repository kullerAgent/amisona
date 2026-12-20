using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Amisona.App.Motion;

/// <summary>
/// Small state changes (addendum 2.5), each with the motion policy's say: <see cref="TurnedProperty"/> turns a
/// chevron over with a spring, <see cref="ShownProperty"/> fades an element in or out without moving anything, and
/// <see cref="OffsetProperty"/> slides an element sideways with a spring (a switch's knob). Without motion they apply
/// at once.
/// </summary>
public static partial class MotionKit
{
    public static readonly DependencyProperty TurnedProperty = DependencyProperty.RegisterAttached(
        "Turned", typeof(bool), typeof(MotionKit), new PropertyMetadata(false, OnTurnedChanged));

    public static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached(
        "Shown", typeof(bool), typeof(MotionKit), new PropertyMetadata(true, OnShownChanged));

    public static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached(
        "Offset", typeof(double), typeof(MotionKit), new PropertyMetadata(0.0, OnOffsetChanged));

    public static bool GetTurned(DependencyObject element) => (bool)element.GetValue(TurnedProperty);

    public static void SetTurned(DependencyObject element, bool value) => element.SetValue(TurnedProperty, value);

    public static bool GetShown(DependencyObject element) => (bool)element.GetValue(ShownProperty);

    public static void SetShown(DependencyObject element, bool value) => element.SetValue(ShownProperty, value);

    public static double GetOffset(DependencyObject element) => (double)element.GetValue(OffsetProperty);

    public static void SetOffset(DependencyObject element, double value) => element.SetValue(OffsetProperty, value);

    private static void OnTurnedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        if (element.RenderTransform is not RotateTransform { IsFrozen: false } turn)
        {
            turn = new RotateTransform();
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = turn;
        }

        Move(element, turn, RotateTransform.AngleProperty, (bool)e.NewValue ? 180 : 0, MotionTimings.Spring);
    }

    private static void OnShownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        var shown = (bool)e.NewValue;
        element.IsHitTestVisible = shown;
        Move(element, element, UIElement.OpacityProperty, shown ? 1 : 0, MotionTimings.Out);
    }

    private static void OnOffsetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        if (element.RenderTransform is not TranslateTransform { IsFrozen: false } slide)
        {
            slide = new TranslateTransform();
            element.RenderTransform = slide;
        }

        Move(element, slide, TranslateTransform.XProperty, (double)e.NewValue, MotionTimings.Spring);
    }

    /// <summary>Animates <paramref name="property"/> of <paramref name="target"/> to <paramref name="to"/>, or sets it at once.</summary>
    private static void Move(UIElement owner, IAnimatable target, DependencyProperty property, double to, IEasingFunction easing)
    {
        if (owner is FrameworkElement { IsLoaded: true } && Allowed(owner))
        {
            target.BeginAnimation(property, new DoubleAnimation(to, MotionTimings.Normal) { EasingFunction = easing });
        }
        else
        {
            target.BeginAnimation(property, null);
            ((DependencyObject)target).SetValue(property, to);
        }
    }
}
