using System.Windows;
using System.Windows.Media;
using Amisona.App.Theme;

namespace Amisona.App.Tests.Theme;

/// <summary>
/// Addendum 2.4's contrast rule, measured over the background as it's really drawn: every text token keeps 4.6:1 (4.5
/// and a margin for stacking between the sample points) on every surface it's drawn on, and 3:1 at the peak of a click
/// pulse or the start bloom.
/// </summary>
public class ContrastTests
{
    private const double Required = 4.6;
    private const double RequiredDuringPulses = 3.0;
    private const int Phases = 8;
    private static readonly Size[] WindowSizes = [new(760, 640), new(560, 460), new(1920, 1032)];

    public static TheoryData<string> PaletteNames => new() { "Dark", "Light" };

    private static EmberPalette Palette(string name) => name == "Dark" ? EmberPalette.Dark : EmberPalette.Light;

    [Theory]
    [MemberData(nameof(PaletteNames))]
    public void Every_text_keeps_its_contrast_over_the_drawn_background(string name)
    {
        var palette = Palette(name);

        var worst = Pairs(palette, Backgrounds(palette)).OrderBy(pair => pair.Ratio).Take(5).ToList();

        Assert.True(worst[0].Ratio >= Required, $"Lowest: {string.Join("; ", worst)}");
    }

    [Theory]
    [MemberData(nameof(PaletteNames))]
    public void Text_keeps_three_to_one_at_the_peak_of_a_pulse_or_the_bloom(string name)
    {
        var palette = Palette(name);
        var accent = palette["AppAccentBrush"];
        foreach (var peak in new[] { palette.ClickPulsePeak, palette.BloomPeak })
        {
            var lit = Backgrounds(palette).Select(background => Over(accent, peak, background)).Distinct().ToList();

            var lowest = Pairs(palette, lit).MinBy(pair => pair.Ratio);

            Assert.True(lowest.Ratio >= RequiredDuringPulses, $"At strength {peak}: {lowest}");
        }
    }

    [Fact]
    public void The_fields_move_towards_the_base_while_sharing_is_off()
    {
        // Every dark field is lighter than the base and every light one darker, so fading them only helps.
        foreach (var palette in new[] { EmberPalette.Dark, EmberPalette.Light })
        {
            foreach (var field in palette.Fields)
            {
                Assert.Equal(palette.IsDark, Luminance(field.Color) > Luminance(palette.Base));
            }
        }
    }

    [Fact]
    public void A_field_fades_from_its_peak_at_the_centre_to_nothing_at_its_radius()
    {
        var field = new BackgroundField(Colors.Red, 0.5, new Point(0.5, 0.5), new Point(0.5, 0.5), 0.25, 0.25, 20);
        var window = new Size(400, 400);

        Assert.Equal(0.5, field.OpacityAt(new Point(200, 200), 0, window), 6);
        Assert.Equal(0.25, field.OpacityAt(new Point(250, 200), 0, window), 6);
        Assert.Equal(0, field.OpacityAt(new Point(300, 200), 0, window));
        Assert.Equal(0, field.PhaseAt(TimeSpan.Zero), 6);
        Assert.Equal(1, field.PhaseAt(TimeSpan.FromSeconds(10)), 6);
        Assert.Equal(0, field.PhaseAt(TimeSpan.FromSeconds(20)), 6);
    }

    /// <summary>
    /// Every colour the background can show: a grid over the window at three sizes, at 8 phases along every field's
    /// drift in every combination, sharing on (with and without the signal field) and off (fields at 60 %).
    /// </summary>
    private static List<Color> Backgrounds(EmberPalette palette)
    {
        lock (Drawn)
        {
            if (!Drawn.TryGetValue(palette, out var colors))
            {
                colors = DrawBackgrounds(palette);
                Drawn[palette] = colors;
            }

            return colors;
        }
    }

    private static readonly Dictionary<EmberPalette, List<Color>> Drawn = [];

    private static List<Color> DrawBackgrounds(EmberPalette palette)
    {
        var seen = new HashSet<int>();
        var colors = new List<Color>();
        var steady = palette.Fields.Where(field => !field.OnlyWhileFlowing).ToList();
        var states = new (IReadOnlyList<BackgroundField> Fields, double Strength)[]
        {
            (palette.Fields, 1),
            (steady, 1),
            (steady, EmberPalette.StoppedFieldStrength),
        };
        foreach (var (fields, strength) in states)
        {
            foreach (var window in WindowSizes)
            {
                foreach (var phases in Combinations(fields.Count))
                {
                    for (var gx = 0; gx <= 20; gx++)
                    {
                        for (var gy = 0; gy <= 16; gy++)
                        {
                            var point = new Point(window.Width * gx / 20, window.Height * gy / 16);
                            var color = palette.Base;
                            for (var i = 0; i < fields.Count; i++)
                            {
                                color = Over(fields[i].Color, fields[i].OpacityAt(point, phases[i], window) * strength, color);
                            }

                            if (seen.Add(color.R << 16 | color.G << 8 | color.B))
                            {
                                colors.Add(color);
                            }
                        }
                    }
                }
            }
        }

        return colors;
    }

