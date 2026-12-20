using System.Security.AccessControl;
using System.Security.Principal;
using Amisona.App.Startup;

namespace Amisona.App.Tests.Startup;

/// <summary>
/// One copy at a time, whichever name it has. Every test makes up its own two names; the old version's side is played
/// by <see cref="SingleInstance"/>, which claims a name the way the old version does.
/// </summary>
public class OneCopyTests
{
    private readonly string name = "Amisona-tests-" + Guid.NewGuid().ToString("N");
    private readonly string oldName = "Amisona-tests-old-" + Guid.NewGuid().ToString("N");

    private OneCopy Claim(Action? onActivate = null, bool activateExisting = true) =>
        OneCopy.TryClaim(name, oldName, onActivate ?? (() => { }), activateExisting);

    /// <summary>What the old version does when it starts. Null when it has to close.</summary>
    private SingleInstance? StartOldVersion(Action? onActivate = null, bool minimized = false) =>
        SingleInstance.TryClaim(oldName, onActivate ?? (() => { }), activateExisting: !minimized);

    [Fact]
    public void With_nothing_running_it_takes_both_names()
    {
        using var copy = Claim();

        Assert.Equal(OneCopyResult.Claimed, copy.Result);
        Assert.Null(StartOldVersion());
    }

    [Fact]
    public void A_second_new_copy_asks_the_first_to_show_itself()
    {
        using var activated = new ManualResetEventSlim();
        using var first = Claim(activated.Set);

        using var second = Claim();

        Assert.Equal(OneCopyResult.AlreadyRunning, second.Result);
        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_second_new_copy_started_at_sign_in_stays_silent()
    {
        using var activated = new ManualResetEventSlim();
        using var first = Claim(activated.Set);

        using var second = Claim(activateExisting: false);

        Assert.Equal(OneCopyResult.AlreadyRunning, second.Result);
        Assert.False(activated.Wait(TimeSpan.FromMilliseconds(300)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void While_the_old_version_runs_it_is_refused_and_leaves_the_old_window_alone(bool activateExisting)
    {
        using var activated = new ManualResetEventSlim();
        using var old = StartOldVersion(activated.Set);

        using var copy = Claim(activateExisting: activateExisting);

        Assert.Equal(OneCopyResult.OldVersionRunning, copy.Result);
        Assert.False(activated.Wait(TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public void Once_the_old_version_quits_it_can_start_even_while_the_refused_copy_still_shows_its_message()
    {
        var old = StartOldVersion();
        using var refused = Claim(); // not disposed yet: its message is still on the screen
        old!.Dispose();

        using var again = Claim();

        Assert.Equal(OneCopyResult.OldVersionRunning, refused.Result);
        Assert.Equal(OneCopyResult.Claimed, again.Result);
    }

    [Fact]
    public void Starting_the_old_version_while_it_runs_closes_the_old_one_and_shows_this_window()
    {
        using var activated = new ManualResetEventSlim();
        using var copy = Claim(activated.Set);

        Assert.Null(StartOldVersion());
        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void The_old_version_started_at_sign_in_while_it_runs_closes_silently()
    {
        using var activated = new ManualResetEventSlim();
        using var copy = Claim(activated.Set);

        Assert.Null(StartOldVersion(minimized: true));
        Assert.False(activated.Wait(TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public void Both_names_are_free_again_once_it_quits()
    {
        Claim().Dispose();

        using (var old = StartOldVersion())
        {
            Assert.NotNull(old);
        }

        using var again = Claim();
        Assert.Equal(OneCopyResult.Claimed, again.Result);
    }

    [Fact]
    public void An_old_version_it_may_not_signal_still_counts_as_running()
    {
        // The old version running as administrator: this process can see that its name is taken, but can't open it.
        using var old = LockedEvent(oldName);

        using var copy = Claim();

        Assert.Equal(OneCopyResult.OldVersionRunning, copy.Result);
    }

    [Fact]
    public void A_copy_it_may_not_signal_still_counts_as_running()
    {
        using var first = LockedEvent(name);

        using var copy = Claim();

        Assert.Equal(OneCopyResult.AlreadyRunning, copy.Result);
        using var old = StartOldVersion();
        Assert.NotNull(old); // the old name was never taken
    }

    /// <summary>A named event that this user is not allowed to open.</summary>
    private static EventWaitHandle LockedEvent(string eventName)
    {
        var security = new EventWaitHandleSecurity();
        security.AddAccessRule(new EventWaitHandleAccessRule(
            WindowsIdentity.GetCurrent().User!, EventWaitHandleRights.FullControl, AccessControlType.Deny));
        return EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, eventName, out _, security);
    }
}
