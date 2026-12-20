using System.IO;
using Amisona.App.Startup;
using Amisona.App.ViewModels;

namespace Amisona.App.Tests.Startup;

/// <summary>
/// What a launch decides before anything else starts. Each test makes up its own one-copy names and Run key; the old
/// version's side is played by <see cref="SingleInstance"/>, which claims a name the way the old version does.
/// </summary>
[Collection(TestRunKey.Collection)]
public sealed class LaunchTests : IDisposable
{
    private static readonly StartupOptions ByHand = new(Minimized: false);
    private static readonly StartupOptions AtSignIn = new(Minimized: true);

    private readonly TestRunKey run = new();
    private readonly string name = "Amisona-tests-" + Guid.NewGuid().ToString("N");
    private readonly string oldName = "Amisona-tests-old-" + Guid.NewGuid().ToString("N");

    /// <summary>A file that exists, standing in for the old version's exe.</summary>
    private readonly string oldExe = Path.Combine(Path.GetTempPath(), "amisona-tests-" + Guid.NewGuid().ToString("N") + ".exe");

    public void Dispose()
    {
        run.Dispose();
        File.Delete(oldExe);
    }

    private Launch Decide(StartupOptions options, Action? onActivate = null) =>
        Launch.Decide(options, new RegistryAutostart(run.KeyPath, "Amisona", "doubleSound", @"C:\Apps\Amisona\Amisona.exe"), name, oldName, onActivate ?? (() => { }));

    /// <summary>What the old version does when Windows starts it at sign-in. Null when it has to close.</summary>
    private SingleInstance? StartOldVersion() => SingleInstance.TryClaim(oldName, () => { }, activateExisting: false);

    private void WindowsStartsBothVersions()
    {
        File.WriteAllText(oldExe, "");
        run.Set("Amisona", "\"C:\\Apps\\Amisona\\Amisona.exe\" --minimized");
        run.Set("doubleSound", $"\"{oldExe}\" --minimized");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void With_nothing_in_the_way_it_starts_and_holds_both_names(bool minimized)
    {
        var launch = Decide(new StartupOptions(minimized));
        using var copy = launch.Copy;

        Assert.NotNull(copy);
        Assert.Null(launch.LogLine);
        Assert.Null(launch.Message);
        Assert.Null(StartOldVersion());
    }

    [Fact]
    public void While_the_old_version_runs_a_launch_by_hand_says_what_to_do()
    {
        using var old = StartOldVersion();

        var launch = Decide(ByHand);

        Assert.Null(launch.Copy);
        Assert.Equal(Texts.OldVersionRunning, launch.Message);
        Assert.Contains("doubleSound", launch.LogLine);
    }

    [Fact]
    public void While_the_old_version_runs_a_launch_at_sign_in_stays_silent()
    {
        using var old = StartOldVersion();

        var launch = Decide(AtSignIn);

        Assert.Null(launch.Copy);
        Assert.Null(launch.Message);
        Assert.Contains("doubleSound", launch.LogLine);
    }

    [Fact]
    public void While_it_runs_a_launch_by_hand_only_shows_its_window()
    {
        using var activated = new ManualResetEventSlim();
        using var first = Decide(ByHand, activated.Set).Copy;

        var second = Decide(ByHand);

        Assert.Null(second.Copy);
        Assert.Null(second.Message);
        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void While_it_runs_a_launch_at_sign_in_does_nothing()
    {
        using var activated = new ManualResetEventSlim();
        using var first = Decide(ByHand, activated.Set).Copy;

        var second = Decide(AtSignIn);

        Assert.Null(second.Copy);
        Assert.Null(second.Message);
        Assert.False(activated.Wait(TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public void When_Windows_starts_both_versions_and_this_one_is_first_the_old_one_still_starts()
    {
        WindowsStartsBothVersions();

        var launch = Decide(AtSignIn);
        using var old = StartOldVersion();

        Assert.Null(launch.Copy);
        Assert.Null(launch.Message);
        Assert.Contains("doubleSound", launch.LogLine);
        Assert.NotNull(old);
    }

    [Fact]
    public void When_it_leaves_the_sign_in_to_the_old_version_it_never_tries_to_claim_a_name()
    {
        WindowsStartsBothVersions();

        // Mutexes, not events: trying to claim either name, even for a moment, would throw.
        using var blocked = new Mutex(false, name);
        using var oldBlocked = new Mutex(false, oldName);

        Assert.Null(Decide(AtSignIn).Copy);
    }

    [Fact]
    public void When_Windows_starts_both_versions_and_the_old_one_is_first_this_one_closes_silently()
    {
        WindowsStartsBothVersions();
        using var old = StartOldVersion();

        var launch = Decide(AtSignIn);

        Assert.NotNull(old);
        Assert.Null(launch.Copy);
        Assert.Null(launch.Message);
    }

    [Fact]
    public void A_launch_by_hand_starts_even_when_Windows_starts_both_versions()
    {
        WindowsStartsBothVersions();

        using var copy = Decide(ByHand).Copy;

        Assert.NotNull(copy);
    }
}
