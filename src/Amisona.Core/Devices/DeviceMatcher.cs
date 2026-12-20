namespace Amisona.Core.Devices;

public enum MatchKind
{
    ActiveById,
    ActiveByName,
    Ambiguous,
    InactiveById,
    InactiveByName,
    NotFound,
}

public sealed record MatchResult(MatchKind Kind, DeviceInfo? Device, IReadOnlyList<DeviceInfo> Candidates)
{
    public bool IsActive => Kind is MatchKind.ActiveById or MatchKind.ActiveByName;
}

/// <summary>Re-finds a saved device (spec 6.2). Active endpoints always win over unplugged ones.</summary>
public static class DeviceMatcher
{
    /// <param name="saved">The saved entry to find.</param>
    /// <param name="devices">Every known endpoint.</param>
    /// <param name="claimed">
    /// Endpoint IDs already bound to other saved entries. A name match never takes them, so two outputs can't
    /// end up on one device. The saved device's own ID is always looked up, claimed or not.
    /// </param>
    /// <param name="nameIsShared">
    /// Another saved entry, a different device, has the same name, so a name match can't tell which of the two
    /// an endpoint belongs to (spec 6.2). Only the saved ID matches then: Active endpoints with the name come back
    /// as <see cref="MatchKind.Ambiguous"/> candidates for the user to pick from, even a single one, and an
    /// Unplugged endpoint is never bound by its name.
    /// </param>
    public static MatchResult Match(
        SavedDevice saved,
        IEnumerable<DeviceInfo> devices,
        IReadOnlySet<string>? claimed = null,
        bool nameIsShared = false)
    {
        var all = devices.ToList();
        var byId = all.FirstOrDefault(d => d.Id == saved.Id);
        if (byId is { IsActive: true })
        {
            return new MatchResult(MatchKind.ActiveById, byId, [byId]);
        }

        bool Free(DeviceInfo d) => claimed is null || !claimed.Contains(d.Id);

        var activeByName = all.Where(d => d.IsActive && Free(d) && FriendlyName.AreSame(d.Name, saved.Name)).ToList();
        if (activeByName.Count == 1 && !nameIsShared)
        {
            return new MatchResult(MatchKind.ActiveByName, activeByName[0], activeByName);
        }

        if (activeByName.Count > 0)
        {
            return new MatchResult(MatchKind.Ambiguous, null, activeByName);
        }

        if (byId is not null)
        {
            return new MatchResult(MatchKind.InactiveById, byId, [byId]);
        }

        var unpluggedByName = nameIsShared ? null : all.FirstOrDefault(d =>
            d.State == EndpointState.Unplugged && Free(d) && FriendlyName.AreSame(d.Name, saved.Name));
        return unpluggedByName is not null
            ? new MatchResult(MatchKind.InactiveByName, unpluggedByName, [unpluggedByName])
            : new MatchResult(MatchKind.NotFound, null, []);
    }
}
