using System.Text.RegularExpressions;

namespace Amisona.Core.Devices;

/// <summary>
/// Compares Windows audio device names, ignoring the "N- " counter Windows inserts
/// after the first opening parenthesis when two devices share a name, and shortens them for the window
/// (<see cref="Short"/>).
/// </summary>
/// <remarks>
/// Only the first parenthesis is checked. If a user renames a device to something that itself
/// contains parentheses, its counter isn't removed; that case is rare and accepted.
/// </remarks>
public static partial class FriendlyName
{
    private static readonly string[] GenericKinds = ["Headphones", "Headset", "Headset Earphone", "Earphones", "Speakers", "Speaker"];

    [GeneratedRegex(@"^(?<head>[^(]*\()[0-9]+- ")]
    private static partial Regex DuplicateCounter();

    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        return DuplicateCounter().Replace(name.Trim(), "${head}", 1);
    }

    /// <summary>
    /// True when both names refer to the same device. A missing or blank name never matches,
    /// so two unnamed devices are never treated as the same one.
    /// </summary>
    public static bool AreSame(string? a, string? b)
    {
        var first = Normalize(a);
        return first.Length > 0 && string.Equals(first, Normalize(b), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The name people know a device by: "Headphones (2- My Earbuds)" → "My Earbuds". Only Windows' generic kind words
    /// are dropped; any other name, like "Digital Output (USB Audio)", stays whole (normalized). The kind words are
    /// English, so on a Windows in another language names simply stay whole.
    /// </summary>
    public static string Short(string? name)
    {
        var normalized = Normalize(name);
        var open = normalized.IndexOf(" (", StringComparison.Ordinal);
        if (open <= 0 || !normalized.EndsWith(')') || !GenericKinds.Contains(normalized[..open], StringComparer.OrdinalIgnoreCase))
        {
            return normalized;
        }

        var inner = normalized[(open + 2)..^1].Trim();
        return inner.Length > 0 ? inner : normalized;
    }
}
