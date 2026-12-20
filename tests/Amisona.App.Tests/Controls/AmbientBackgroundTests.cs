using System.Windows;
using Amisona.App.Controls;
using Amisona.App.Motion;
using Amisona.App.Theme;

namespace Amisona.App.Tests.Controls;

public class AmbientBackgroundTests
{
    [Fact]
    public void A_light_swells_to_its_cap_then_fades_out_while_it_grows()
    {
        Assert.Equal(0, AmbientBackground.LightStrength(0.2, 0), 6);
        Assert.Equal(0.2, AmbientBackground.LightStrength(0.2, AmbientBackground.LightAttack), 6);
        Assert.Equal(0.1, AmbientBackground.LightStrength(0.2, 0.55), 6);
        Assert.Equal(0, AmbientBackground.LightStrength(0.2, 1), 6);

        // Never past the cap, and no jumps: a hundredth of its life changes it by a tenth of the cap at most.
        var strengths = Enumerable.Range(0, 101).Select(i => AmbientBackground.LightStrength(0.2, i / 100.0)).ToList();
        Assert.All(strengths, strength => Assert.True(strength <= 0.2 + 1e-9));
        Assert.All(strengths.Zip(strengths.Skip(1)), step => Assert.True(Math.Abs(step.Second - step.First) <= 0.02 + 1e-9));

        Assert.Equal(0.15, AmbientBackground.LightSize(0), 6);
        Assert.Equal(1, AmbientBackground.LightSize(1), 6);
        Assert.True(AmbientBackground.LightSize(0.3) > 0.6);
    }

    [Fact]
    public void Lights_alive_together_never_add_up_past_the_strongest_one()
    {
        Assert.Equal(new[] { 0.1 }, AmbientBackground.Capped([0.1], 0.22));

        var stacked = AmbientBackground.Capped([0.20, 0.22, 0.10], 0.22);

        Assert.Equal(0.22, stacked.Sum(), 6);
        Assert.True(stacked[1] > stacked[0] && stacked[0] > stacked[2]);
    }

    [Fact]
    public void Without_motion_there_are_no_pulses_and_the_strengths_apply_at_once()
    {
        Sta.Run(() =>
        {
            var policy = new FakeMotionPolicy(allowed: false);
            using var clock = new AmbientClock(policy);
            var background = new AmbientBackground { Palette = EmberPalette.Dark };
            var window = new Window
            {
                Content = background,
                Width = 300,
                Height = 200,
                Left = -10000,
                Top = -10000,
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };
            MotionKit.SetPolicy(window, policy);
            MotionKit.SetClock(window, clock);
            window.Show();
            try
            {
                Sta.Pump(TimeSpan.FromMilliseconds(50));

                background.IsSharing = true;
                background.Pulse(new Point(10, 10));

                Assert.False(background.HasAnimatedProperties);
                Assert.Equal(0, background.LightCount);
                Assert.False(clock.IsRunning);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void With_motion_pulses_make_lights_the_fields_fade_and_the_clock_runs()
    {
        Sta.Run(() =>
        {
            var policy = new FakeMotionPolicy(allowed: true);
            using var clock = new AmbientClock(policy);
            var background = new AmbientBackground { Palette = EmberPalette.Dark };
            var window = OffScreen(background, policy, clock);
            window.Show();
            try
            {
                Sta.Pump(TimeSpan.FromMilliseconds(50));

                background.IsSharing = true;
                background.Pulse(new Point(10, 10));

                Assert.True(background.HasAnimatedProperties);
                Assert.Equal(1, background.LightCount);
                Assert.True(clock.IsRunning);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Closing_the_window_lets_go_of_the_clock()
    {
        Sta.Run(() =>
        {
            var policy = new FakeMotionPolicy(allowed: true);
            using var clock = new AmbientClock(policy);
            var background = new AmbientBackground { Palette = EmberPalette.Dark };
            var window = OffScreen(background, policy, clock);
            window.Show();
            Sta.Pump(TimeSpan.FromMilliseconds(50));
            Assert.True(clock.IsRunning);

            window.Close();
            Sta.Pump(TimeSpan.FromMilliseconds(50));

            Assert.False(clock.IsRunning);
        });
    }

    private static Window OffScreen(AmbientBackground background, FakeMotionPolicy policy, AmbientClock clock)
    {
        var window = new Window
        {
            Content = background,
            Width = 300,
            Height = 200,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
        };
        MotionKit.SetPolicy(window, policy);
        MotionKit.SetClock(window, clock);
        return window;
    }
}
