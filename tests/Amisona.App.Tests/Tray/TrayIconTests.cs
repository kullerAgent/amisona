using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Amisona.App.Tray;
using Amisona.App.ViewModels;
using H.NotifyIcon;

namespace Amisona.App.Tests.Tray;

/// <summary>
/// The tray with the real H.NotifyIcon. Each test passes its own "create", so no icon is ever added to the taskbar; the
/// tests that pretend it was (<see cref="PretendAdded"/>) only ask the shell to change or remove an icon it has never
/// seen, which it refuses. WPF needs an STA thread with a dispatcher, so each test runs on one of its own.
/// </summary>
public class TrayIconTests
{
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(10);

    static TrayIconTests()
    {
        // The tray loads its icons from pack:// URIs; WPF registers that scheme when Application first runs, and tests
        // never create one.
        RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
    }

    [Fact]
    public void The_menu_shows_and_changes_the_view_models_settings() => OnSta(() =>
    {
        var main = NewViewModel(out var engine);
        using var tray = NewTray(main);
        main.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds")) with { StartWithWindows = true });
        Pump(TimeSpan.FromMilliseconds(20));

        var menu = tray.TaskbarIcon.ContextMenu;
        var items = menu.Items.OfType<MenuItem>().ToList();
        var startWithWindows = items.Single(item => item.IsCheckable);
        Assert.Same(main, menu.DataContext);
        Assert.Equal(main.StatusText, items[0].Header);
        Assert.Equal("Stop sharing", items[1].Header);
        Assert.Equal("Open Amisona", items[2].Header);
        Assert.True(startWithWindows.IsChecked);

        startWithWindows.SetCurrentValue(MenuItem.IsCheckedProperty, false); // what a click on it does

        Assert.False(main.StartWithWindows);
        Assert.Contains("SetStartWithWindows False", engine.Calls);
    });

    [Fact]
    public void Sharing_can_stop_and_start_again() => OnSta(() =>
    {
        var main = NewViewModel(out _);
        using var tray = NewTray(main);
        var stopped = tray.TaskbarIcon.TrayIcon.Icon;

        main.Apply(Snap.Sharing());
        var sharing = tray.TaskbarIcon.TrayIcon.Icon;
        main.Apply(Snap.Sharing() with { Sharing = false });
        var stoppedAgain = tray.TaskbarIcon.TrayIcon.Icon;
        main.Apply(Snap.Sharing());

        Assert.NotEqual(stopped, sharing);
        Assert.Equal(stopped, stoppedAgain);
        Assert.Equal(sharing, tray.TaskbarIcon.TrayIcon.Icon);
    });

    [Fact]
    public void A_tooltip_the_shell_refuses_is_let_go() => OnSta(() =>
    {
        var main = NewViewModel(out _);
        using var tray = new TrayIcon(main, () => { }, () => { }, PretendAdded, RetryInterval);

        var error = Record.Exception(() => main.Apply(Snap.Sharing()));

        Assert.Null(error);
    });

    [Fact]
    public void A_change_the_shell_refuses_is_kept_for_when_the_taskbar_comes_back() => OnSta(() =>
    {
        var main = NewViewModel(out _);
        using var tray = new TrayIcon(main, () => { }, () => { }, PretendAdded, RetryInterval);
        var kept = tray.TaskbarIcon.TrayIcon; // H.NotifyIcon adds the icon again from these when the taskbar restarts
        var stopped = kept.Icon;

        main.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds")));
        var sharing = kept.Icon;
        var sharingText = kept.ToolTip;
        var expectedSharingText = $"Amisona: {main.StatusText}";
        main.Apply(Snap.Sharing() with { Sharing = false });

        Assert.NotEqual(stopped, sharing);
        Assert.Equal(expectedSharingText, sharingText);
        Assert.Equal(stopped, kept.Icon);
        Assert.Equal($"Amisona: {main.StatusText}", kept.ToolTip);
    });

    [Fact]
    public void When_the_taskbar_comes_back_without_the_icon_it_tries_again() => OnSta(() =>
    {
        var main = NewViewModel(out _);
        var attempts = 0;
        // This create never really adds the icon, as if H.NotifyIcon's own re-add after the restart had been refused.
        using var tray = new TrayIcon(main, () => { }, () => { }, _ => attempts++, RetryInterval);

        RaiseTaskbarCreated(tray.TaskbarIcon);
        PumpUntil(() => attempts == 2);
        Pump(RetryInterval * 10);

        Assert.Equal(2, attempts);
    });