    private static IEnumerable<double[]> Combinations(int fields)
    {
        var total = (int)Math.Pow(Phases, fields);
        for (var n = 0; n < total; n++)
        {
            var phases = new double[fields];
            var rest = n;
            for (var i = 0; i < fields; i++)
            {
                phases[i] = rest % Phases / (double)(Phases - 1);
                rest /= Phases;
            }

            yield return phases;
        }
    }

    /// <summary>Every text token on every surface it's drawn on (addendum 2.4), over each background colour.</summary>
    private static IEnumerable<Pair> Pairs(EmberPalette palette, IReadOnlyList<Color> backgrounds)
    {
        Color T(string key) => palette[key];
        // Tertiary text is never drawn on the bare background: only on glass and popups, where it keeps its contrast.
        string[] plain = ["AppTextBrush", "AppTextSecondaryBrush", "AppTextTertiaryBrush"];
        string[] onBare = ["AppTextBrush", "AppTextSecondaryBrush", "AppAccentTextBrush"];
        string[] onGlass = [.. plain, "AppAccentTextBrush", "AppSignalTextBrush", "AppCautionTextBrush", "AppCriticalTextBrush"];
        var fills = new (string Fill, string Text)[]
        {
            ("AppFillPlayingBrush", "AppSignalTextBrush"),
            ("AppFillWaitingBrush", "AppCautionTextBrush"),
            ("AppFillErrorBrush", "AppCriticalTextBrush"),
            ("AppFillStoppedBrush", "AppTextSecondaryBrush"),
        };

        foreach (var background in backgrounds)
        {
            var glass = Over(T("AppGlassBrush"), background);
            foreach (var text in onBare)
            {
                yield return new Pair(text, "bare background", Ratio(T(text), background), background);
            }

            foreach (var text in onGlass)
            {
                yield return new Pair(text, "glass", Ratio(T(text), glass), background);
            }

            // A ticked first-run tile: its name and its detail.
            var soft = Over(T("AppAccentSoftBrush"), glass);
            foreach (var text in (string[])["AppTextBrush", "AppTextSecondaryBrush"])
            {
                yield return new Pair(text, "accent soft", Ratio(T(text), soft), background);
            }

            // A ghost button hovered or focused. Ghost buttons sit only on glass, the first-run tip included.
            var hovered = Over(T("AppHoverBrush"), glass);
            yield return new Pair("AppAccentTextBrush", "hover fill", Ratio(T("AppAccentTextBrush"), hovered), background);

            // "N more devices" on the first run, hovered or focused, on the bare background.
            yield return new Pair("AppTextBrush", "hover fill on the bare background", Ratio(T("AppTextBrush"), Over(T("AppHoverBrush"), background)), background);

            // The first run's step badges: a disc of accent soft on the bare background.
            var badge = Over(T("AppAccentSoftBrush"), background);
            yield return new Pair("AppTextBrush", "step badge", Ratio(T("AppTextBrush"), badge), background);

            foreach (var (fill, text) in fills)
            {
                var tile = Over(T(fill), glass);
                yield return new Pair(text, fill, Ratio(T(text), tile), background);
                yield return new Pair("AppTextBrush", fill, Ratio(T("AppTextBrush"), tile), background);
            }
        }

        foreach (var text in (string[])[.. plain, "AppAccentTextBrush"])
        {
            yield return new Pair(text, "popup", Ratio(T(text), T("AppPopupBrush")), T("AppPopupBrush"));
        }

        // A menu row hovered or focused.
        var menuHover = Over(T("AppHoverBrush"), T("AppPopupBrush"));
        yield return new Pair("AppTextBrush", "hover fill in a popup", Ratio(T("AppTextBrush"), menuHover), menuHover);

        yield return new Pair("AppOnAccentBrush", "accent", Ratio(T("AppOnAccentBrush"), T("AppAccentBrush")), T("AppAccentBrush"));
    }

    private static Color Over(Color top, Color under) => Over(Color.FromRgb(top.R, top.G, top.B), top.A / 255.0, under);

    private static Color Over(Color top, double opacity, Color under)
    {
        byte Mix(byte t, byte u) => (byte)Math.Round(t * opacity + u * (1 - opacity));
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    private static double Ratio(Color a, Color b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private readonly record struct Pair(string Text, string Surface, double Ratio, Color Background)
    {
        public override string ToString() => $"{Text} on {Surface} over {Background}: {Ratio:0.00}";
    }
}
