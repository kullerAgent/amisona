using System.Windows;
using System.Windows.Media.Animation;

namespace Amisona.App.Motion;

/// <summary>
/// The motion kit's timings (addendum 2.5): fast for hover and press, normal for reveals, popovers and switches, slow
/// for screen changes; "out" for movement and size, "spring" for small things that settle.
/// </summary>
public static class MotionTimings
{
    public static readonly Duration Fast = new(TimeSpan.FromMilliseconds(150));
    public static readonly Duration Normal = new(TimeSpan.FromMilliseconds(260));
    public static readonly Duration Slow = new(TimeSpan.FromMilliseconds(420));

    /// <summary>How long the app's colours take to cross over when Windows switches between light and dark.</summary>
    public static readonly Duration PaletteChange = new(TimeSpan.FromSeconds(1));

    public static readonly IEasingFunction Out = Frozen(new CubicBezierEase(0.2, 0.8, 0.2, 1));
    public static readonly IEasingFunction Spring = Frozen(new CubicBezierEase(0.34, 1.56, 0.64, 1));

    private static CubicBezierEase Frozen(CubicBezierEase ease)
    {
        ease.Freeze();
        return ease;
    }
}
