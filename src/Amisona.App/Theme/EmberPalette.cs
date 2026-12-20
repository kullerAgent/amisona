using System.Windows;
using System.Windows.Media;

namespace Amisona.App.Theme;

/// <summary>
/// One colour field of the window's background (addendum 2.4). Positions are fractions of the window: X of its width,
/// Y of its height. Radii are fractions of its width. The field drifts back and forth along a straight line from
/// <see cref="From"/> to <see cref="To"/>, its radius changing evenly from <see cref="RadiusFrom"/> to
/// <see cref="RadiusTo"/>, and fades from <see cref="Peak"/> at its centre to nothing at its radius. The background
/// control and the contrast test both draw from these numbers.
/// </summary>
internal sealed record BackgroundField(
    Color Color,
    double Peak,
    Point From,
    Point To,
    double RadiusFrom,
    double RadiusTo,
    double CycleSeconds,
    bool OnlyWhileFlowing = false)
{
    /// <summary>The drift's phase at <paramref name="time"/>: 0 at <see cref="From"/>, 1 at <see cref="To"/>, eased at both ends.</summary>
    public double PhaseAt(TimeSpan time)
    {
        var position = time.TotalSeconds % CycleSeconds / CycleSeconds;
        var there = position < 0.5 ? position * 2 : 2 - position * 2;
        return (1 - Math.Cos(there * Math.PI)) / 2;
    }

    public (Point Centre, double Radius) At(double phase, Size window) => (
        new Point((From.X + (To.X - From.X) * phase) * window.Width, (From.Y + (To.Y - From.Y) * phase) * window.Height),
        (RadiusFrom + (RadiusTo - RadiusFrom) * phase) * window.Width);

    /// <summary>The field's opacity at <paramref name="point"/>: <see cref="Peak"/> at the centre, 0 at the radius.</summary>
    public double OpacityAt(Point point, double phase, Size window)
    {
        var (centre, radius) = At(phase, window);
        var distance = (point - centre).Length;
        return distance >= radius ? 0 : Peak * (1 - distance / radius);
    }
}

/// <summary>
/// Addendum 2.4's Ember palettes, one for Windows' dark mode and one for light. <see cref="Tokens"/> are the app's
/// colours by resource key; an alpha below 255 is drawn over what lies below. The "AppFill…" tokens are a fader row's
/// fill at its peak, per state: the fill brightens from a quarter of that at its left edge to all of it at the handle.
/// Every value keeps the addendum's contrast rule (a test checks it over the drawn background).
/// </summary>
internal sealed class EmberPalette
{
    /// <summary>How strong the colour fields are while sharing is off: the background moves towards the base.</summary>
    public const double StoppedFieldStrength = 0.6;

    public static readonly EmberPalette Dark = new()
    {
        IsDark = true,
        Base = Hex("#180C0C"),
        Fields = PlaceFields("#D9573A", 0.50, "#8E2F66", 0.55, "#E39B45", 0.32, "#6FE3B8", 0.20),
        ClickPulsePeak = 0.20,
        BloomPeak = 0.22,
        Tokens = new Dictionary<string, Color>
        {
            ["AppBaseBrush"] = Hex("#180C0C"),
            ["AppGlassBrush"] = Hex("#140A0A", 0.55),
            ["AppGlassEdgeBrush"] = Hex("#FFE2D6", 0.15),
            ["AppPopupBrush"] = Hex("#160B0B"),
            ["AppPopupEdgeBrush"] = Hex("#FFE2D6", 0.15),
            ["AppHairlineBrush"] = Hex("#FFE2D6", 0.12),
            ["AppIdleBrush"] = Hex("#FFE6DC", 0.24),
            ["AppTextBrush"] = Hex("#FBF3EF"),
            ["AppTextSecondaryBrush"] = Hex("#E3CDC5"),
            ["AppTextTertiaryBrush"] = Hex("#CDB3A9"),
            ["AppAccentBrush"] = Hex("#FFB08A"),
            ["AppOnAccentBrush"] = Hex("#2A120C"),
            ["AppAccentTextBrush"] = Hex("#FFBC9E"),
            ["AppAccentSoftBrush"] = Hex("#FFB08A", 0.20),
            ["AppHoverBrush"] = Hex("#FFE2D6", 0.08),
            ["AppSignalBrush"] = Hex("#6FE3B8"),
            ["AppSignalTextBrush"] = Hex("#A8F3D8"),
            ["AppCautionBrush"] = Hex("#FFD27A"),
            ["AppCautionTextBrush"] = Hex("#FFDC96"),
            ["AppCriticalBrush"] = Hex("#F07A8C"),
            ["AppCriticalTextBrush"] = Hex("#FFA3B1"),
            ["AppFillPlayingBrush"] = Hex("#6FE3B8", 0.20),
            ["AppFillWaitingBrush"] = Hex("#FFD27A", 0.20),
            ["AppFillErrorBrush"] = Hex("#F07A8C", 0.20),
            ["AppFillStoppedBrush"] = Hex("#D9C1B8", 0.16),
        },
    };

