using Amisona.Core.Windows;

namespace Amisona.Core.Tests.Windows;

public sealed class SerialDispatcherTests
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

    [Fact]
    public void Runs_posted_work_in_order_on_one_thread()
    {
        using var dispatcher = new SerialDispatcher();
        var order = new List<int>();
        var threads = new HashSet<int>();

        for (var i = 0; i < 100; i++)
        {
            var n = i;
            dispatcher.Post(() =>
            {
                order.Add(n);
                threads.Add(Environment.CurrentManagedThreadId);
            });
        }

        dispatcher.Invoke(() => { });
        Assert.Equal(Enumerable.Range(0, 100), order);
        Assert.Single(threads);
        Assert.DoesNotContain(Environment.CurrentManagedThreadId, threads);
    }

    [Fact]
    public async Task Scheduled_work_runs_later()
    {
        using var dispatcher = new SerialDispatcher();
        var onEngineThread = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        dispatcher.Schedule(TimeSpan.FromMilliseconds(50), () => onEngineThread.SetResult(dispatcher.IsEngineThread));

        Assert.True(await onEngineThread.Task.WaitAsync(WaitLimit));
    }

    [Fact]
    public async Task Scheduled_work_with_a_negative_delay_runs_straight_away()
    {
        using var dispatcher = new SerialDispatcher();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        dispatcher.Schedule(TimeSpan.FromSeconds(-5), () => done.SetResult());

        await done.Task.WaitAsync(WaitLimit);
    }

    [Fact]
    public void Invoke_returns_the_result_and_rethrows()
    {
        using var dispatcher = new SerialDispatcher();

        Assert.Equal(42, dispatcher.Invoke(() => 42));
        Assert.Throws<InvalidOperationException>(() => dispatcher.Invoke<int>(() => throw new InvalidOperationException()));
    }

    [Fact]
    public async Task A_nested_Invoke_on_the_engine_thread_runs_directly()
    {
        using var dispatcher = new SerialDispatcher();

        // Posting the inner call and waiting for it from the engine thread itself would deadlock.
        var result = await Task.Run(() => dispatcher.Invoke(() => dispatcher.Invoke(() => 7))).WaitAsync(WaitLimit);

        Assert.Equal(7, result);
    }

    [Fact]
    public void A_failing_work_item_does_not_stop_the_thread()
    {
        var errors = new List<Exception>();
        using var dispatcher = new SerialDispatcher(errors.Add);

        dispatcher.Post(() => throw new InvalidOperationException("boom"));

        Assert.Equal(1, dispatcher.Invoke(() => 1));
        Assert.Single(errors);
    }

    [Fact]
    public async Task A_failing_error_sink_does_not_stop_the_thread()
    {
        var sinkCalls = 0;
        using var dispatcher = new SerialDispatcher(_ =>
        {
            Interlocked.Increment(ref sinkCalls);
            throw new InvalidOperationException("sink failed");
        });

        dispatcher.Post(() => throw new InvalidOperationException("first"));
        dispatcher.Post(() => throw new InvalidOperationException("second"));

        Assert.Equal(1, await Task.Run(() => dispatcher.Invoke(() => 1)).WaitAsync(WaitLimit));
        Assert.Equal(2, Volatile.Read(ref sinkCalls));
    }

    [Fact]
    public void Work_queued_before_Dispose_still_runs()
    {
        var dispatcher = new SerialDispatcher();
        var ran = false;
        dispatcher.Post(() => ran = true);

        dispatcher.Dispose();

        Assert.True(ran);
    }

    [Fact]
    public async Task Dispose_cancels_pending_scheduled_work()
    {
        var dispatcher = new SerialDispatcher();
        using var ran = new ManualResetEventSlim();
        dispatcher.Schedule(TimeSpan.FromMilliseconds(300), ran.Set);

        dispatcher.Dispose();
        await Task.Delay(800);

        Assert.False(ran.IsSet);
    }

    [Fact]
    public async Task Posts_after_Dispose_are_dropped_without_throwing()
    {
        var dispatcher = new SerialDispatcher();
        dispatcher.Dispose();
        using var ran = new ManualResetEventSlim();

        var error = Record.Exception(() =>
        {
            dispatcher.Post(ran.Set);
            dispatcher.Schedule(TimeSpan.Zero, ran.Set);
        });

        // A scheduled item would only be posted when its timer fires, so give it time to.
        await Task.Delay(200);

        Assert.Null(error);
        Assert.False(ran.IsSet);
    }

    [Fact]
    public async Task Invoke_after_Dispose_throws_instead_of_hanging()
    {
        var dispatcher = new SerialDispatcher();
        dispatcher.Dispose();

        await Task.Run(() => Assert.Throws<ObjectDisposedException>(() => dispatcher.Invoke(() => 1))).WaitAsync(WaitLimit);
    }
}
