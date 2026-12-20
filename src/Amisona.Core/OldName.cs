namespace Amisona.Core;

/// <summary>
/// The names the app used before it was called Amisona. They exist only so people can update from the old version and
/// go back to it. The old version still uses them on people's PCs, so they must never change.
/// </summary>
public static class OldName
{
    /// <summary>The name people know it by.</summary>
    public const string Display = "doubleSound";

    /// <summary>The name it claims so that only one copy runs (see SingleInstance).</summary>
    public const string Instance = @"Local\doubleSound-7f3c1e52";

    /// <summary>Its "Start with Windows" value in the current user's Run key.</summary>
    public const string RunValue = "doubleSound";

    /// <summary>Its folder in %AppData% (settings) and %LocalAppData% (logs).</summary>
    public const string DataFolder = "doubleSound";
}
