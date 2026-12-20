using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Amisona.App.Infrastructure;
using Amisona.App.Motion;
using Amisona.App.Startup;
using Amisona.App.Theme;
using Amisona.App.Tray;
using Amisona.App.ViewModels;
using Amisona.App.Views;
using Amisona.Core;
using Amisona.Core.Hosting;
using Amisona.Core.Logging;
using Amisona.Core.Settings;
using Amisona.Core.Windows;

namespace Amisona.App;

/// <summary>
/// The composition root (spec 6.8): one copy at a time (new or old version), the log, the engine thread with the engine,
/// the window, the tray icon, and an orderly shutdown. Closing the window only hides it; Quit (or Windows signing out)
/// exits.
/// </summary>
public partial class App : Application
{
    /// <summary>Per user session; the suffix keeps it from clashing with anything else called Amisona.</summary>
    private const string InstanceName = @"Local\Amisona-791e33b5";

    /// <summary>How long Quit waits for the engine to let go of the audio devices before exiting anyway.</summary>
    private static readonly TimeSpan EngineReleaseTimeout = TimeSpan.FromSeconds(5);

    /// <summary>At sign-in Windows audio can come up after the app: a launch with --minimized tries for a minute.</summary>
    private const int SignInAttempts = 12;
    private static readonly TimeSpan SignInRetryDelay = TimeSpan.FromSeconds(5);

