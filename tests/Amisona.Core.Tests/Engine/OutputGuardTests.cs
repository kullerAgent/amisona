using Amisona.Core.Devices;
using Amisona.Core.Engine;

namespace Amisona.Core.Tests.Engine;

public class OutputGuardTests
{
    private readonly FakeCatalog catalog = new();
    private readonly FakeClock clock = new();
    private readonly FakeDefaultSetter setter;
    private readonly OutputGuard guard;
    private readonly List<string?> acted = [];

    public OutputGuardTests()
    {
        setter = new FakeDefaultSetter(catalog);
        catalog.Add("src", "Headphones (Headphones A)");
        catalog.Add("b", "Headphones (My Earbuds)", EndpointState.Unplugged);
        catalog.ChangeDefault("src");
        guard = new OutputGuard(catalog, setter, clock, new ImmediateDispatcher())
        {
            Enabled = true,
            CaptureDeviceId = "src",
        };
        guard.Acted += acted.Add;
    }

    [Fact]
    public void Switches_back_when_Windows_moves_the_output_right_after_a_device_connects()
    {
        catalog.SetState("b", EndpointState.Active);
        clock.Advance(2);
        catalog.ChangeDefault("b");

        Assert.Equal(new[] { "src" }, setter.Calls);
        Assert.Equal("src", catalog.DefaultOutputId);
        Assert.Equal(new string?[] { "b" }, acted);
    }

    [Fact]
    public void Switches_back_when_the_change_arrives_just_before_the_device_connects()
    {
        catalog.ChangeDefault("b");
        clock.Advance(2);
        catalog.SetState("b", EndpointState.Active);

        Assert.Equal(new[] { "src" }, setter.Calls);
    }

    [Fact]
    public void Leaves_a_change_alone_when_no_device_connected_nearby()
    {
        catalog.SetState("b", EndpointState.Active);
        clock.Advance(10);
        catalog.ChangeDefault("b");
        clock.Advance(10);

        Assert.Empty(setter.Calls);
    }

    [Fact]
    public void Leaves_a_change_alone_when_the_device_connects_much_later()
    {
        catalog.ChangeDefault("b");
        clock.Advance(10);
        catalog.SetState("b", EndpointState.Active);

        Assert.Empty(setter.Calls);
    }

    [Fact]
    public void Ignores_the_events_its_own_switch_causes()
    {
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");

        // The fake setter reports the switch to "src" twice, like Windows does; neither event starts another switch.
        Assert.Single(setter.Calls);
        Assert.Equal(new string?[] { "b" }, acted);
    }

    [Fact]
    public void Ignores_a_duplicated_event_that_arrives_before_the_guard_acts()
    {
        var queue = new QueueDispatcher();
        using var queued = CreateGuard(setter, queue);
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");
        catalog.ChangeDefault("b");

        queue.Flush();

        Assert.Single(setter.Calls);
        Assert.Equal(new string?[] { "b" }, acted);
    }

    [Fact]
    public void Reverts_a_second_move_right_after_a_switch_back()
    {
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");
        clock.Advance(0.5);

        catalog.ChangeDefault("b");

        Assert.Equal(new[] { "src", "src" }, setter.Calls);
        Assert.Equal(new string?[] { "b", "b" }, acted);
        Assert.Equal("src", catalog.DefaultOutputId);
    }

    [Fact]
    public void Reverts_a_second_move_that_is_queued_behind_the_events_of_the_switch_back()
    {
        // Like Windows, the switch-back's own events arrive later; Windows moves again before the guard sees them.
        var queue = new QueueDispatcher();
        var lagging = new LaggingSetter(catalog, queue) { AfterFirstSwitch = () => catalog.ChangeDefault("b") };
        using var queued = CreateGuard(lagging, queue);
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");

        queue.Flush();

        Assert.Equal(new[] { "src", "src" }, lagging.Calls);
        Assert.Equal(new string?[] { "b", "b" }, acted);
        Assert.Equal("src", catalog.DefaultOutputId);
    }

