using Amisona.Core.Engine;

namespace Amisona.Core.Tests.Engine;

public class DebouncerTests
{
    private readonly ImmediateDispatcher dispatcher = new();

    [Fact]
    public void A_burst_of_five_events_runs_only_the_last_action()
    {
        var debouncer = new Debouncer(dispatcher, TimeSpan.FromSeconds(1));
        var ran = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            var push = i;
            debouncer.Push("b", () => ran.Add(push));
        }

        Assert.All(dispatcher.Scheduled, item => Assert.Equal(TimeSpan.FromSeconds(1), item.Delay));
        dispatcher.RunScheduled();

        Assert.Equal(new[] { 4 }, ran);
    }

    [Fact]
    public void Different_devices_are_debounced_separately()
    {
        var debouncer = new Debouncer(dispatcher, TimeSpan.FromSeconds(1));
        var keys = new List<string>();

        debouncer.Push("b", () => keys.Add("b"));
        debouncer.Push("c", () => keys.Add("c"));
        dispatcher.RunScheduled();

        Assert.Equal(new[] { "b", "c" }, keys);
    }

    [Fact]
    public void An_event_after_the_quiet_time_runs_again()
    {
        var debouncer = new Debouncer(dispatcher, TimeSpan.FromSeconds(1));
        var runs = 0;

        debouncer.Push("b", () => runs++);
        dispatcher.RunScheduled();
        debouncer.Push("b", () => runs++);
        dispatcher.RunScheduled();

        Assert.Equal(2, runs);
    }
}
