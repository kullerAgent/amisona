using System.Windows;
using Amisona.App.Controls;

namespace Amisona.App.Tests.Controls;

public class SignalControlsTests
{
    [Fact]
    public void An_elbow_leaves_the_bus_above_the_port_and_turns_out_to_it()
    {
        var (start, corner, turned, end) = PatchCables.Elbow(16, new Point(40, 100));

        Assert.Equal(new Point(16, 88), start);
        Assert.Equal(new Point(16, 100), corner);
        Assert.Equal(new Point(28, 100), turned);
        Assert.Equal(new Point(40, 100), end);
    }

    [Fact]
    public void The_level_history_keeps_the_newest_levels_in_order_and_rests_while_nothing_flows()
    {
        Sta.Run(() =>
        {
            var history = new LevelHistory { IsLive = true };
            foreach (var level in new[] { 0.2, 0.5, 0.9 })
            {
                history.Level = level;
                history.Sample();
            }

            Assert.Equal(LevelHistory.Bars, history.History.Count);
            Assert.Equal(new[] { 0.2, 0.5, 0.9 }, history.History.TakeLast(3));

            history.IsLive = false;
            history.Sample();
            Assert.Equal(0, history.History[^1]);
        });
    }

    [Fact]
    public void The_level_history_keeps_only_the_newest_bars_in_order_once_it_is_full()
    {
        Sta.Run(() =>
        {
            var history = new LevelHistory { IsLive = true };
            for (var i = 1; i <= LevelHistory.Bars + 10; i++)
            {
                history.Level = i / 100.0;
                history.Sample();
            }

            var expected = Enumerable.Range(11, LevelHistory.Bars).Select(i => i / 100.0);
            Assert.Equal(expected, history.History);
        });
    }

    [Fact]
    public void Clearing_the_level_history_drops_the_old_bars()
    {
        Sta.Run(() =>
        {
            var history = new LevelHistory { IsLive = true, Level = 0.8 };
            history.Sample();
            history.Clear();

            Assert.All(history.History, level => Assert.Equal(0, level));
        });
    }

    [Fact]
    public void A_new_branch_fades_in_as_long_as_a_tile_grows_in()
    {
        Assert.Equal(0, PatchCables.BranchOpacity(TimeSpan.Zero), 6);
        Assert.True(PatchCables.BranchOpacity(PatchCables.BranchFade / 2) is > 0.5 and < 1);
        Assert.Equal(1, PatchCables.BranchOpacity(PatchCables.BranchFade), 6);
        Assert.Equal(1, PatchCables.BranchOpacity(TimeSpan.FromSeconds(5)), 6);
    }

    [Theory]
    [InlineData(300, 34)]
    [InlineData(169, 34)]
    [InlineData(100, 20)]
    [InlineData(4, 1)]
    [InlineData(3, 0)]
    public void A_narrow_history_shows_only_the_newest_bars_that_fit(double width, int bars)
    {
        Assert.Equal(bars, LevelHistory.BarsThatFit(width));
    }

    [Fact]
    public void A_bar_is_never_shorter_than_its_minimum_nor_taller_than_the_control()
    {
        Assert.Equal(4, LevelHistory.BarHeight(0, 40));
        Assert.Equal(20, LevelHistory.BarHeight(0.5, 40));
        Assert.Equal(40, LevelHistory.BarHeight(1.3, 40));
    }

    [Fact]
    public void A_halo_ring_grows_from_the_edge_and_fades_and_the_dot_breathes_five_pixels()
    {
        Assert.Equal((0.94, 0.75), AmbientRings.HaloRing(0));
        var (size, opacity) = AmbientRings.HaloRing(1);
        Assert.Equal(1.5, size, 6);
        Assert.Equal(0, opacity, 6);

        Assert.Equal(0, AmbientRings.BreatheReach(TimeSpan.Zero), 6);
        Assert.Equal(5, AmbientRings.BreatheReach(TimeSpan.FromSeconds(1.2)), 6);
    }
}