    [Fact]
    public void Reverts_a_burst_of_two_moves_to_different_devices()
    {
        // Windows moves twice while the engine thread is busy: only the move that stuck is acted on.
        var queue = new QueueDispatcher();
        var lagging = new LaggingSetter(catalog, queue);
        using var queued = CreateGuard(lagging, queue);
        catalog.Add("c", "Speakers (Speaker C)");
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");
        catalog.ChangeDefault("c");

        queue.Flush();

        Assert.Equal(new[] { "src" }, lagging.Calls);
        Assert.Equal(new string?[] { "c" }, acted);
        Assert.Equal("src", catalog.DefaultOutputId);
    }

    [Fact]
    public void Treats_a_repeated_event_as_one_change()
    {
        catalog.ChangeDefault("b");
        clock.Advance(2.5);
        catalog.ChangeDefault("b");
        clock.Advance(2.5);
        catalog.SetState("b", EndpointState.Active);

        Assert.Empty(setter.Calls);
    }

    [Fact]
    public void Does_not_revert_a_change_the_default_has_moved_on_from()
    {
        var queue = new QueueDispatcher();
        using var queued = CreateGuard(setter, queue);
        catalog.Add("c", "Speaker (Speaker C)");
        catalog.ChangeDefault("b");
        queue.Flush();

        clock.Advance(2);
        catalog.SetState("b", EndpointState.Active);
        clock.Advance(4);
        catalog.ChangeDefault("c");
        queue.Flush();

        Assert.Empty(setter.Calls);
        Assert.Equal("c", catalog.DefaultOutputId);
    }

    [Theory]
    [InlineData(2.9, 1)]
    [InlineData(3.1, 0)]
    public void Reverts_a_change_only_within_the_window_after_a_device_connects(double seconds, int expectedSwitches)
    {
        catalog.SetState("b", EndpointState.Active);
        clock.Advance(seconds);
        catalog.ChangeDefault("b");

        Assert.Equal(expectedSwitches, setter.Calls.Count);
    }

    [Theory]
    [InlineData(2.9, 1)]
    [InlineData(3.1, 0)]
    public void Reverts_a_change_only_within_the_window_before_a_device_connects(double seconds, int expectedSwitches)
    {
        catalog.ChangeDefault("b");
        clock.Advance(seconds);
        catalog.SetState("b", EndpointState.Active);

        Assert.Equal(expectedSwitches, setter.Calls.Count);
    }

    [Fact]
    public void Times_events_when_they_arrive_not_when_they_are_handled()
    {
        var queue = new QueueDispatcher();
        using var queued = CreateGuard(setter, queue);
        catalog.ChangeDefault("b");
        clock.Advance(10);
        catalog.SetState("b", EndpointState.Active);

        queue.Flush();

        Assert.Empty(setter.Calls);
    }

    [Fact]
    public void Does_nothing_while_the_capture_device_is_away()
    {
        catalog.SetState("src", EndpointState.Unplugged);
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");

        Assert.Empty(setter.Calls);
    }

    [Fact]
    public void Makes_the_returning_capture_device_the_default()
    {
        catalog.SetState("src", EndpointState.Unplugged);
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");
        clock.Advance(30);

        catalog.SetState("src", EndpointState.Active);

        Assert.Equal(new[] { "src" }, setter.Calls);
        Assert.Equal(new string?[] { null }, acted);
    }

    [Fact]
    public void Does_nothing_when_disabled()
    {
        guard.Enabled = false;
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");

        Assert.Empty(setter.Calls);
    }

    [Fact]
    public void Leaves_the_returning_capture_device_alone_when_disabled()
    {
        guard.Enabled = false;
        catalog.SetState("src", EndpointState.Unplugged);
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");
        clock.Advance(30);

        catalog.SetState("src", EndpointState.Active);

        Assert.Empty(setter.Calls);
        Assert.Equal("b", catalog.DefaultOutputId);
    }

    [Fact]
    public void Reports_a_failed_switch_and_not_an_action()
    {
        var failed = new List<string>();
        using var failing = CreateGuard(new ThrowingSetter(), new ImmediateDispatcher());
        failing.Failed += failed.Add;

        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");

        Assert.Equal(new[] { "no access" }, failed);
        Assert.Empty(acted);
    }

