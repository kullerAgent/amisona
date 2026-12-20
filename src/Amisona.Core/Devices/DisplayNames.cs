namespace Amisona.Core.Devices;

/// <summary>What the window calls each device: its short name, unless that would mix it up with another device.</summary>
public static class DisplayNames
{
    /// <summary>
    /// Endpoint ID → display name. Different names that share the part in parentheses ("Headphones (USB Audio)" and
    /// "Speakers (USB Audio)", or a headset's "Headphones (Earbuds B)" and "Headset (Earbuds B)") belong to things
    /// people must tell apart, so each keeps its whole name. Two endpoints of one device (classic Bluetooth and LE
    /// Audio) have the same whole name, so they keep the short one. Comparing the part in parentheses, not the short
    /// name, keeps this working in any Windows language.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Build(IEnumerable<DeviceInfo> devices)
    {
        var list = devices.ToList();
        var wholeNamesPerPart = list
            .GroupBy(device => PartInParentheses(device.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Select(device => FriendlyName.Normalize(device.Name)).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var device in list)
        {
            names[device.Id] = wholeNamesPerPart[PartInParentheses(device.Name)] == 1
                ? FriendlyName.Short(device.Name)
                : FriendlyName.Normalize(device.Name);
        }

        return names;
    }

    /// <summary>"Earbuds B" for "Headphones (2- Earbuds B)"; the whole (normalized) name when there are no parentheses.</summary>
    private static string PartInParentheses(string name)
    {
        var normalized = FriendlyName.Normalize(name);
        var open = normalized.IndexOf(" (", StringComparison.Ordinal);
        return open > 0 && normalized.EndsWith(')') && normalized[(open + 2)..^1].Trim() is { Length: > 0 } inner
            ? inner
            : normalized;
    }
}
