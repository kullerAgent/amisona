namespace Amisona.App.Startup;

/// <summary>The command line. Windows starts the app with --minimized at sign-in (spec 6.8: autostart).</summary>
public sealed record StartupOptions(bool Minimized)
{
    public const string MinimizedSwitch = "--minimized";

    /// <summary>Unknown arguments are ignored.</summary>
    public static StartupOptions Parse(IEnumerable<string> args) =>
        new(args.Any(arg => string.Equals(arg, MinimizedSwitch, StringComparison.OrdinalIgnoreCase)));
}