    public static readonly EmberPalette Light = new()
    {
        IsDark = false,
        Base = Hex("#FBF0E8"),
        Fields = PlaceFields("#FFB096", 0.55, "#EDA3C6", 0.50, "#FFD593", 0.50, "#1D9E75", 0.16),
        ClickPulsePeak = 0.30,
        BloomPeak = 0.35,
        Tokens = new Dictionary<string, Color>
        {
            ["AppBaseBrush"] = Hex("#FBF0E8"),
            ["AppGlassBrush"] = Hex("#FFFFFF", 0.62),
            ["AppGlassEdgeBrush"] = Hex("#FFFFFF", 0.95),
            ["AppPopupBrush"] = Hex("#FEF9F6"),
            ["AppPopupEdgeBrush"] = Hex("#2A1712", 0.12),
            ["AppHairlineBrush"] = Hex("#2A1712", 0.12),
            ["AppIdleBrush"] = Hex("#2A1712", 0.24),
            ["AppTextBrush"] = Hex("#2A1712"),
            ["AppTextSecondaryBrush"] = Hex("#5C433B"),
            ["AppTextTertiaryBrush"] = Hex("#674C43"),
            ["AppAccentBrush"] = Hex("#A8432A"),
            ["AppOnAccentBrush"] = Hex("#FFFFFF"),
            ["AppAccentTextBrush"] = Hex("#93371E"),
            ["AppAccentSoftBrush"] = Hex("#A8432A", 0.20),
            ["AppHoverBrush"] = Hex("#2A1712", 0.05),
            ["AppSignalBrush"] = Hex("#1D9E75"),
            ["AppSignalTextBrush"] = Hex("#0B654A"),
            ["AppCautionBrush"] = Hex("#B7791F"),
            ["AppCautionTextBrush"] = Hex("#74490C"),
            ["AppCriticalBrush"] = Hex("#C42B47"),
            ["AppCriticalTextBrush"] = Hex("#A01B36"),
            ["AppFillPlayingBrush"] = Hex("#1D9E75", 0.16),
            ["AppFillWaitingBrush"] = Hex("#B7791F", 0.16),
            ["AppFillErrorBrush"] = Hex("#C42B47", 0.14),
            ["AppFillStoppedBrush"] = Hex("#6E5249", 0.12),
        },
    };

    public required bool IsDark { get; init; }

    public required Color Base { get; init; }

    /// <summary>Drawn in order over the base; the last one only while sound flows.</summary>
    public required IReadOnlyList<BackgroundField> Fields { get; init; }

    public required IReadOnlyDictionary<string, Color> Tokens { get; init; }

    /// <summary>The click pulse's strength at its centre: capped so every text keeps 3:1 at its peak.</summary>
    public required double ClickPulsePeak { get; init; }

    /// <summary>The start bloom's strength at its centre, capped like the click pulse.</summary>
    public required double BloomPeak { get; init; }

    public Color this[string key] => Tokens[key];

    /// <summary>
    /// The four fields' places, the same in both palettes: one at the top left, one at the bottom right, one on the
    /// right and the signal field on the left, behind the bus. Their drifts run side by side, so they never stack more
    /// than the contrast test allows.
    /// </summary>
    private static List<BackgroundField> PlaceFields(string first, double firstPeak, string second, double secondPeak, string third, double thirdPeak, string signal, double signalPeak) =>
    [
        new(Hex(first), firstPeak, new Point(0.10, 0.00), new Point(0.20, 0.10), 0.62, 0.68, 19),
        new(Hex(second), secondPeak, new Point(0.95, 1.05), new Point(0.85, 0.95), 0.66, 0.72, 23),
        new(Hex(third), thirdPeak, new Point(0.98, 0.30), new Point(0.88, 0.42), 0.40, 0.36, 27),
        new(Hex(signal), signalPeak, new Point(0.00, 0.55), new Point(0.06, 0.48), 0.44, 0.48, 21, OnlyWhileFlowing: true),
    ];

    private static Color Hex(string rgb, double opacity = 1)
    {
        var color = (Color)ColorConverter.ConvertFromString(rgb);
        color.A = (byte)Math.Round(opacity * 255);
        return color;
    }
}
