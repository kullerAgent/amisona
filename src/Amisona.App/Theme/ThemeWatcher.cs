using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Amisona.App.Motion;
using Microsoft.Win32;

namespace Amisona.App.Theme;

/// <summary>
/// Puts the Ember palette (addendum 2.4) into the application's resources and swaps it when Windows switches between
/// light and dark. The app's own colours are brushes that stay the same objects, so the switch can crossfade them over
/// a second; the Fluent theme's accent keys are replaced at once. The background's colour fields go in as
/// <see cref="PaletteKey"/>, for the background control.
/// <para>
/// In a high-contrast theme the user's colours win: the Fluent keys are left to the theme, every app colour takes a
/// Windows system colour, and the background has no colour fields.
/// </para>
/// </summary>
internal sealed class ThemeWatcher : IDisposable
{
    /// <summary>The <see cref="EmberPalette"/> in use; null in a high-contrast theme.</summary>
    public const string PaletteKey = "AppPalette";

    /// <summary>
    /// Each app colour's stand-in in a high-contrast theme. Every token of both palettes has one (a test checks), so a
    /// new token can't be forgotten. Plan 3's mapping, extended, with one change: tertiary text takes the window text
    /// colour, because GrayText means "disabled" in a high-contrast theme; the hairline and idle lines take GrayText.
    /// The fills have none: the state shows in the status text.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, Func<Brush>> HighContrastBrushes = new Dictionary<string, Func<Brush>>
    {
        ["AppBaseBrush"] = () => SystemColors.WindowBrush,
        ["AppGlassBrush"] = () => SystemColors.WindowBrush,
        ["AppGlassEdgeBrush"] = () => SystemColors.WindowTextBrush,
        ["AppPopupBrush"] = () => SystemColors.WindowBrush,
        ["AppPopupEdgeBrush"] = () => SystemColors.WindowTextBrush,
        ["AppHairlineBrush"] = () => SystemColors.GrayTextBrush,
        ["AppIdleBrush"] = () => SystemColors.GrayTextBrush,
        ["AppTextBrush"] = () => SystemColors.WindowTextBrush,
        ["AppTextSecondaryBrush"] = () => SystemColors.WindowTextBrush,
        ["AppTextTertiaryBrush"] = () => SystemColors.WindowTextBrush,
        ["AppAccentBrush"] = () => SystemColors.HighlightBrush,
        ["AppOnAccentBrush"] = () => SystemColors.HighlightTextBrush,
        ["AppAccentTextBrush"] = () => SystemColors.HotTrackBrush,
        ["AppAccentSoftBrush"] = () => SystemColors.WindowBrush,
        ["AppHoverBrush"] = () => SystemColors.WindowBrush,
        ["AppSignalBrush"] = () => SystemColors.HighlightBrush,
        ["AppSignalTextBrush"] = () => SystemColors.WindowTextBrush,
        ["AppCautionBrush"] = () => SystemColors.HighlightBrush,
        ["AppCautionTextBrush"] = () => SystemColors.WindowTextBrush,
        ["AppCriticalBrush"] = () => SystemColors.HighlightBrush,
        ["AppCriticalTextBrush"] = () => SystemColors.WindowTextBrush,
        ["AppFillPlayingBrush"] = () => Brushes.Transparent,
        ["AppFillWaitingBrush"] = () => Brushes.Transparent,
        ["AppFillErrorBrush"] = () => Brushes.Transparent,
        ["AppFillStoppedBrush"] = () => Brushes.Transparent,
    };

