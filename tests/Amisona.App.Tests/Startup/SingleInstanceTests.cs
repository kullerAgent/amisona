using Amisona.App.Startup;

namespace Amisona.App.Tests.Startup;

public class SingleInstanceTests
{
    private readonly string name = "Amisona-tests-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void A_second_copy_is_refused_and_asks_the_first_to_show_itself()
    {
        using var activated = new ManualResetEventSlim();
        using var first = SingleInstance.TryClaim(name, activated.Set);

        var second = SingleInstance.TryClaim(name, () => { });

        Assert.NotNull(first);
        Assert.Null(second);
        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_second_copy_started_at_sign_in_leaves_the_first_alone()
    {
        using var activated = new ManualResetEventSlim();
        using var first = SingleInstance.TryClaim(name, activated.Set);

        var second = SingleInstance.TryClaim(name, () => { }, activateExisting: false);

        Assert.Null(second);
        Assert.False(activated.Wait(TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public void The_name_is_free_again_once_the_first_copy_exits()
    {
        SingleInstance.TryClaim(name, () => { })!.Dispose();

        using var again = SingleInstance.TryClaim(name, () => { });

        Assert.NotNull(again);
    }

    [Fact]
    public void The_name_is_free_the_moment_a_copy_lets_go()
    {
        // Letting go a moment late shows up only about once in 2,000 tries, so one try proves nothing.
        for (var i = 0; i < 10_000; i++)
        {
            SingleInstance.TryClaim(name, () => { })!.Dispose();

            using var again = SingleInstance.TryClaim(name, () => { });

            Assert.True(again is not null, $"The name was still taken on try {i + 1}.");
        }
    }
}
