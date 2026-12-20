using Amisona.Core.Logging;
using Amisona.Core.Settings;

namespace Amisona.Core.Tests;

/// <summary>Where the real app keeps things. Only the paths are checked: nothing there is read or written.</summary>
public class DefaultPlacesTests
{
    private static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    [Fact]
    public void Settings_and_logs_are_in_the_new_folders()
    {
        Assert.Equal(Path.Combine(AppData, "Amisona", "settings.json"), SettingsStore.DefaultPath);
        Assert.Equal(Path.Combine(LocalAppData, "Amisona", "logs"), FileLog.DefaultFolder);
    }

    [Fact]
    public void Old_settings_are_looked_for_where_the_old_version_keeps_them()
    {
        Assert.Equal(Path.Combine(AppData, "doubleSound", "settings.json"), SettingsStore.OldDefaultPath);
    }

    [Fact]
    public void The_app_copies_from_the_old_place_and_saves_in_the_new_one()
    {
        var store = CarriedOverSettingsStore.ForThisApp(new NullLog());

        Assert.Equal(Path.Combine(AppData, "doubleSound", "settings.json"), store.OldPath);
        Assert.Equal(Path.Combine(AppData, "Amisona", "settings.json"), store.NewPath);
    }
}