    /// <summary>
    /// The Fluent theme's own keys for the controls this app uses, so they take the app's accent instead of the Windows
    /// one, and its popup colours for the dropdowns. Fluent builds its brushes when it loads, so the brush keys are set,
    /// not the colour keys. Each maps to an app token and an opacity.
    /// </summary>
    private static readonly (string Key, string Token, double Opacity)[] FluentKeys =
    [
        ("AccentFillColorDefaultBrush", "AppAccentBrush", 1),
        ("AccentFillColorSecondaryBrush", "AppAccentBrush", 0.9),
        ("AccentFillColorTertiaryBrush", "AppAccentBrush", 0.8),
        ("AccentButtonBackground", "AppAccentBrush", 1),
        ("AccentButtonBackgroundPointerOver", "AppAccentBrush", 0.9),
        ("AccentButtonBackgroundPressed", "AppAccentBrush", 0.8),
        ("AccentTextFillColorPrimaryBrush", "AppAccentTextBrush", 1),
        ("CheckBoxCheckBackgroundFillChecked", "AppAccentBrush", 1),
        ("CheckBoxCheckBackgroundFillCheckedPointerOver", "AppAccentBrush", 0.9),
        ("CheckBoxCheckBackgroundFillCheckedPressed", "AppAccentBrush", 0.8),
        ("CheckBoxCheckBackgroundStrokeChecked", "AppAccentBrush", 1),
        ("CheckBoxCheckBackgroundStrokeCheckedPointerOver", "AppAccentBrush", 0.9),
        ("CheckBoxCheckBackgroundStrokeCheckedPressed", "AppAccentBrush", 0.8),
        ("SliderThumbBackground", "AppAccentBrush", 1),
        ("SliderThumbBackgroundPointerOver", "AppAccentBrush", 0.9),
        ("SliderTrackValueFill", "AppAccentBrush", 1),
        ("SliderTrackValueFillPointerOver", "AppAccentBrush", 0.9),
        ("ProgressBarForeground", "AppAccentBrush", 1),
        ("ToggleButtonBackgroundChecked", "AppAccentBrush", 1),
        ("ToggleButtonBackgroundCheckedPointerOver", "AppAccentBrush", 0.9),
        ("ToggleButtonBackgroundCheckedPressed", "AppAccentBrush", 0.8),
        ("ComboBoxItemPillFillBrush", "AppAccentBrush", 1),
        ("ComboBoxBorderBrushFocused", "AppAccentBrush", 1),
        ("TextControlFocusedBorderBrush", "AppAccentBrush", 1),
        ("ComboBoxDropDownBackground", "AppPopupBrush", 1),
        ("ComboBoxDropDownBorderBrush", "AppPopupEdgeBrush", 1),
        ("ContextMenuBackground", "AppPopupBrush", 1),
        ("ContextMenuBorderBrush", "AppPopupEdgeBrush", 1),
        ("MenuPopupBrush", "AppPopupBrush", 1),
    ];

    private readonly ResourceDictionary resources;
    private readonly IMotionPolicy motion;
    private readonly Dispatcher dispatcher;
    private readonly bool listening;

    /// <summary>
    /// The mode applied last ("Light", "Dark" or "HighContrast"): Windows raises the event for many settings, most
    /// unrelated, so a light or dark palette isn't applied twice. Leaving high contrast must apply one again.
    /// </summary>
    private string? applied;

    /// <summary>Set by <see cref="Dispose"/>: an <see cref="Apply"/> queued before it does nothing after.</summary>
    private bool disposed;

    public ThemeWatcher(ResourceDictionary resources, IMotionPolicy motion)
        : this(resources, motion, listen: true)
    {
    }

    /// <summary>For tests and tools: applies nothing and listens to nothing until told.</summary>
    internal ThemeWatcher(ResourceDictionary resources, IMotionPolicy motion, bool listen)
    {
        this.resources = resources;
        this.motion = motion;
        dispatcher = Dispatcher.CurrentDispatcher;
        listening = listen;
        if (listen)
        {
            Apply(ReadMode(), crossfade: false);
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }
    }

    /// <summary>"Light", "Dark" or "HighContrast".</summary>
    public string? Mode => applied;

    /// <summary>Raised after a palette was applied, so the title bar can follow.</summary>
    public event EventHandler? Applied;

