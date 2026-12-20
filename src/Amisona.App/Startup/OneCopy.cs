namespace Amisona.App.Startup;

public enum OneCopyResult
{
    /// <summary>This copy holds both names and may run.</summary>
    Claimed,

    /// <summary>Another copy with the new name is running.</summary>
    AlreadyRunning,

    /// <summary>The old version is running.</summary>
    OldVersionRunning,
}

/// <summary>
/// One copy of the app at a time, whichever name it has: an old and a new copy must never share sound at once. A running
/// copy holds its own name and the old version's, so the old version finds its name taken and closes, as it does when
/// another old copy is running. Whichever name is signalled, this copy's window comes up. Unless
/// <see cref="Result"/> is <see cref="OneCopyResult.Claimed"/>, it holds neither name.
/// </summary>
public sealed class OneCopy : IDisposable
{
    private readonly SingleInstance? own;
    private readonly SingleInstance? old;

    private OneCopy(OneCopyResult result, SingleInstance? own = null, SingleInstance? old = null)
    {
        Result = result;
        this.own = own;
        this.old = old;
    }

    public OneCopyResult Result { get; }

    /// <summary>
    /// Claims <paramref name="name"/>, then <paramref name="oldName"/>. The other parameters are
    /// <see cref="SingleInstance.TryClaim"/>'s, but a running old version is never asked to show its window.
    /// </summary>
    public static OneCopy TryClaim(string name, string oldName, Action onActivate, bool activateExisting = true)
    {
        // The new name first: a running copy holds both, and must not be taken for the old version.
        var own = SingleInstance.TryClaim(name, onActivate, activateExisting);
        if (own is null)
        {
            return new OneCopy(OneCopyResult.AlreadyRunning);
        }

        var old = SingleInstance.TryClaim(oldName, onActivate, activateExisting: false);
        if (old is null)
        {
            // Let go at once: the caller may show a message, and starting the app again must work while it's open.
            own.Dispose();
            return new OneCopy(OneCopyResult.OldVersionRunning);
        }

        return new OneCopy(OneCopyResult.Claimed, own, old);
    }

    /// <summary>The old name first: the other way round, a copy starting now could take this one for the old version.</summary>
    public void Dispose()
    {
        old?.Dispose();
        own?.Dispose();
    }
}
