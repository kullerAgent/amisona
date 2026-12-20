using System.Globalization;
using System.Text;

namespace Amisona.Core.Logging;

public interface ILog
{
    void Info(string message);

    void Error(string message, Exception? error = null);
}

/// <summary>Logs nothing; for hosts and tests that don't need a log.</summary>
public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();

    public void Info(string message)
    {
    }

    public void Error(string message, Exception? error = null)
    {
    }
}

/// <summary>
/// The app's rolling text log (spec 6.8): one file per day, Amisona-yyyy-MM-dd.log, kept for 7 days. Safe to
/// use from any thread. Writing never throws: a log that can't be written is skipped.
/// </summary>
public sealed class FileLog : ILog
{
    public const int KeepDays = 7;
    private const string Prefix = "Amisona-";
    private const int IndentWidth = 4;
    private const int MaxDepth = 8;
    private const int MaxCauses = 32;

    private readonly Func<DateTime> now;
    private readonly object gate = new();
    private DateTime currentDay;

    public FileLog(string folder, Func<DateTime>? now = null)
    {
        Folder = folder;
        this.now = now ?? (() => DateTime.Now);
    }

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Amisona", "logs");

    public string Folder { get; }

    public void Info(string message) => Write("INFO ", message);

    public void Error(string message, Exception? error = null) =>
        Write("ERROR", error is null ? message : Describe(message, error));

    /// <summary>
    /// What went wrong and why: the first line names the error and its HRESULT, and each error (the inner ones
    /// too, every one of an AggregateException's) is followed by its own stack trace, indented one level deeper than
    /// its "Caused by" line, so an entry copied from the log carries the whole cause. Only the first MaxDepth levels
    /// and MaxCauses causes are shown: a chain of thousands would overflow the stack, and errors that hold each
    /// other twice over would run out of memory.
    /// </summary>
    private static string Describe(string message, Exception error)
    {
        var text = new StringBuilder(message).Append(": ");
        var causesShown = 0;
        Append(text, error, 0, ref causesShown);
        return text.ToString();
    }

    private static void Append(StringBuilder text, Exception error, int level, ref int causesShown)
    {
        if (level > 0)
        {
            text.Append(Environment.NewLine).Append(' ', IndentWidth * level).Append("Caused by ");
        }

        text.Append(ReadSummary(error));
        foreach (var line in ReadStack(error))
        {
            text.Append(Environment.NewLine).Append(' ', IndentWidth * (level + 1)).Append(line);
        }

        // Neither InnerException nor InnerExceptions can be overridden, so reading them is safe.
        IReadOnlyList<Exception> causes = error is AggregateException aggregate ? aggregate.InnerExceptions : error.InnerException is { } inner ? [inner] : [];
        foreach (var cause in causes)
        {
            if (level >= MaxDepth || causesShown >= MaxCauses)
            {
                text.Append(Environment.NewLine).Append(' ', IndentWidth * (level + 1)).Append("... more causes not shown");
                return;
            }

            causesShown++;
            Append(text, cause, level + 1, ref causesShown);
        }
    }

    // Message and StackTrace are virtual, so some exception type may throw from them. The log must never take the
    // app down, and one unreadable part shouldn't hide the others, so each is read on its own.
    private static string ReadSummary(Exception error)
    {
        try
        {
            return Summary(error);
        }
        catch (Exception)
        {
            return $"{error.GetType().Name} (details unavailable)";
        }
    }

    private static string[] ReadStack(Exception error)
    {
        try
        {
            // Null for an exception that was never thrown.
            return error.StackTrace?.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>
    /// "Type: message (0xHRESULT)", the code in the same form the window shows it; left out when the message
    /// already has it, as in AudioErrors.
    /// </summary>
    private static string Summary(Exception error)
    {
        var code = string.Create(CultureInfo.InvariantCulture, $"0x{unchecked((uint)error.HResult):X8}");
        var message = error.Message;
        var shown = message.Contains(code, StringComparison.OrdinalIgnoreCase) ? message : $"{message} ({code})";
        return $"{error.GetType().Name}: {shown}";
    }

    private void Write(string level, string message)
    {
        lock (gate)
        {
            var time = now();
            try
            {
                if (time.Date != currentDay)
                {
                    Directory.CreateDirectory(Folder);
                    DeleteOldFiles(time.Date);
                    currentDay = time.Date; // only now: if the folder couldn't be made, the next line tries again
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The folder couldn't be made or listed; the line below may still go in.
            }

            try
            {
                // Invariant: another calendar (Thai, Persian) would name the files with another year, so the
                // clean-up, which reads Gregorian dates, would keep old files forever or delete today's.
                File.AppendAllText(
                    Path.Combine(Folder, string.Create(CultureInfo.InvariantCulture, $"{Prefix}{time:yyyy-MM-dd}.log")),
                    string.Create(CultureInfo.InvariantCulture, $"{time:yyyy-MM-dd HH:mm:ss.fff}  {level}  {message}{Environment.NewLine}"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Skipped: the log must never take the app down.
            }
        }
    }

    /// <summary>Keeps <paramref name="today"/>'s file and the six before it.</summary>
    private void DeleteOldFiles(DateTime today)
    {
        var oldest = today.AddDays(-(KeepDays - 1));
        foreach (var file in Directory.EnumerateFiles(Folder, $"{Prefix}*.log"))
        {
            var day = Path.GetFileNameWithoutExtension(file)[Prefix.Length..];
            if (DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && date < oldest)
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Open in another program: it goes on a later day.
                }
            }
        }
    }
}
