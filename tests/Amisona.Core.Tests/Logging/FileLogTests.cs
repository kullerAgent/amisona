using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Amisona.Core.Logging;

namespace Amisona.Core.Tests.Logging;

public sealed class FileLogTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "amisona-log-tests-" + Guid.NewGuid().ToString("N"));
    private DateTime now = new(2026, 10, 30, 21, 5, 1, 123);

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private FileLog Create() => new(folder, () => now);

    private string[] Lines(string day) => File.ReadAllLines(Path.Combine(folder, $"Amisona-{day}.log"));

    [Fact]
    public void Writes_one_file_per_day_with_time_and_level()
    {
        // The same in every culture: a Thai calendar would make it 2569, and Finnish writes 21.05.01.
        var culture = CultureInfo.CurrentCulture;
        foreach (var name in new[] { "th-TH", "fi-FI" })
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            try
            {
                Create().Info("Sharing started");
            }
            finally
            {
                CultureInfo.CurrentCulture = culture;
            }
        }

        Assert.All(Lines("2026-10-30"), line => Assert.Equal("2026-10-30 21:05:01.123  INFO   Sharing started", line));
        Assert.Equal(2, Lines("2026-10-30").Length);
    }

    [Fact]
    public void Errors_include_the_exception()
    {
        Create().Error("Couldn't open Speaker C", new InvalidOperationException("device busy"));

        // An exception that was never thrown has no inner cause and no stack: just the one line, with its HRESULT.
        Assert.Equal("2026-10-30 21:05:01.123  ERROR  Couldn't open Speaker C: InvalidOperationException: device busy (0x80131509)", Lines("2026-10-30").Single());
    }

    [Fact]
    public void Errors_include_the_error_code_the_inner_causes_and_the_stack()
    {
        try
        {
            ThrowWithInnerCause();
        }
        catch (InvalidOperationException error)
        {
            Create().Error("Unhandled error", error);
        }

        var lines = Lines("2026-10-30");
        Assert.Equal("2026-10-30 21:05:01.123  ERROR  Unhandled error: InvalidOperationException: outer (0x80131509)", lines[0]);
        Assert.Contains(lines, line => line == "    Caused by COMException: device went away (0x88890004)");
        Assert.Contains(lines[1..], line => line.StartsWith("    at ", StringComparison.Ordinal) && line.Contains(nameof(ThrowWithInnerCause), StringComparison.Ordinal));
    }

    private static void ThrowWithInnerCause() =>
        throw new InvalidOperationException("outer", new COMException("device went away", unchecked((int)0x88890004)));

    [Fact]
    public void Every_inner_error_of_an_aggregate_is_logged_with_its_own_stack()
    {
        // The unobserved-task handler's kind of error: an AggregateException that was never thrown itself.
        var aggregate = new AggregateException(Thrown(ThrowFirst), Thrown(ThrowSecond));

        Create().Error("Unobserved task error", aggregate);

        var lines = Lines("2026-10-30");
        Assert.StartsWith("2026-10-30 21:05:01.123  ERROR  Unobserved task error: AggregateException: ", lines[0], StringComparison.Ordinal);
        Assert.Contains(lines, line => line == "    Caused by InvalidOperationException: first failed (0x80131509)");
        Assert.Contains(lines, line => line == "    Caused by FormatException: second failed (0x80131537)");
        Assert.Contains(lines, line => line.StartsWith("        at ", StringComparison.Ordinal) && line.Contains(nameof(ThrowFirst), StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("        at ", StringComparison.Ordinal) && line.Contains(nameof(ThrowSecond), StringComparison.Ordinal));
    }

    [Fact]
    public void The_real_throw_site_behind_a_wrapper_is_logged()
    {
        // Like a TargetInvocationException: the wrapper's own stack points at the reflection call, the inner one at the cause.
        var wrapper = Thrown(() => throw new TargetInvocationException(Thrown(ThrowFirst)));

        Create().Error("Unhandled error", wrapper);

        Assert.Contains(Lines("2026-10-30"), line => line.StartsWith("        at ", StringComparison.Ordinal) && line.Contains(nameof(ThrowFirst), StringComparison.Ordinal));
    }

    private static Exception Thrown(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            return error;
        }

        throw new InvalidOperationException("The action should have thrown.");
    }

    private static void ThrowFirst() => throw new InvalidOperationException("first failed");

    private static void ThrowSecond() => throw new FormatException("second failed");

    [Fact]
    public void An_exception_that_cannot_be_read_does_not_stop_the_line_from_being_written()
    {
        Create().Error("Couldn't open Speaker C", new UnreadableException());

        Assert.Equal("2026-10-30 21:05:01.123  ERROR  Couldn't open Speaker C: UnreadableException (details unavailable)", Lines("2026-10-30").Single());
    }

    private sealed class UnreadableException : Exception
    {
        public override string Message => throw new InvalidOperationException("Message can't be read.");
    }

    [Fact]
    public void An_unreadable_stack_keeps_the_readable_message()
    {
        Create().Error("Couldn't open Speaker C", new UnreadableStackException());

        Assert.Equal("2026-10-30 21:05:01.123  ERROR  Couldn't open Speaker C: UnreadableStackException: it failed (0x80131500)", Lines("2026-10-30").Single());
    }

    private sealed class UnreadableStackException() : Exception("it failed")
    {
        public override string? StackTrace => throw new InvalidOperationException("Stack can't be read.");
    }

    private const string MoreCauses = "... more causes not shown";

    private static int CausesShown(string[] lines) => lines.Count(line => line.TrimStart().StartsWith("Caused by ", StringComparison.Ordinal));

    /// <summary>Never thrown, so it has no stack, and building it takes no recursion: one error wrapping the next.</summary>
    private static Exception Chain(int depth)
    {
        Exception error = new InvalidOperationException("cause 0");
        for (var i = 1; i < depth; i++)
        {
            error = new InvalidOperationException($"cause {i}", error);
        }

        return error;
    }

    [Fact]
    public void A_long_chain_of_causes_is_cut_off_after_eight_levels()
    {
        Create().Error("Unhandled error", Chain(50));

        var lines = Lines("2026-10-30");
        Assert.Equal(8, CausesShown(lines));
        Assert.Single(lines, line => line.Trim() == MoreCauses);
    }

    [Fact]
    public void A_very_deep_chain_of_causes_does_not_overflow_the_stack()
    {
        Create().Error("Unhandled error", Chain(10_000));

        Assert.Contains(Lines("2026-10-30"), line => line.Trim() == MoreCauses);
    }

    [Fact]
    public void An_aggregate_with_many_errors_shows_only_the_first_32()
    {
        Create().Error("Unobserved task error", new AggregateException(Enumerable.Range(0, 100).Select(i => new InvalidOperationException($"error {i}"))));

        var lines = Lines("2026-10-30");
        Assert.Equal(32, CausesShown(lines));
        Assert.Contains(lines, line => line.Trim() == MoreCauses);
    }

    [Fact]
    public void Aggregates_that_hold_the_same_error_twice_do_not_blow_up_the_entry()
    {
        // Every level doubles the number of paths down: 2^12 here, 2^20 and an out-of-memory without a limit.
        Exception error = new InvalidOperationException("leaf");
        for (var i = 0; i < 12; i++)
        {
            error = new AggregateException(error, error);
        }

        Create().Error("Unobserved task error", error);

        var lines = Lines("2026-10-30");
        Assert.True(CausesShown(lines) <= 32);
        Assert.Contains(lines, line => line.Trim() == MoreCauses);
    }

    [Fact]
    public void The_error_code_is_not_repeated_when_the_message_already_has_it()
    {
        Create().Error("Couldn't list devices", new COMException("Element not found. (0x80070490)", unchecked((int)0x80070490)));

        Assert.Equal("2026-10-30 21:05:01.123  ERROR  Couldn't list devices: COMException: Element not found. (0x80070490)", Lines("2026-10-30").Single());
    }

    [Fact]
    public void Keeps_seven_days_of_logs()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Amisona-2026-10-23.log"), "old");
        File.WriteAllText(Path.Combine(folder, "Amisona-2026-10-24.log"), "kept");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a log");

        Create().Info("hello");

        Assert.False(File.Exists(Path.Combine(folder, "Amisona-2026-10-23.log")));
        Assert.True(File.Exists(Path.Combine(folder, "Amisona-2026-10-24.log")));
        Assert.True(File.Exists(Path.Combine(folder, "notes.txt")));
    }

    [Fact]
    public void A_new_day_starts_a_new_file_and_clears_old_ones()
    {
        var log = Create();
        log.Info("day one");

        now = new DateTime(2026, 11, 6, 9, 0, 0);
        log.Info("a week later");

        Assert.False(File.Exists(Path.Combine(folder, "Amisona-2026-10-30.log")));
        Assert.Single(Lines("2026-11-06"));
    }

    [Fact]
    public void An_old_log_open_in_another_program_stays_and_the_line_is_still_written()
    {
        Directory.CreateDirectory(folder);
        var open = Path.Combine(folder, "Amisona-2026-10-01.log");
        File.WriteAllText(open, "old");
        File.WriteAllText(Path.Combine(folder, "Amisona-2026-10-02.log"), "old");

        using (File.Open(open, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Create().Info("hello");
        }

        Assert.True(File.Exists(open));
        Assert.False(File.Exists(Path.Combine(folder, "Amisona-2026-10-02.log")));
        Assert.Single(Lines("2026-10-30"));
    }

    [Fact]
    public void Writing_never_throws_when_the_log_cannot_be_written()
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "Amisona-2026-10-30.log");
        using var locked = File.Open(path, FileMode.Create, FileAccess.Write, FileShare.None);

        Create().Info("skipped");
    }
}
