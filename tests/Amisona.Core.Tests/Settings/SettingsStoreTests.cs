using Amisona.Core.Devices;
using Amisona.Core.Settings;

namespace Amisona.Core.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "amisona-tests-" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(folder, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var settings = new SettingsStore(SettingsPath).Load();

        Assert.Null(settings.CaptureDevice);
        Assert.Empty(settings.Outputs);
        Assert.True(settings.KeepWindowsOutput);
    }

    [Fact]
    public void Saved_settings_load_back()
    {
        var store = new SettingsStore(SettingsPath);
        var settings = new AppSettings
        {
            CaptureDevice = new SavedDevice("cap", "Headphones (Headphones A)"),
            Outputs = [new OutputSettings("out", "Headphones (My Earbuds)", Volume: 70, DelayMs: 40)],
            StartWithWindows = true,
            ResumeSharing = true,
        };

        store.Save(settings);
        var loaded = store.Load();

        Assert.Equal(settings.CaptureDevice, loaded.CaptureDevice);
        Assert.Equal(settings.Outputs, loaded.Outputs);
        Assert.True(loaded.StartWithWindows);
        Assert.True(loaded.ResumeSharing);
    }

    [Fact]
    public void Corrupt_file_gives_defaults_and_is_kept_for_inspection()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, "{ not json");

        var settings = new SettingsStore(SettingsPath).Load();

        Assert.Empty(settings.Outputs);
        Assert.True(File.Exists(Path.Combine(folder, "settings.bad.json")));
    }

    [Fact]
    public void Unknown_fields_are_ignored_and_values_are_clamped()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, """
            {
              "version": 1,
              "futureField": 42,
              "outputs": [
                { "id": "a", "name": "Headphones (My Earbuds)", "volume": 250, "delayMs": -10 },
                { "id": "b", "name": "Speakers (Speaker C)" }
              ]
            }
            """);

        var settings = new SettingsStore(SettingsPath).Load();

        Assert.Equal(100, settings.Outputs[0].Volume);
        Assert.Equal(0, settings.Outputs[0].DelayMs);
        Assert.Equal(100, settings.Outputs[1].Volume);
    }

    [Fact]
    public void Duplicate_outputs_are_dropped()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, """
            { "outputs": [ { "id": "a", "name": "X" }, { "id": "a", "name": "X" } ] }
            """);

        Assert.Single(new SettingsStore(SettingsPath).Load().Outputs);
    }

    [Fact]
    public void Entries_without_an_id_or_name_are_dropped()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, """
            { "captureDevice": {}, "outputs": [ { "id": null, "name": null }, { "id": "a", "name": null } ] }
            """);

        var settings = new SettingsStore(SettingsPath).Load();

        Assert.Null(settings.CaptureDevice);
        var output = Assert.Single(settings.Outputs);
        Assert.Equal("a", output.Id);
        Assert.Equal("", output.Name);
    }

    [Fact]
    public void A_corrupt_file_gives_defaults_even_when_the_backup_is_locked()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, "{ not json");
        var backup = Path.Combine(folder, "settings.bad.json");
        File.WriteAllText(backup, "older backup");

        AppSettings settings;
        using (File.Open(backup, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            settings = new SettingsStore(SettingsPath).Load();
        }

        Assert.Empty(settings.Outputs);
        Assert.True(settings.KeepWindowsOutput);
    }

    [Fact]
    public void A_failed_save_returns_false_and_keeps_the_previous_file()
    {
        var store = new SettingsStore(SettingsPath);
        Assert.True(store.Save(new AppSettings { StartWithWindows = true }));

        bool saved;
        using (File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            saved = store.Save(new AppSettings { StartWithWindows = false });
        }

        Assert.False(saved);
        Assert.True(store.Load().StartWithWindows);
        Assert.False(File.Exists(SettingsPath + ".tmp"));
    }

    [Fact]
    public void Outputs_without_an_id_are_kept_when_their_names_differ()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, """
            { "outputs": [ { "id": null, "name": "Speakers (Speaker C)" }, { "id": null, "name": "Headphones (My Earbuds)" } ] }
            """);

        var settings = new SettingsStore(SettingsPath).Load();

        Assert.Equal(2, settings.Outputs.Count);
    }

    [Fact]
    public void Hand_edits_with_comments_trailing_commas_and_other_casing_load()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, """
            {
              // turned off by hand
              "KeepWindowsOutput": false,
              "outputs": [
                { "id": "a", "name": "Speakers (Speaker C)", },
              ],
            }
            """);

        var settings = new SettingsStore(SettingsPath).Load();

        Assert.False(settings.KeepWindowsOutput);
        Assert.Single(settings.Outputs);
    }

    [Fact]
    public void A_locked_file_gives_defaults_and_is_left_alone()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(new AppSettings { StartWithWindows = true });

        AppSettings settings;
        using (File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            settings = store.Load();
        }

        Assert.False(settings.StartWithWindows);
        Assert.True(store.Load().StartWithWindows);
    }

    [Fact]
    public void Read_reports_a_missing_file()
    {
        Assert.Equal(SettingsFileState.Missing, new SettingsStore(SettingsPath).Read().State);
    }

    [Fact]
    public void Read_reports_a_file_it_loaded()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(new AppSettings { StartWithWindows = true });

        var read = store.Read();

        Assert.Equal(SettingsFileState.Loaded, read.State);
        Assert.True(read.Settings.StartWithWindows);
    }

    [Fact]
    public void Read_reports_a_corrupt_file()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, "{ not json");

        Assert.Equal(SettingsFileState.Corrupt, new SettingsStore(SettingsPath).Read().State);
    }

    [Fact]
    public void Read_reports_a_locked_file_as_unreadable()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(new AppSettings());

        using (File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(SettingsFileState.Unreadable, store.Read().State);
        }
    }

    [Fact]
    public void Read_reports_a_corrupt_file_it_could_not_move_aside_as_unreadable()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, "{ not json");
        var backup = Path.Combine(folder, "settings.bad.json");
        File.WriteAllText(backup, "an older damaged file");

        using (File.Open(backup, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(SettingsFileState.Unreadable, new SettingsStore(SettingsPath).Read().State);
        }

        Assert.Equal("{ not json", File.ReadAllText(SettingsPath));
    }
}
