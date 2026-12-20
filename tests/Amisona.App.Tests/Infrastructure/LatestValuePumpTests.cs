using Amisona.App.Infrastructure;

namespace Amisona.App.Tests.Infrastructure;

public class LatestValuePumpTests
{
    private readonly List<Action> posted = [];
    private readonly List<string> applied = [];
    private readonly LatestValuePump<string> pump;

    public LatestValuePumpTests()
    {
        pump = new LatestValuePump<string>(posted.Add, applied.Add);
    }

    [Fact]
    public void Values_pushed_while_one_waits_replace_it()
    {
        pump.Push("a");
        pump.Push("b");
        pump.Push("c");

        Assert.Single(posted);
        posted[0]();
        Assert.Equal(new[] { "c" }, applied);
    }

    [Fact]
    public void A_value_pushed_after_a_delivery_is_posted_again()
    {
        pump.Push("a");
        posted[0]();
        pump.Push("b");

        Assert.Equal(2, posted.Count);
        posted[1]();
        Assert.Equal(new[] { "a", "b" }, applied);
    }
}
