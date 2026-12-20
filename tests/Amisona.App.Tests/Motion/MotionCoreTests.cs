using System.Windows;
using Amisona.App.Motion;

namespace Amisona.App.Tests.Motion;

public class MotionCoreTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void An_easing_starts_at_zero_and_ends_at_one(double t)
    {
        Assert.Equal(t, new CubicBezierEase(0.2, 0.8, 0.2, 1).Ease(t), 6);
        Assert.Equal(t, new CubicBezierEase(0.34, 1.56, 0.64, 1).Ease(t), 6);
    }

    [Fact]
    public void The_straight_curve_is_linear()
    {
        var linear = new CubicBezierEase(0, 0, 1, 1);

        foreach (var t in new[] { 0.1, 0.25, 0.5, 0.9 })
        {
            Assert.Equal(t, linear.Ease(t), 4);
        }
    }

    [Fact]
    public void Out_decelerates_and_spring_overshoots_then_settles()
    {
        Assert.True(MotionTimings.Out.Ease(0.3) > 0.6);

        var peak = Enumerable.Range(0, 101).Max(i => MotionTimings.Spring.Ease(i / 100.0));
        Assert.InRange(peak, 1.05, 1.2);
        Assert.Equal(1.0, MotionTimings.Spring.Ease(1.0), 6);
    }

    [Fact]
    public void The_timings_are_the_addendums()
    {
        Assert.Equal(150, MotionTimings.Fast.TimeSpan.TotalMilliseconds);
        Assert.Equal(260, MotionTimings.Normal.TimeSpan.TotalMilliseconds);
        Assert.Equal(420, MotionTimings.Slow.TimeSpan.TotalMilliseconds);
    }

    [Fact]
    public void The_system_policy_reports_only_real_changes()
    {
        var setting = true;
        var policy = new SystemMotionPolicy(() => setting);
        var changes = 0;
        policy.Changed += (_, _) => changes++;

        policy.Refresh();
        Assert.Equal(0, changes);

        setting = false;
        policy.Refresh();
        Assert.False(policy.AnimationsAllowed);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Ambient_motion_stops_in_high_contrast()
    {
        var window = new FakeMotionPolicy();
        var highContrast = false;
        using var ambient = new AmbientMotionPolicy(window, () => highContrast);
        var changes = 0;
        ambient.Changed += (_, _) => changes++;
        Assert.True(ambient.AnimationsAllowed);

        highContrast = true;
        ambient.Refresh();
        Assert.False(ambient.AnimationsAllowed);
        Assert.Equal(1, changes);

        window.AnimationsAllowed = false; // already still: no change
        highContrast = false;
        ambient.Refresh();
        Assert.False(ambient.AnimationsAllowed);
        Assert.Equal(1, changes);

        window.AnimationsAllowed = true;
        Assert.True(ambient.AnimationsAllowed);
        Assert.Equal(2, changes);
    }

    [Theory]
    [InlineData(true, true, WindowState.Normal, true)]
    [InlineData(false, true, WindowState.Normal, false)]
    [InlineData(true, false, WindowState.Normal, false)]
    [InlineData(true, true, WindowState.Minimized, false)]
    [InlineData(true, true, WindowState.Maximized, true)]
    public void The_window_moves_only_with_the_setting_on_while_it_shows(bool setting, bool visible, WindowState state, bool expected)
    {
        Assert.Equal(expected, WindowMotionPolicy.Allows(setting, visible, state));
    }

    [Fact]
    public void The_ambient_clock_runs_only_while_motion_is_allowed_and_someone_listens()
    {
        Sta.Run(() =>
        {
            var policy = new FakeMotionPolicy();
            using var clock = new AmbientClock(policy);
            Assert.False(clock.IsRunning);

            var ticks = 0;
            EventHandler onTick = (_, _) => ticks++;
            clock.Tick += onTick;
            Assert.True(clock.IsRunning);
            Sta.Pump(TimeSpan.FromMilliseconds(200));
            Assert.True(ticks > 0);

            policy.AnimationsAllowed = false;
            Assert.False(clock.IsRunning);

            policy.AnimationsAllowed = true;
            Assert.True(clock.IsRunning);

            clock.Tick -= onTick;
            Assert.False(clock.IsRunning);
        });
    }

    [Fact]
    public void The_window_policy_follows_the_system_and_the_window_state_until_disposed()
    {
        Sta.Run(() =>
        {
            var system = new FakeMotionPolicy();
            var window = new Window
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
                Width = 100,
                Height = 100,
                ShowInTaskbar = false,
                ShowActivated = false,
            };
            try
            {
                window.Show();
                var policy = new WindowMotionPolicy(system, window);
                var changes = 0;
                policy.Changed += (_, _) => changes++;
                Assert.True(policy.AnimationsAllowed);

                system.AnimationsAllowed = false;
                Assert.False(policy.AnimationsAllowed);
                Assert.Equal(1, changes);

                system.AnimationsAllowed = true;
                Assert.True(policy.AnimationsAllowed);
                Assert.Equal(2, changes);

                window.WindowState = WindowState.Minimized;
                Assert.False(policy.AnimationsAllowed);
                Assert.Equal(3, changes);

                window.WindowState = WindowState.Normal;
                Assert.True(policy.AnimationsAllowed);
                Assert.Equal(4, changes);

                policy.Dispose();
                system.AnimationsAllowed = false;
                Assert.Equal(4, changes);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void The_motion_kit_properties_are_inherited_by_children()
    {
        Sta.Run(() =>
        {
            var policy = new FakeMotionPolicy();
            using var clock = new AmbientClock(policy);
            var parent = new System.Windows.Controls.StackPanel();
            var child = new System.Windows.Controls.Border();
            parent.Children.Add(child);

            MotionKit.SetPolicy(parent, policy);
            MotionKit.SetClock(parent, clock);

            Assert.Same(policy, MotionKit.GetPolicy(child));
            Assert.Same(clock, MotionKit.GetClock(child));
            Assert.True(MotionKit.Allowed(child));
        });
    }

    [Fact]
    public void A_disposed_ambient_clock_does_not_start_again()
    {
        Sta.Run(() =>
        {
            var clock = new AmbientClock(new FakeMotionPolicy());
            clock.Dispose();

            clock.Tick += (_, _) => { };

            Assert.False(clock.IsRunning);
        });
    }
}