    public void Dispose()
    {
        disposed = true;
        if (listening)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        }
    }

    /// <summary>The setting Windows' "Choose your app mode" writes; 0 is dark.</summary>
    internal static bool AppsUseDarkTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }

    internal static string ReadMode() => SystemParameters.HighContrast ? "HighContrast" : AppsUseDarkTheme() ? "Dark" : "Light";

    /// <summary>
    /// Applies a mode. The app's colours crossfade over a second when <paramref name="crossfade"/> is set and motion is
    /// allowed; otherwise they change at once.
    /// </summary>
    internal void Apply(string mode, bool crossfade)
    {
        if (disposed)
        {
            return;
        }

        // High contrast always applies again: its colours change between its themes, and Windows reports the
        // switch and the new colours in separate events.
        if (mode == applied && mode != "HighContrast")
        {
            return;
        }

        var highContrast = mode == "HighContrast";
        var fade = crossfade && applied is not null && motion.AnimationsAllowed;
        var palette = mode == "Dark" ? EmberPalette.Dark : EmberPalette.Light;
        foreach (var (key, color) in palette.Tokens)
        {
            if (highContrast)
            {
                resources[key] = HighContrastBrushes[key]();
            }
            else if (key.StartsWith("AppFill", StringComparison.Ordinal))
            {
                SetFill(key, color, fade);
            }
            else
            {
                SetColor(key, color, fade);
            }
        }

        foreach (var (key, token, opacity) in FluentKeys)
        {
            if (highContrast)
            {
                resources.Remove(key);
            }
            else
            {
                var brush = new SolidColorBrush(WithOpacity(palette[token], opacity));
                brush.Freeze();
                resources[key] = brush;
            }
        }

        resources[PaletteKey] = highContrast ? null : palette;
        applied = mode;
        Applied?.Invoke(this, EventArgs.Empty);
    }

    private static Color WithOpacity(Color color, double opacity) =>
        Color.FromArgb((byte)Math.Round(color.A * opacity), color.R, color.G, color.B);

    /// <summary>Raised on SystemEvents' own thread; the <c>BeginInvoke</c> brings it to the UI thread.</summary>
    /// <remarks>Applied a moment later, once WPF has taken the new system colours from Windows' own message.</remarks>
    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) =>
        dispatcher.BeginInvoke(() => Apply(ReadMode(), crossfade: true), DispatcherPriority.Background);

    /// <summary>Keeps the brush the views already hold, so its colour can crossfade.</summary>
    private void SetColor(string key, Color color, bool fade)
    {
        if (resources[key] is SolidColorBrush { IsFrozen: false } brush)
        {
            Change(brush, SolidColorBrush.ColorProperty, color, fade);
        }
        else
        {
            resources[key] = new SolidColorBrush(color);
        }
    }

    /// <summary>A fader row's fill: from a quarter of the peak at the left edge to the peak at the handle.</summary>
    private void SetFill(string key, Color peak, bool fade)
    {
        var faint = WithOpacity(peak, 0.25);
        if (resources[key] is LinearGradientBrush { IsFrozen: false, GradientStops.Count: 2 } brush)
        {
            Change(brush.GradientStops[0], GradientStop.ColorProperty, faint, fade);
            Change(brush.GradientStops[1], GradientStop.ColorProperty, peak, fade);
        }
        else
        {
            resources[key] = new LinearGradientBrush(faint, peak, new Point(0, 0.5), new Point(1, 0.5));
        }
    }

    private static void Change(Animatable target, DependencyProperty property, Color color, bool fade)
    {
        if (fade)
        {
            target.BeginAnimation(property, new ColorAnimation(color, MotionTimings.PaletteChange) { EasingFunction = MotionTimings.Out });
        }
        else
        {
            target.BeginAnimation(property, null);
            target.SetValue(property, color);
        }
    }
}
