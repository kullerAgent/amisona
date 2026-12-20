using Amisona.Core.Engine;

namespace Amisona.Core.Hosting;

/// <summary>
/// What the window can ask of the engine. Every call returns at once; the work runs on the engine thread and the
/// result shows up in the next <see cref="SnapshotPublished"/>.
/// </summary>
public interface ISharingEngine
{
    /// <summary>Raised on the engine thread: hand it to the UI thread with BeginInvoke, never Invoke.</summary>
    event Action<EngineSnapshot>? SnapshotPublished;

    void StartSharing();

    void StopSharing();

    void RequestSnapshot();

    /// <summary>True while the window shows: snapshots come ten times a second instead of once.</summary>
    void SetLiveUpdates(bool live);

    void DismissNotice(int noticeId);

    /// <summary>Uses another device as the source; if it is an output, it stops being one (with a notice).</summary>
    void SetSource(string deviceId);

    /// <summary>One-time switch of the Windows output to the source (spec 7: "Make it the Windows output").</summary>
    void MakeSourceWindowsOutput();

    void AddOutput(string deviceId);

    void RemoveOutput(OutputKey key);

    /// <summary>Binds an output to a device picked from its candidates (spec 6.2).</summary>
    void BindOutput(OutputKey key, string deviceId);

    /// <summary>Tries an output in Error again.</summary>
    void RetryOutput(OutputKey key);

    void SetVolume(OutputKey key, int percent);

    void SetDelay(OutputKey key, int milliseconds);

    /// <summary>Plays the chime on one output; never faults (an exception comes back as Failed).</summary>
    Task<TestSoundResult> PlayTestSoundAsync(OutputKey key);

    void SetKeepWindowsOutput(bool keep);

    void SetStartWithWindows(bool start);

    /// <summary>Saves the first-run choices and starts sharing (spec 7, first run).</summary>
    void CompleteFirstRun(string sourceId, IReadOnlyList<string> outputIds, bool makeWindowsOutput);
}
