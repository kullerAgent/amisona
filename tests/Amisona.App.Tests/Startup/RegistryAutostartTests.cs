using System.IO;
using Amisona.App.Startup;

namespace Amisona.App.Tests.Startup;

/// <summary>Uses a throwaway key, never the real Run key (see <see cref="TestRunKey"/>).</summary>
[Collection(TestRunKey.Collection)]
public sealed class RegistryAutostartTests : IDisposable
{
    private const string Exe = @"C:\Apps\Amisona\Amisona.exe";
    private const string OldCommand = @"""C:\Apps\doubleSound\doubleSound.exe"" --minimized";
    private readonly TestRunKey run = new();

    /// <summary>A file that exists, standing in for the old version's exe.</summary>
    private readonly string oldExe = Path.Combine(Path.GetTempPath(), "amisona-tests-" + Guid.NewGuid().ToString("N") + ".exe");

    public void Dispose()
    {
        run.Dispose();
        File.Delete(oldExe);
    }

    private RegistryAutostart Create(string exe = Exe) => new(run.KeyPath, "Amisona", "doubleSound", exe);

    private string OldCommandThatExists()
    {
        File.WriteAllText(oldExe, "");
        return $"\"{oldExe}\" --minimized";
    }

    [Fact]
    public void The_app_uses_Windows_Run_key_with_its_own_and_the_old_versions_value()
    {
        var autostart = RegistryAutostart.ForThisApp(); // only its names are checked: the real key isn't opened

        Assert.Equal(@"Software\Microsoft\Windows\CurrentVersion\Run", autostart.RunKeyPath);
        Assert.Equal("Amisona", autostart.ValueName);
        Assert.Equal("doubleSound", autostart.OldValueName);
        Assert.Equal($"\"{Environment.ProcessPath}\" --minimized", autostart.Command);
    }

    [Fact]
    public void Turning_it_on_writes_the_exe_with_the_minimized_switch()
    {
        Assert.True(Create().SetEnabled(true));

        Assert.Equal("\"" + Exe + "\" --minimized", run["Amisona"]);
        Assert.Equal(["Amisona"], run.Names);
        Assert.True(Create().IsEnabled);
    }

    [Fact]
    public void Turning_it_off_removes_the_value_and_can_be_repeated()
    {
        var autostart = Create();
        autostart.SetEnabled(true);

        Assert.True(autostart.SetEnabled(false));
        Assert.True(autostart.SetEnabled(false));
        Assert.Empty(run.Names);
        Assert.False(autostart.IsEnabled);
    }

    [Fact]
    public void Turning_it_on_again_follows_a_moved_exe()
    {
        Create().SetEnabled(true);

        Create(@"D:\Tools\Amisona.exe").SetEnabled(true);

        Assert.Equal(@"""D:\Tools\Amisona.exe"" --minimized", run["Amisona"]);
    }

    [Fact]
    public void Turning_it_on_replaces_the_old_versions_value()
    {
        run.Set("doubleSound", OldCommand); // its exe doesn't exist, which makes no difference

        Assert.True(Create().SetEnabled(true));

        Assert.Equal(["Amisona"], run.Names);
    }

    [Fact]
    public void Turning_it_off_leaves_the_old_versions_value_alone()
    {
        run.Set("doubleSound", OldCommand);
        run.Set("Amisona", "anything");

        Assert.True(Create().SetEnabled(false));

        Assert.Equal(["doubleSound"], run.Names);
        Assert.Equal(OldCommand, run["doubleSound"]);
    }

    [Fact]
    public void Other_apps_values_are_never_touched()
    {
        run.Set("Another app", "another.exe");

        Create().SetEnabled(true);
        Create().SetEnabled(false);

        Assert.Equal("another.exe", run["Another app"]);
    }

    [Fact]
    public void When_Windows_starts_both_versions_the_old_one_goes_first()
    {
        Create().SetEnabled(true);
        run.Set("doubleSound", OldCommandThatExists());

        Assert.True(Create().OldVersionStartsInstead);
        Assert.Equal(["Amisona", "doubleSound"], run.Names); // only looked at
    }

    [Fact]
    public void An_old_version_whose_exe_is_gone_doesnt_go_first()
    {
        Create().SetEnabled(true);
        run.Set("doubleSound", OldCommandThatExists());
        File.Delete(oldExe);

        Assert.False(Create().OldVersionStartsInstead);
    }

    [Fact]
    public void With_only_one_of_the_values_this_version_starts()
    {
        Assert.False(Create().OldVersionStartsInstead); // no key at all

        run.Set("doubleSound", OldCommandThatExists());
        Assert.False(Create().OldVersionStartsInstead); // Windows doesn't start this version

        Create().SetEnabled(true);
        Assert.False(Create().OldVersionStartsInstead); // turning it on replaced the old value
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"")]
    [InlineData("\"\" --minimized")]
    [InlineData("not a command the old version writes")]
    public void An_old_value_the_old_version_didnt_write_doesnt_go_first(string command)
    {
        Create().SetEnabled(true);
        run.Set("doubleSound", command);

        Assert.False(Create().OldVersionStartsInstead);
    }

    [Fact]
    public void An_old_value_that_isnt_text_doesnt_go_first()
    {
        Create().SetEnabled(true);
        run.Set("doubleSound", 1);

        Assert.False(Create().OldVersionStartsInstead);
    }
}
