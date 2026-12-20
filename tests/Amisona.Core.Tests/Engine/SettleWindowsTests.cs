using Amisona.Core.Engine;

namespace Amisona.Core.Tests.Engine;

public class SettleWindowsTests
{
    private readonly FakeClock clock = new();

    [Fact]
    public void An_endpoint_that_became_active_opens_the_window_for_fifteen_seconds()
    {
        var windows = new SettleWindows(clock);
        windows.EndpointBecameActive("b");

        clock.Advance(15);
        Assert.True(windows.IsOpen(new OutputKey(1), "b"));
        clock.Advance(0.5);
        Assert.False(windows.IsOpen(new OutputKey(1), "b"));
        Assert.False(windows.IsOpen(new OutputKey(1), "c"));
    }

    [Fact]
    public void An_output_opened_by_sharing_or_the_user_has_its_own_window()
    {
        var windows = new SettleWindows(clock);
        windows.OpenFor(new OutputKey(1));

        Assert.True(windows.IsOpen(new OutputKey(1), "any"));
        Assert.False(windows.IsOpen(new OutputKey(2), "any"));

        windows.Forget(new OutputKey(1));
        Assert.False(windows.IsOpen(new OutputKey(1), "any"));
    }
}
