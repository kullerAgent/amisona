namespace Amisona.Core.Engine;

/// <summary>
/// Addendum 4.1's settle window. An output start that fails with exclusive mode (0x8889000A) is probably only
/// passing when its endpoint became active, or the output was started by sharing starting, by being added or by the
/// user binding it, within <see cref="Length"/>. Endpoint times are kept by ID, so a device's other endpoint (a new
/// ID the Router rebinds to by name) opens its own window.
/// </summary>
internal sealed class SettleWindows(IClock clock)
{
    public static readonly TimeSpan Length = TimeSpan.FromSeconds(15);

    private readonly Dictionary<string, DateTimeOffset> endpointActivated = new(StringComparer.Ordinal);
    private readonly Dictionary<OutputKey, DateTimeOffset> outputOpened = [];

    public void EndpointBecameActive(string endpointId) => endpointActivated[endpointId] = clock.UtcNow;

    public void OpenFor(OutputKey key) => outputOpened[key] = clock.UtcNow;

    public void Forget(OutputKey key) => outputOpened.Remove(key);

    public bool IsOpen(OutputKey key, string endpointId)
    {
        var now = clock.UtcNow;
        return (endpointActivated.TryGetValue(endpointId, out var activated) && now - activated <= Length)
            || (outputOpened.TryGetValue(key, out var opened) && now - opened <= Length);
    }
}
