using System.IO;
using Amisona.App.Startup;
using Amisona.App.ViewModels;
using Amisona.Core.Devices;
using Amisona.Core.Logging;
using Amisona.Core.Settings;

namespace Amisona.App.Tests.Startup;

/// <summary>
/// Updating from the old version and going back, with the real parts together: one copy, the settings and "Start with
/// Windows". The folders, the Run key and the one-copy names are all made up for each test. The engine is a stand-in, and
/// the old version's side does what the old version does when it starts.
/// </summary>
[Collection(TestRunKey.Collection)]
public sealed class UpdateTests : IDisposable
{
    private const string NewExe = @"C:\Apps\Amisona\Amisona.exe";
    private readonly TestRunKey run = new();
    private readonly string root = Path.Combine(Path.GetTempPath(), "amisona-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string name = "Amisona-tests-" + Guid.NewGuid().ToString("N");
    private readonly string oldName = "Amisona-tests-old-" + Guid.NewGuid().ToString("N");

    public UpdateTests()
    {
        Directory.CreateDirectory(OldFolder);
        File.WriteAllText(OldExe, "");
    }

    private string OldFolder => Path.Combine(root, "old");

    private string OldExe => Path.Combine(root, "doubleSound.exe");

    private string OldCommand => $"\"{OldExe}\" --minimized";

    private string OldPath => Path.Combine(OldFolder, "settings.json");

    private string NewPath => Path.Combine(root, "new", "settings.json");

    private RegistryAutostart Autostart => new(run.KeyPath, "Amisona", "doubleSound", NewExe);

    public void Dispose()
    {
        run.Dispose();
        Directory.Delete(root, recursive: true);
    }

    /// <summary>What the old version left behind: its settings file, and its Run value if the switch was on.</summary>
    private void OldVersionWasUsed(bool startWithWindows)
    {
        Assert.True(new SettingsStore(OldPath).Save(new AppSettings
        {
            CaptureDevice = new SavedDevice("src", "Headphones A"),
            Outputs = [new OutputSettings("b", "My Earbuds", Volume: 70)],
            StartWithWindows = startWithWindows,
        }));
        if (startWithWindows)
        {
            run.Set("doubleSound", OldCommand);
        }
    }

    /// <summary>Starts this version by hand, up to the engine's first report. Dispose the result to quit it.</summary>
    private OneCopy StartNewVersion(out AppSettings settings)
    {
        var copy = Decide(minimized: false).Copy;
        Assert.NotNull(copy);
        settings = new CarriedOverSettingsStore(OldPath, NewPath, new NullLog()).Read().Settings;
        ShowWindow(settings);
        return copy;
    }

    /// <summary>The app's own first step.</summary>
    private Launch Decide(bool minimized) =>
        Launch.Decide(new StartupOptions(minimized), Autostart, name, oldName, () => { });

    private MainViewModel ShowWindow(AppSettings settings)
    {
        var main = new MainViewModel(new FakeSharingEngine(), Autostart);
        main.Apply((settings.CaptureDevice is null ? Snap.FirstRun() : Snap.Sharing()) with { StartWithWindows = settings.StartWithWindows });
        return main;
    }

    [Fact]
    public void With_the_switch_on_Windows_now_starts_only_this_version()
    {
        OldVersionWasUsed(startWithWindows: true);
        var oldBytes = File.ReadAllBytes(OldPath);

        using var copy = StartNewVersion(out var settings);

        Assert.Equal("My Earbuds", Assert.Single(settings.Outputs).Name);
        Assert.Equal(["Amisona"], run.Names);
        Assert.Equal($"\"{NewExe}\" --minimized", run["Amisona"]);
        Assert.Equal(oldBytes, File.ReadAllBytes(OldPath));
    }

    [Fact]
    public void With_the_switch_off_nothing_is_written()
    {
        OldVersionWasUsed(startWithWindows: false);

        using var copy = StartNewVersion(out var settings);

        Assert.Equal("My Earbuds", Assert.Single(settings.Outputs).Name);
        Assert.Empty(run.Names);
    }

    [Fact]
    public void With_the_switch_off_a_leftover_old_value_stays_until_the_switch_is_turned_on()
    {
        OldVersionWasUsed(startWithWindows: false);
        run.Set("doubleSound", OldCommand);

        using var copy = StartNewVersion(out var settings);
        Assert.Equal(["doubleSound"], run.Names);
        Assert.Equal(OldCommand, run["doubleSound"]);

        var main = ShowWindow(settings);
        main.StartWithWindows = true;
        Assert.Equal(["Amisona"], run.Names);

        main.StartWithWindows = false;
        Assert.Empty(run.Names);
    }

    [Fact]
    public void Damaged_old_settings_start_a_fresh_setup_and_leave_the_old_version_as_it_was()
    {
        File.WriteAllText(OldPath, "{ not json");
        run.Set("doubleSound", OldCommand);

        using var copy = StartNewVersion(out var settings);

        Assert.Null(settings.CaptureDevice);
        Assert.Equal("{ not json", File.ReadAllText(OldPath));
        Assert.Equal(["doubleSound"], run.Names);
    }

    [Fact]
    public void A_new_user_gets_a_clean_first_run_and_only_the_new_name()
    {
        using var copy = StartNewVersion(out var settings);

        Assert.Null(settings.CaptureDevice);
        Assert.Empty(run.Names);
        Assert.False(File.Exists(NewPath));

        // Once set up, with the switch turned on.
        ShowWindow(new AppSettings { CaptureDevice = new SavedDevice("src", "Headphones A"), StartWithWindows = true });

        Assert.Equal(["Amisona"], run.Names);
        Assert.Empty(Directory.GetFiles(OldFolder));
    }

    [Fact]
    public void Going_back_and_returning_each_leave_one_version_starting_with_Windows()
    {
        OldVersionWasUsed(startWithWindows: true);
        var oldBytes = File.ReadAllBytes(OldPath);

        // This version is used, its settings change, and it quits with its switch still on (the README says to turn it
        // off first; this is what happens if that's skipped).
        using (StartNewVersion(out var settings))
        {
            Assert.Null(SingleInstance.TryClaim(oldName, () => { })); // the old version can't run yet
            Assert.True(new SettingsStore(NewPath).Save(settings with { Outputs = [] }));
        }

        // Going back: the old version starts, has its own settings as they were, and writes its Run value again.
        using (var old = SingleInstance.TryClaim(oldName, () => { }))
        {
            Assert.NotNull(old);
            Assert.Equal(oldBytes, File.ReadAllBytes(OldPath));
            run.Set("doubleSound", OldCommand);
        }

        // At the next sign-in Windows starts both. This version comes up first here, and still leaves it to the old one.
        Assert.Null(Decide(minimized: true).Copy);
        using (var old = SingleInstance.TryClaim(oldName, () => { }, activateExisting: false))
        {
            Assert.NotNull(old);
        }

        // Returning: started by hand, this version has its own settings and takes over at sign-in again.
        using var again = StartNewVersion(out var returned);

        Assert.Empty(returned.Outputs);
        Assert.Equal(["Amisona"], run.Names);

        again.Dispose();
        using var atSignIn = Decide(minimized: true).Copy;
        Assert.NotNull(atSignIn);
    }
}
