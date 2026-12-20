using Amisona.App.ViewModels;
using Amisona.Core;

namespace Amisona.App.Startup;

/// <summary>
/// What a launch does, decided before the app touches any sound or settings. Only a launch that gets a
/// <see cref="Copy"/> may go on; any other writes its log line and shows its message, if it has them, and closes.
/// </summary>
/// <param name="Copy">Both one-copy names, held until the app quits; null when this launch must close.</param>
/// <param name="Message">Null means the person sees nothing, as at every start at sign-in.</param>
internal sealed record Launch(OneCopy? Copy, string? LogLine = null, string? Message = null)
{
    /// <summary>The names and <paramref name="onActivate"/> are <see cref="OneCopy.TryClaim"/>'s.</summary>
    public static Launch Decide(StartupOptions options, RegistryAutostart autostart, string name, string oldName, Action onActivate)
    {
        if (options.Minimized && autostart.OldVersionStartsInstead)
        {
            // Before claiming anything: even a short claim of the old name could make the old version close too.
            return new Launch(null, $"Windows also starts {OldName.Display} (the old version), so Amisona leaves this sign-in to it");
        }

        // A launch at sign-in leaves a running copy as it is; any other launch brings its window up.
        var copy = OneCopy.TryClaim(name, oldName, onActivate, activateExisting: !options.Minimized);
        return copy.Result switch
        {
            OneCopyResult.Claimed => new Launch(copy),
            OneCopyResult.OldVersionRunning => new Launch(
                null,
                $"{OldName.Display} (the old version) is running, so Amisona closes",
                options.Minimized ? null : Texts.OldVersionRunning),
            _ => new Launch(Copy: null),
        };
    }
}
