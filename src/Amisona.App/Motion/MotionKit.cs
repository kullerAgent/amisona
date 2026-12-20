using System.Windows;

namespace Amisona.App.Motion;

/// <summary>
/// The motion kit's attached properties (addendum 2.5). Named MotionKit so it doesn't clash with its namespace. The window sets <see cref="PolicyProperty"/> and
/// <see cref="ClockProperty"/> once on its root; every element inside inherits them.
/// </summary>
public static partial class MotionKit
{
    public static readonly DependencyProperty PolicyProperty = DependencyProperty.RegisterAttached(
        "Policy", typeof(IMotionPolicy), typeof(MotionKit), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty ClockProperty = DependencyProperty.RegisterAttached(
        "Clock", typeof(AmbientClock), typeof(MotionKit), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    public static IMotionPolicy? GetPolicy(DependencyObject element) => (IMotionPolicy?)element.GetValue(PolicyProperty);

    public static void SetPolicy(DependencyObject element, IMotionPolicy? value) => element.SetValue(PolicyProperty, value);

    public static AmbientClock? GetClock(DependencyObject element) => (AmbientClock?)element.GetValue(ClockProperty);

    public static void SetClock(DependencyObject element, AmbientClock? value) => element.SetValue(ClockProperty, value);

    /// <summary>Whether <paramref name="element"/> may animate now. Without a policy (a tool, a test) it may not.</summary>
    public static bool Allowed(DependencyObject element) => GetPolicy(element)?.AnimationsAllowed == true;
}
