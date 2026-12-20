namespace Amisona.Core.Devices;

/// <summary>First-run tip (spec 7): an active output nobody is likely listening to, to use as the source.</summary>
public static class SilentOutputSuggester
{
    public static DeviceInfo? Suggest(IEnumerable<DeviceInfo> devices)
    {
        var active = devices.Where(d => d.IsActive).ToList();
        return active.FirstOrDefault(d => d.Name.StartsWith("CABLE Input", StringComparison.OrdinalIgnoreCase))
            ?? active.FirstOrDefault(d => d.FormFactor == EndpointFormFactor.Spdif);
    }
}
