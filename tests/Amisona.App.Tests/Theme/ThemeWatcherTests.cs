using System.Windows;
using System.Windows.Media;
using Amisona.App.Theme;

namespace Amisona.App.Tests.Theme;

public class ThemeWatcherTests
{
    [Fact]
    public void Both_palettes_have_the_same_tokens_and_each_has_a_high_contrast_stand_in()
    {
        Assert.Equal(EmberPalette.Dark.Tokens.Keys.Order(), EmberPalette.Light.Tokens.Keys.Order());
        Assert.Equal(EmberPalette.Dark.Tokens.Keys.Order(), ThemeWatcher.HighContrastBrushes.Keys.Order());
    }

    [Fact]
    public void The_title_bar_takes_the_base_colour_with_red_in_the_lowest_byte()
    {
        Assert.Equal(0x0C0C18, Amisona.App.Views.TitleBar.ColorRef(EmberPalette.Dark.Base));
        Assert.Equal(0xE8F0FB, Amisona.App.Views.TitleBar.ColorRef(EmberPalette.Light.Base));
    }

    [Theory]
    [InlineData(0x001A, true)]
    [InlineData(0x031A, true)]
    [InlineData(0x0320, true)]
    [InlineData(0x0005, false)]
    public void The_title_bar_is_tinted_again_after_windows_changes_its_colours(int message, bool retints)
    {
        Assert.Equal(retints, Amisona.App.Views.TitleBar.Retints(message));
    }

    [Fact]
    public void Switching_between_light_and_dark_keeps_the_brushes_the_views_hold()
    {
        Sta.Run(() =>
        {
            var resources = new ResourceDictionary();
            var watcher = new ThemeWatcher(resources, new FakeMotionPolicy(), listen: false);

            watcher.Apply("Dark", crossfade: false);
            var text = Assert.IsType<SolidColorBrush>(resources["AppTextBrush"]);
            Assert.Equal(EmberPalette.Dark["AppTextBrush"], text.Color);
            Assert.Same(EmberPalette.Dark, resources[ThemeWatcher.PaletteKey]);

            watcher.Apply("Light", crossfade: false);
            Assert.Same(text, resources["AppTextBrush"]);
            Assert.Equal(EmberPalette.Light["AppTextBrush"], text.Color);
        });
    }

    [Fact]
    public void Applying_the_same_mode_again_does_nothing()
    {
        Sta.Run(() =>
        {
            var watcher = new ThemeWatcher(new ResourceDictionary(), new FakeMotionPolicy(), listen: false);
            var raised = 0;
            watcher.Applied += (_, _) => raised++;

            watcher.Apply("Dark", crossfade: false);
            watcher.Apply("Dark", crossfade: false);

            Assert.Equal(1, raised);
        });
    }

    [Fact]
    public void The_switch_crossfades_only_when_motion_is_allowed()
    {
        Sta.Run(() =>
        {
            var policy = new FakeMotionPolicy(allowed: false);
            var resources = new ResourceDictionary();
            var watcher = new ThemeWatcher(resources, policy, listen: false);
            watcher.Apply("Dark", crossfade: true);
            var text = (SolidColorBrush)resources["AppTextBrush"];

            watcher.Apply("Light", crossfade: true);
            Assert.False(text.HasAnimatedProperties);

            policy.AnimationsAllowed = true;
            watcher.Apply("Dark", crossfade: true);
            Assert.True(text.HasAnimatedProperties);
        });
    }

    [Fact]
    public void A_fader_fill_brightens_from_a_quarter_to_its_peak()
    {
        Sta.Run(() =>
        {
            var resources = new ResourceDictionary();
            new ThemeWatcher(resources, new FakeMotionPolicy(), listen: false).Apply("Dark", crossfade: false);

            var fill = Assert.IsType<LinearGradientBrush>(resources["AppFillPlayingBrush"]);
            var peak = EmberPalette.Dark["AppFillPlayingBrush"];
            Assert.Equal(peak, fill.GradientStops[1].Color);
            Assert.Equal((byte)Math.Round(peak.A * 0.25), fill.GradientStops[0].Color.A);
        });
    }

    [Fact]
    public void High_contrast_takes_the_system_colours_and_drops_the_colour_fields()
    {
        Sta.Run(() =>
        {
            var resources = new ResourceDictionary();
            var watcher = new ThemeWatcher(resources, new FakeMotionPolicy(), listen: false);
            watcher.Apply("Dark", crossfade: false);

            watcher.Apply("HighContrast", crossfade: true);

            Assert.Same(SystemColors.WindowTextBrush, resources["AppTextBrush"]);
            Assert.Null(resources[ThemeWatcher.PaletteKey]);
            Assert.False(resources.Contains("AccentButtonBackground"));

            watcher.Apply("Light", crossfade: true);
            Assert.Equal(EmberPalette.Light["AppTextBrush"], ((SolidColorBrush)resources["AppTextBrush"]).Color);
        });
    }
}