    [Fact]
    public void A_throwing_Acted_subscriber_is_not_reported_as_a_failed_switch()
    {
        var failed = new List<string>();
        guard.Failed += failed.Add;
        guard.Acted += _ => throw new InvalidOperationException("subscriber bug");
        catalog.SetState("b", EndpointState.Active);

        // The subscriber's exception goes to the dispatcher's error sink; here that is the caller.
        Assert.Throws<InvalidOperationException>(() => catalog.ChangeDefault("b"));

        Assert.Empty(failed);
        Assert.Equal(new[] { "src" }, setter.Calls);
        Assert.Equal("src", catalog.DefaultOutputId);
    }

    [Fact]
    public void Does_nothing_for_events_after_Dispose()
    {
        guard.Dispose();

        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");

        Assert.Empty(setter.Calls);
        Assert.Empty(acted);
    }

    [Fact]
    public void Does_nothing_for_events_that_were_queued_before_Dispose()
    {
        var queue = new QueueDispatcher();
        var queued = CreateGuard(setter, queue);
        catalog.SetState("b", EndpointState.Active);
        catalog.ChangeDefault("b");

        queued.Dispose();
        queue.Flush();

        Assert.Empty(setter.Calls);
        Assert.Empty(acted);
    }

    [Fact]
    public void Drops_a_default_change_queued_before_Dispose_after_the_activation_was_handled()
    {
        var queue = new QueueDispatcher();
        var queued = CreateGuard(setter, queue);
        catalog.SetState("b", EndpointState.Active);
        queue.Flush();
        catalog.ChangeDefault("b");

        queued.Dispose();
        queue.Flush();

        Assert.Empty(setter.Calls);
        Assert.Empty(acted);
    }

    [Fact]
    public void Drops_an_activation_queued_before_Dispose_after_the_default_change_was_handled()
    {
        var queue = new QueueDispatcher();
        var queued = CreateGuard(setter, queue);
        catalog.ChangeDefault("b");
        queue.Flush();
        catalog.SetState("b", EndpointState.Active);

        queued.Dispose();
        queue.Flush();

        Assert.Empty(setter.Calls);
        Assert.Empty(acted);
    }

    /// <summary>Replaces the guard from the constructor (it stops listening) with one using these collaborators.</summary>
    private OutputGuard CreateGuard(IDefaultOutputSetter withSetter, IEngineDispatcher withDispatcher)
    {
        guard.Dispose();
        var created = new OutputGuard(catalog, withSetter, clock, withDispatcher)
        {
            Enabled = true,
            CaptureDeviceId = "src",
        };
        created.Acted += acted.Add;
        return created;
    }

    /// <summary>Holds posted work until <see cref="Flush"/>, like the real engine thread's queue.</summary>
    private sealed class QueueDispatcher : IEngineDispatcher
    {
        private readonly Queue<Action> queue = new();

        public void Post(Action action) => queue.Enqueue(action);

        public void Schedule(TimeSpan delay, Action action)
        {
        }

        public void Flush()
        {
            while (queue.TryDequeue(out var action))
            {
                action();
            }
        }
    }

    /// <summary>
    /// Like Windows: setting the default doesn't report it at once. The two change events (Windows sends each one
    /// twice) wait in the engine queue behind whatever is already there, and the catalog's default changes only
    /// when they are raised.
    /// </summary>
    private sealed class LaggingSetter(FakeCatalog catalog, QueueDispatcher queue) : IDefaultOutputSetter
    {
        public List<string> Calls { get; } = [];

        /// <summary>Queued once, right after the first switch's events: Windows moving again.</summary>
        public Action? AfterFirstSwitch { get; set; }

        public void SetDefault(string deviceId)
        {
            Calls.Add(deviceId);
            queue.Post(() => catalog.ChangeDefault(deviceId));
            queue.Post(() => catalog.ChangeDefault(deviceId));
            if (AfterFirstSwitch is { } after)
            {
                AfterFirstSwitch = null;
                queue.Post(after);
            }
        }
    }

    /// <summary>A setter that fails, like a Windows call that is refused.</summary>
    private sealed class ThrowingSetter : IDefaultOutputSetter
    {
        public void SetDefault(string deviceId) => throw new InvalidOperationException("no access");
    }
}
