using Amisona.Core.Devices;
using Amisona.Core.Settings;
using Amisona.Core.Tests.Hosting;

namespace Amisona.Core.Tests.Settings;

/// <summary>Updating from the old version: its settings are copied once. Everything is in a temp folder of its own.</summary>
public sealed class CarriedOverSettingsStoreTests : IDisposable
{
    /// <summary>The comment, the spacing and the unknown field show that the copy is exact, not a rewrite.</summary>
    private const string OldText = """
        {
          // set up by hand
          "version": 1,
          "captureDevice": { "id": "cap",   "name": "Headphones (Headphones A)" },
          "outputs": [ { "id": "out", "name": "Headphones (My Earbuds)", "volume": 70, "delayMs": 40 } ],
          "keepWindowsOutput": false,
          "startWithWindows": true,
          "resumeSharing": true,
          "fromTheFuture": 42
        }
        """;

    private readonly string root = Path.Combine(Path.GetTempPath(), "amisona-tests-" + Guid.NewGuid().ToString("N"));
    private readonly RecordingLog log = new();

    private string OldFolder => Path.Combine(root, "old");

    private string NewFolder => Path.Combine(root, "new");

    private string OldPath => Path.Combine(OldFolder, "settings.json");

    private string NewPath => Path.Combine(NewFolder, "settings.json");