    [Fact]
    public void An_icon_already_let_go_is_not_tried_again() => OnSta(() =>
    {
        var main = NewViewModel(out _);

        Assert.Throws<ObjectDisposedException>(() => new TrayIcon(main, () => { }, () => { }, _ => throw new ObjectDisposedException("TrayIcon"), RetryInterval));
    });

    [Fact]
    public void When_the_shell_refuses_the_icon_it_tries_again_until_it_is_added() => OnSta(() =>
    {
        var main = NewViewModel(out _);
        var attempts = 0;
        using var tray = new TrayIcon(main, () => { }, () => { }, _ =>
        {
            if (++attempts < 3)
            {
                throw new InvalidOperationException("TryCreate failed."); // what ForceCreate throws when the shell says no
            }
        }, RetryInterval);

        PumpUntil(() => attempts == 3);
        Pump(RetryInterval * 10);

        Assert.Equal(3, attempts);
    });

    [Fact]
    public void Quitting_stops_the_retries() => OnSta(() =>
    {
        var main = NewViewModel(out _);
        var attempts = 0;
        var tray = new TrayIcon(main, () => { }, () => { }, _ =>
        {
            attempts++;
            throw new InvalidOperationException("TryCreate failed.");
        }, RetryInterval);
        PumpUntil(() => attempts >= 2);

        tray.Dispose();
        var before = attempts;
        Pump(RetryInterval * 10);

        Assert.True(before >= 2);
        Assert.Equal(before, attempts);
    });

    [Fact]
    public void A_tray_that_cannot_be_built_leaves_nothing_subscribed() => OnSta(() =>
    {
        var main = NewViewModel(out _);
        var handlers = Handlers(main);

        Assert.Throws<Win32Exception>(() => new TrayIcon(main, () => { }, () => { }, _ => throw new Win32Exception(), RetryInterval));

        Assert.Equal(handlers, Handlers(main));
    });

    private static MainViewModel NewViewModel(out FakeSharingEngine engine)
    {
        engine = new FakeSharingEngine();
        return new MainViewModel(engine, new FakeAutostart());
    }

    private static TrayIcon NewTray(MainViewModel main) => new(main, () => { }, () => { }, _ => { }, RetryInterval);

    /// <summary>
    /// Marks the icon as added without adding it, under a new id the shell has never seen, so the shell refuses every
    /// change to it, as it does while Explorer restarts. Relies on H.NotifyIcon 2.4.1's internals: the private setter
    /// of TrayIcon.IsCreated.
    /// </summary>
    private static void PretendAdded(TaskbarIcon icon)
    {
        icon.Id = Guid.NewGuid();
        typeof(H.NotifyIcon.Core.TrayIcon).GetProperty(nameof(icon.TrayIcon.IsCreated))!.SetValue(icon.TrayIcon, true);
    }

    /// <summary>
    /// Raises TaskbarCreated, as when Explorer restarts, to every handler but H.NotifyIcon's own re-add, which would put
    /// a real icon on the taskbar. Relies on H.NotifyIcon 2.4.1's internals: the event's backing field.
    /// </summary>
    private static void RaiseTaskbarCreated(TaskbarIcon icon)
    {
        var window = icon.TrayIcon.MessageWindow;
        var handlers = (EventHandler?)typeof(H.NotifyIcon.Core.MessageWindow)
            .GetField(nameof(window.TaskbarCreated), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(window);
        var all = handlers?.GetInvocationList().Cast<EventHandler>().ToList() ?? [];
        Assert.Single(all, handler => handler.Target is TaskbarIcon); // the library's re-add, left out
        foreach (var handler in all.Where(handler => handler.Target is not TaskbarIcon))
        {
            handler(window, EventArgs.Empty);
        }
    }

    private static int Handlers(ObservableObject observable) =>
        (typeof(ObservableObject).GetField(nameof(ObservableObject.PropertyChanged), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(observable) as Delegate)?.GetInvocationList().Length ?? 0;

    /// <summary>Runs <paramref name="test"/> on its own STA thread and rethrows whatever it throws.</summary>
    private static void OnSta(Action test)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    /// <summary>Lets the dispatcher run what is queued (bindings, timers) for <paramref name="time"/>.</summary>
    private static void Pump(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(time, DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void PumpUntil(Func<bool> done)
    {
        var deadline = Environment.TickCount64 + 5000;
        while (!done() && Environment.TickCount64 < deadline)
        {
            Pump(TimeSpan.FromMilliseconds(5));
        }
    }
}
