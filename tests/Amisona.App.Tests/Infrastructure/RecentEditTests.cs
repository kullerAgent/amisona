using Amisona.App.Infrastructure;

namespace Amisona.App.Tests.Infrastructure;

public class RecentEditTests
{
    private readonly TestClock clock = new();

    [Fact]
    public void Is_active_for_a_second_after_a_change()
    {
        var edit = new RecentEdit(clock.Read);
        edit.Mark();

        clock.Now += 999;
        Assert.True(edit.Active);
        clock.Now += 1;
        Assert.False(edit.Active);
    }

    [Fact]
    public void Is_not_active_before_any_change()
    {
        Assert.False(new RecentEdit(clock.Read).Active);
    }
}