    private OneCopy? copy;
    private FileLog? log;
    private SystemMotionPolicy? motion;
    private ThemeWatcher? theme;
    private SerialDispatcher? engineThread;
    private WasapiDeviceCatalog? catalog;
    private EngineHost? engine;
    private MainWindow? window;
    private TrayIcon? tray;
    private bool exiting;
    private bool failing;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var options = StartupOptions.Parse(e.Args);
        var autostart = RegistryAutostart.ForThisApp();
        log = new FileLog(FileLog.DefaultFolder);
        var launch = Launch.Decide(options, autostart, InstanceName, OldName.Instance, () => Dispatcher.BeginInvoke(ShowWindow));
        if (launch.Copy is null)
        {
            if (launch.LogLine is { } line)
            {
                log.Info(line);
            }

            if (launch.Message is { } message)
            {
                MessageBox.Show(message, "Amisona", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            Shutdown();
            return;
        }

        copy = launch.Copy;

        log.Info($"Amisona {Assembly.GetExecutingAssembly().GetName().Version} starting{(options.Minimized ? " minimized" : "")}");
        DispatcherUnhandledException += OnUnhandledUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => log.Error("Unhandled error", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            log.Error("Unobserved task error", args.Exception);
            args.SetObserved();
        };
        motion = new SystemMotionPolicy();
        theme = new ThemeWatcher(Resources, motion);

        var engineLog = log;
        engineThread = new SerialDispatcher(ex => engineLog.Error("Engine error", ex));
        for (var attempt = 1; engine is null; attempt++)
        {
            try
            {
                (catalog, engine) = engineThread.Invoke(CreateEngine);
            }
            catch (Exception ex) when (options.Minimized && attempt < SignInAttempts)
            {
                // No window or tray icon exists yet, so waiting here holds nothing up.
                log.Error($"Couldn't reach Windows audio yet (attempt {attempt}); trying again in {SignInRetryDelay.TotalSeconds:0} s", ex);
                Thread.Sleep(SignInRetryDelay);
            }
            catch (Exception ex)
            {
                log.Error("Couldn't start the audio engine", ex);
                MessageBox.Show(
                    "Amisona couldn't reach Windows audio. Check that the Windows Audio service is running, then start Amisona again.\n\n" + ex.Message,
                    "Amisona",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Quit();
                return;
            }
        }

        var viewModel = new MainViewModel(engine, autostart, later: After);
        var pump = new LatestValuePump<EngineSnapshot>(action => Dispatcher.BeginInvoke(action), viewModel.Apply);
        engine.SnapshotPublished += pump.Push;
        window = new MainWindow(viewModel, motion);
        TitleBar.Follow(window, theme);
        window.Closing += (_, args) =>
        {
            if (!exiting)
            {
                args.Cancel = true; // spec 7: closing the window minimises to the tray
                window.Hide();
            }
        };
        // Ten snapshots a second only while the window can be seen; hidden in the tray, one a second.
        var host = engine;
        void UpdateLiveUpdates() => host.SetLiveUpdates(window.IsVisible && window.WindowState != WindowState.Minimized);
        window.IsVisibleChanged += (_, _) => UpdateLiveUpdates();
        window.StateChanged += (_, _) => UpdateLiveUpdates();
        UpdateLiveUpdates();
        tray = new TrayIcon(viewModel, ShowWindow, Quit, motion);
        SessionEnding += (_, _) => Quit();
        engine.RequestSnapshot();
        if (!options.Minimized)
        {
            ShowWindow();
        }
    }

    /// <summary>Runs on the engine thread: the catalog and everything that subscribes to it live there.</summary>
    private (WasapiDeviceCatalog, EngineHost) CreateEngine()
    {
        var newCatalog = new WasapiDeviceCatalog(engineThread!);
        try
        {
            var host = new EngineHost(
                newCatalog,
                new WasapiCaptureFactory(newCatalog),
                new WasapiOutputFactory(newCatalog),
                new PolicyConfigDefaultOutputSetter(),
                new SystemClock(),
                engineThread!,
                CarriedOverSettingsStore.ForThisApp(log!),
                log!);
            return (newCatalog, host);
        }
        catch
        {
            newCatalog.Dispose();
            throw;
        }
    }

    private void ShowWindow()
    {
        if (window is null || exiting)
        {
            return;
        }

        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    /// <summary>
    /// Quit: release the engine on its own thread (sharing stops, the saved "resume sharing" stays as it is), then the
    /// thread itself. Each step runs even if one before it fails, and the app shuts down whatever happens: a driver
    /// that hangs while a device closes holds the exit up for about <see cref="EngineReleaseTimeout"/>, plus up to 2 s
    /// for the engine thread to end.
    /// </summary>
    private void Quit()
    {
        if (exiting)
        {
            return;
        }

        exiting = true;
        try
        {
            Release("the tray icon", () => tray?.Dispose());
            if (engineThread is { } thread)
            {
                Release("the audio engine", () =>
                {
                    var released = Task.Run(() => thread.Invoke(() =>
                    {
                        engine?.Dispose();
                        catalog?.Dispose();
                    }));
                    if (!released.Wait(EngineReleaseTimeout))
                    {
                        log?.Error($"The audio engine took more than {EngineReleaseTimeout.TotalSeconds:0} s to close; exiting anyway");
                    }
                });
                Release("the engine thread", thread.Dispose);
            }

            Release("the theme watcher", () => theme?.Dispose());
            Release("the motion setting", () => motion?.Dispose());
            log?.Info("Amisona exited");
            Release("the one-copy claim", () => copy?.Dispose());
            Release("the window", () => window?.Close());
        }
        finally
        {
            Shutdown();
        }
    }

    /// <summary>Runs <paramref name="action"/> once, after <paramref name="delay"/>, on the UI thread.</summary>
    private static void After(TimeSpan delay, Action action)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            action();
        };
        timer.Start();
    }

    private void Release(string what, Action release)
    {
        try
        {
            release();
        }
        catch (Exception ex)
        {
            log?.Error($"Couldn't release {what}", ex);
        }
    }

    private void OnUnhandledUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        log?.Error("Unhandled error", e.Exception);
        e.Handled = true;

        // The message box runs a message loop, so more errors can arrive while it shows: one box, one quit.
        if (failing)
        {
            return;
        }

        failing = true;
        MessageBox.Show(
            $"Amisona ran into a problem and has to close. The details are in the log:\n{log?.Folder}",
            "Amisona",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        Quit();
    }
}
