namespace Amisona.Core.Engine;

/// <summary>
/// Runs an action once its key has been quiet for a while; earlier pushes in a burst are dropped.
/// LE Audio earbuds send bursts of format events. Use it on the engine thread only.
/// </summary>
public sealed class Debouncer(IEngineDispatcher dispatcher, TimeSpan quietTime)
{
    private readonly Dictionary<string, int> generations = new(StringComparer.Ordinal);

    public void Push(string key, Action action)
    {
        var generation = generations.GetValueOrDefault(key) + 1;
        generations[key] = generation;
        dispatcher.Schedule(quietTime, () =>
        {
            if (generations.GetValueOrDefault(key) == generation)
            {
                action();
            }
        });
    }
}
