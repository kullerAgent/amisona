using System.Windows;
using System.Windows.Media.Animation;

namespace Amisona.App.Motion;

/// <summary>
/// A CSS-style cubic-bezier easing curve from (0, 0) to (1, 1) through two control points. WPF's KeySpline keeps its
/// control points between 0 and 1, so it can't overshoot, and the addendum's "spring" does (addendum 2.5).
/// </summary>
public sealed class CubicBezierEase : EasingFunctionBase
{
    public static readonly DependencyProperty X1Property = DependencyProperty.Register(nameof(X1), typeof(double), typeof(CubicBezierEase));
    public static readonly DependencyProperty Y1Property = DependencyProperty.Register(nameof(Y1), typeof(double), typeof(CubicBezierEase));
    public static readonly DependencyProperty X2Property = DependencyProperty.Register(nameof(X2), typeof(double), typeof(CubicBezierEase), new PropertyMetadata(1.0));
    public static readonly DependencyProperty Y2Property = DependencyProperty.Register(nameof(Y2), typeof(double), typeof(CubicBezierEase), new PropertyMetadata(1.0));

    /// <summary>The curve is used as it is: <see cref="EaseInCore"/> is the whole curve.</summary>
    public CubicBezierEase() => EasingMode = EasingMode.EaseIn;

    public CubicBezierEase(double x1, double y1, double x2, double y2)
        : this()
    {
        X1 = x1;
        Y1 = y1;
        X2 = x2;
        Y2 = y2;
    }

    public double X1
    {
        get => (double)GetValue(X1Property);
        set => SetValue(X1Property, value);
    }

    public double Y1
    {
        get => (double)GetValue(Y1Property);
        set => SetValue(Y1Property, value);
    }

    public double X2
    {
        get => (double)GetValue(X2Property);
        set => SetValue(X2Property, value);
    }

    public double Y2
    {
        get => (double)GetValue(Y2Property);
        set => SetValue(Y2Property, value);
    }

    protected override double EaseInCore(double normalizedTime)
    {
        if (normalizedTime <= 0)
        {
            return 0;
        }

        if (normalizedTime >= 1)
        {
            return 1;
        }

        double x1 = X1, y1 = Y1, x2 = X2, y2 = Y2;
        return Coordinate(ParameterForX(normalizedTime, x1, x2), y1, y2);
    }

    protected override Freezable CreateInstanceCore() => new CubicBezierEase();

    /// <summary>One coordinate of the curve at parameter <paramref name="s"/>, with the end points at 0 and 1.</summary>
    private static double Coordinate(double s, double first, double second)
    {
        var inverse = 1 - s;
        return 3 * inverse * inverse * s * first + 3 * inverse * s * s * second + s * s * s;
    }

    /// <summary>The parameter where the curve's X is <paramref name="x"/>: Newton's method, then halving if it stalls.</summary>
    private static double ParameterForX(double x, double x1, double x2)
    {
        var s = x;
        for (var i = 0; i < 8; i++)
        {
            var error = Coordinate(s, x1, x2) - x;
            if (Math.Abs(error) < 1e-7)
            {
                return s;
            }

            var inverse = 1 - s;
            var slope = 3 * inverse * inverse * x1 + 6 * inverse * s * (x2 - x1) + 3 * s * s * (1 - x2);
            if (Math.Abs(slope) < 1e-6)
            {
                break;
            }

            s = Math.Clamp(s - error / slope, 0, 1);
        }

        double low = 0, high = 1;
        s = x;
        for (var i = 0; i < 40; i++)
        {
            if (Coordinate(s, x1, x2) < x)
            {
                low = s;
            }
            else
            {
                high = s;
            }

            s = (low + high) / 2;
        }

        return s;
    }
}
