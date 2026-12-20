namespace Amisona.App.Infrastructure;

/// <summary>
/// Remembers when the user last changed a value that the engine also reports back (a slider, a switch). Snapshots
/// taken before the change can still arrive for a moment and would make the control jump back, so values from the
/// engine are ignored while <see cref="Active"/>.
/// </summary>
public sealed class RecentEdit(Func<long> nowMilliseconds)
{
    public const long HoldMilliseconds = 1000;

    private long editedAt = long.MinValue / 2;

    public bool Active => nowMilliseconds() - editedAt < HoldMilliseconds;

    public void Mark() => editedAt = nowMilliseconds();
}