    private string NewBackup => Path.Combine(NewFolder, "settings.bad.json");

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(root, recursive: true);
        }
    }

    private CarriedOverSettingsStore Create() => new(OldPath, NewPath, log);

    private void WriteOld(string text = OldText)
    {
        Directory.CreateDirectory(OldFolder);
        File.WriteAllText(OldPath, text);
    }

    private void WriteNew(string text)
    {
        Directory.CreateDirectory(NewFolder);
        File.WriteAllText(NewPath, text);
    }

    private static void AssertOldValues(AppSettings settings)
    {
        Assert.Equal(new SavedDevice("cap", "Headphones (Headphones A)"), settings.CaptureDevice);
        Assert.Equal([new OutputSettings("out", "Headphones (My Earbuds)", Volume: 70, DelayMs: 40)], settings.Outputs);
        Assert.False(settings.KeepWindowsOutput);
        Assert.True(settings.StartWithWindows);
        Assert.True(settings.ResumeSharing);
    }

    [Fact]
    public void A_new_user_starts_fresh_and_nothing_is_written()
    {
        var read = Create().Read();

        Assert.Equal(SettingsFileState.Missing, read.State);
        Assert.Null(read.Settings.CaptureDevice);
        Assert.False(Directory.Exists(root));
        Assert.Empty(log.Lines);
    }

    [Fact]
    public void A_new_users_settings_are_saved_only_in_the_new_place()
    {
        var store = Create();
        store.Read();

        Assert.True(store.Save(new AppSettings { StartWithWindows = true }));

        Assert.True(Create().Read().Settings.StartWithWindows);
        Assert.Equal([NewPath], Directory.GetFiles(root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Old_settings_are_copied_exactly_and_used()
    {
        WriteOld();
        var oldBytes = File.ReadAllBytes(OldPath);
        var oldTime = File.GetLastWriteTimeUtc(OldPath);

        var read = Create().Read();

        Assert.Equal(SettingsFileState.Loaded, read.State);
        AssertOldValues(read.Settings);
        Assert.Equal(oldBytes, File.ReadAllBytes(NewPath));
        Assert.Equal(oldBytes, File.ReadAllBytes(OldPath));
        Assert.Equal(oldTime, File.GetLastWriteTimeUtc(OldPath));
        Assert.Equal([OldPath], Directory.GetFiles(OldFolder));
        Assert.Equal([NewPath], Directory.GetFiles(NewFolder));
        Assert.Contains(log.Lines, line => line.Contains("Copied the settings"));
    }

    [Fact]
    public void After_the_copy_neither_version_changes_the_others_settings()
    {
        WriteOld();
        var store = Create();
        var copied = store.Read().Settings;

        Assert.True(store.Save(copied with { StartWithWindows = false }));
        Assert.Equal(OldText, File.ReadAllText(OldPath));

        WriteOld("""{ "resumeSharing": false }""");
        var read = Create().Read().Settings;
        Assert.False(read.StartWithWindows);
        Assert.True(read.ResumeSharing);
    }

    [Fact]
    public void Settings_already_in_the_new_place_are_never_replaced()
    {
        WriteOld();
        WriteNew("""{ "keepWindowsOutput": true, "startWithWindows": false }""");
        var newBytes = File.ReadAllBytes(NewPath);

        var read = Create().Read();

        Assert.Equal(SettingsFileState.Loaded, read.State);
        Assert.False(read.Settings.StartWithWindows);
        Assert.Equal(newBytes, File.ReadAllBytes(NewPath));
        Assert.Empty(log.Lines);
    }

    [Fact]
    public void Damaged_new_settings_dont_bring_the_old_ones_back()
    {
        WriteOld();
        WriteNew("{ not json");

        Assert.Equal(SettingsFileState.Corrupt, Create().Read().State);
        Assert.Equal(SettingsFileState.Missing, Create().Read().State); // the next start, with only the backup there

        Assert.False(File.Exists(NewPath));
        Assert.Equal("{ not json", File.ReadAllText(NewBackup));
    }

    [Fact]
    public void Damaged_old_settings_start_fresh_and_only_the_copy_is_moved_aside()
    {
        WriteOld("{ not json");

        var read = Create().Read();

        Assert.Equal(SettingsFileState.Corrupt, read.State);
        Assert.Null(read.Settings.CaptureDevice);
        Assert.Equal([OldPath], Directory.GetFiles(OldFolder));
        Assert.Equal("{ not json", File.ReadAllText(OldPath));
        Assert.Equal([NewBackup], Directory.GetFiles(NewFolder));
        Assert.Equal("{ not json", File.ReadAllText(NewBackup));

        Assert.Equal(SettingsFileState.Missing, Create().Read().State); // once: not copied again at the next start
    }

    [Fact]
    public void Old_settings_that_cant_be_read_are_left_for_the_next_start()
    {
        WriteOld();

        SettingsReadResult read;
        using (File.Open(OldPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            read = Create().Read();
        }

        // Unreadable: the engine shows a notice and saves nothing, so the next start can still copy them.
        Assert.Equal(SettingsFileState.Unreadable, read.State);
        Assert.Null(read.Settings.CaptureDevice);
        Assert.False(Directory.Exists(NewFolder));
        Assert.Contains(log.Lines, line => line.StartsWith("ERROR"));

        AssertOldValues(Create().Read().Settings);
        Assert.Equal(OldText, File.ReadAllText(NewPath));
    }

    [Fact]
    public void Old_settings_Windows_denies_access_to_are_left_for_the_next_start()
    {
        WriteOld();

        SettingsReadResult read;
        using (new DeniedFolder(OldFolder))
        {
            Assert.False(File.Exists(OldPath)); // what makes this different from a locked file
            read = Create().Read();
        }

        Assert.Equal(SettingsFileState.Unreadable, read.State);
        Assert.False(Directory.Exists(NewFolder));
        Assert.Contains(log.Lines, line => line.StartsWith("ERROR"));

        AssertOldValues(Create().Read().Settings);
    }

    [Fact]
    public void New_settings_Windows_denies_access_to_are_not_replaced_by_the_old_ones()
    {
        WriteOld();
        const string newText = """{ "keepWindowsOutput": true, "startWithWindows": false }""";
        WriteNew(newText);

        SettingsReadResult read;
        using (new DeniedFolder(NewFolder))
        {
            Assert.False(File.Exists(NewPath));
            read = Create().Read();
        }

        // Unreadable, not the old values: those could be saved over the new settings.
        Assert.Equal(SettingsFileState.Unreadable, read.State);
        Assert.Equal([NewPath], Directory.GetFiles(NewFolder));
        Assert.Equal(newText, File.ReadAllText(NewPath));
    }

    [Fact]
    public void A_backup_Windows_denies_access_to_still_keeps_the_old_settings_from_coming_back()
    {
        WriteOld();
        Directory.CreateDirectory(NewFolder);
        File.WriteAllText(NewBackup, "{ not json");

        using (new DeniedFolder(NewFolder))
        {
            Assert.False(File.Exists(NewBackup));
            Assert.Equal(SettingsFileState.Missing, Create().Read().State);
        }

        Assert.Equal([NewBackup], Directory.GetFiles(NewFolder));
    }

    [Fact]
    public void When_the_copy_cant_be_written_the_old_values_are_used_anyway()
    {
        WriteOld();
        File.WriteAllText(NewFolder, "a file where the new folder should be");

        var read = Create().Read();

        Assert.Equal(SettingsFileState.Loaded, read.State);
        AssertOldValues(read.Settings);
        Assert.Equal(OldText, File.ReadAllText(OldPath));
        Assert.Equal([OldPath], Directory.GetFiles(OldFolder));
        Assert.Contains(log.Lines, line => line.StartsWith("ERROR"));
    }

    [Fact]
    public void Damaged_old_settings_that_cant_be_copied_start_fresh()
    {
        WriteOld("{ not json");
        File.WriteAllText(NewFolder, "a file where the new folder should be");

        var read = Create().Read();

        Assert.Equal(SettingsFileState.Missing, read.State);
        Assert.Null(read.Settings.CaptureDevice);
        Assert.Equal([OldPath], Directory.GetFiles(OldFolder));
        Assert.Equal("{ not json", File.ReadAllText(OldPath));
    }

    [Fact]
    public void A_half_written_copy_is_never_left_behind()
    {
        WriteOld();
        Directory.CreateDirectory(NewPath); // a folder in the file's place: the last step of the copy fails

        var read = Create().Read();

        AssertOldValues(read.Settings);
        Assert.Empty(Directory.GetFiles(NewFolder));
    }

    [Fact]
    public void A_read_only_old_file_gives_a_copy_that_can_be_saved()
    {
        WriteOld();
        File.SetAttributes(OldPath, FileAttributes.ReadOnly);
        var store = Create();

        AssertOldValues(store.Read().Settings);

        Assert.True(store.Save(new AppSettings()));
        Assert.True(File.GetAttributes(OldPath).HasFlag(FileAttributes.ReadOnly));
    }
}
