using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Amisona.App.Motion;
using Amisona.App.Startup;
using Amisona.App.Theme;
using Amisona.App.ViewModels;
using Amisona.App.Views;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;

namespace Amisona.Render;

/// <summary>
/// Draws the window off the screen from made-up snapshots and saves PNGs (addendum 5, "off-screen renders"): the main
/// window sharing, stopped, as the README shows it and in its rarer states (an error, a full fader, a pause, a long
/// source name), and the first run, in the dark, light and high-contrast palettes, at the default and the minimum size.
/// Every device name is made up, so the pictures are safe to publish. It never touches audio or
/// the app's settings: the engine here is a stand-in that does nothing. The high-contrast renders use whatever system
/// colours this PC has, so they show the structure only; a real contrast theme is checked by hand. Popups (the settings
/// popover, the Add output menu) and the part of a list scrolled out of view aren't in the renders.
/// Run: dotnet run --project tools/Amisona.Render -- [output folder]; by default a folder in the temp folder.
/// </summary>
internal static class Program
{
    private static readonly (string Name, Size Size)[] Sizes = [("default", new Size(760, 640)), ("minimum", new Size(560, 460))];

    [STAThread]
    private static int Main(string[] args)
    {
        var output = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "Amisona-renders"));
        Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var motion = new StillMotion();
        ResourceDictionary? styles = null;
        foreach (var mode in new[] { "Dark", "Light", "HighContrast" })
        {
            // Fluent's own controls (the dropdowns) follow the theme mode; the app's colours follow the palette.
#pragma warning disable WPF0001
            app.ThemeMode = mode == "Dark" ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
            // ThemeMode keeps Fluent's own dictionary among the merged ones, so only the app's styles are swapped.
            if (styles is not null)
            {
                app.Resources.MergedDictionaries.Remove(styles);
            }

            styles = new ResourceDictionary { Source = new Uri("pack://application:,,,/Amisona;component/Theme/Styles.xaml") };
            app.Resources.MergedDictionaries.Add(styles);
            new ThemeWatcher(app.Resources, motion, listen: false).Apply(mode, crossfade: false);

            foreach (var (screen, snapshot, prepare) in Screens())
            {
                foreach (var (sizeName, size) in Sizes)
                {
                    var file = Path.Combine(output, $"{screen}-{mode.ToLowerInvariant()}-{sizeName}.png");
                    Render(snapshot, prepare, motion, size, file);
                    Console.WriteLine(file);
                }
            }
        }

        app.Shutdown();
        return 0;
    }

    private static IEnumerable<(string Name, EngineSnapshot Snapshot, Action<MainViewModel> Prepare)> Screens()
    {
        var devices = new List<ListedDevice>
        {
            Device("spdif", "Digital output", ConnectionKind.Usb, EndpointFormFactor.Spdif),
            Device("a", "Headphones A", ConnectionKind.Bluetooth),
            Device("b", "Earbuds B", ConnectionKind.Bluetooth),
            Device("c", "Speaker C", ConnectionKind.Bluetooth, active: false),
            Device("usb", "USB headset", ConnectionKind.Usb),
            Device("hdmi", "Display audio", ConnectionKind.Hdmi, EndpointFormFactor.DisplayAudio),
            Device("vm1", "Virtual mixer input", ConnectionKind.Virtual),
            Device("vm2", "Virtual mixer AUX", ConnectionKind.Virtual),
            Device("hf", "Headset A (hands-free)", ConnectionKind.HandsFree, active: false),
        };
        var source = new SourceSnapshot("spdif", "Digital output", CaptureStatus.Running, null, IsWindowsOutput: true, Peak: 0.35f, Losses: 0, Resumes: 0, ProAudioPriority: true);
        IReadOnlyList<OutputSnapshot> outputs =
        [
            Output(1, "a", "Headphones A", OutputState.Playing, 70, ConnectionKind.Bluetooth, 44100, 240),
            Output(2, "b", "Earbuds B", OutputState.Playing, 50, ConnectionKind.Bluetooth, 48000, 240),
            Output(3, "c", "Speaker C", OutputState.Waiting, 80, ConnectionKind.Bluetooth, null, null) with { Connecting = true },
        ];
        var notice = new Notice(1, "Windows switched its output to Earbuds B when they reconnected. Moved it back to Digital output.");

        yield return ("main", new EngineSnapshot(false, true, source, outputs, devices, "spdif", true, false, notice), main => main.Outputs[1].IsExpanded = true);
        yield return ("stopped", new EngineSnapshot(false, false, source with { Status = CaptureStatus.Stopped }, outputs.Select(o => o with { State = OutputState.Stopped, Connecting = false }).ToList(), devices, "spdif", true, false, null), _ => { });
        // The README's picture (scripts/make-readme-images.ps1): the everyday setup. The sound comes from the
        // headphones Windows plays on, two more devices play along, and there's no notice.
        var headphones = source with { DeviceId = "a", Name = "Headphones A" };
        IReadOnlyList<OutputSnapshot> playAlong =
        [
            outputs[1],
            Output(3, "c", "Speaker C", OutputState.Playing, 80, ConnectionKind.Bluetooth, 44100, 140),
        ];
        var allOn = devices.Select(d => d.Device.Id == "c" ? Device("c", "Speaker C", ConnectionKind.Bluetooth) : d).ToList();
        yield return ("readme", new EngineSnapshot(false, true, headphones, playAlong, allOn, "a", true, false, null), main => main.Outputs[0].IsExpanded = true);
        IReadOnlyList<OutputSnapshot> rare =
        [
            Output(1, "a", "Headphones A", OutputState.Playing, 100, ConnectionKind.Bluetooth, 44100, 240),
            Output(2, "b", "Earbuds B", OutputState.Error, 50, ConnectionKind.Bluetooth, null, null) with { Error = "Windows wouldn't open it (device busy)" },
            Output(4, "usb", "USB headset", OutputState.Paused, 60, ConnectionKind.Usb, 48000, 20),
        ];
        // Too long for the source card, so it should end in "…".
        const string LongName = "Digital output (USB audio adapter)";
        var longNamed = devices.Select(d => d.Device.Id == "spdif" ? Device("spdif", LongName, ConnectionKind.Usb, EndpointFormFactor.Spdif) : d).ToList();
        yield return ("states", new EngineSnapshot(false, true, source with { Name = LongName }, rare, longNamed, "spdif", true, false, null), main => main.Outputs[1].IsExpanded = true);
        yield return ("first-run", new EngineSnapshot(true, false, null, [], devices, "a", true, false, null), main =>
        {
            main.FirstRun.Picks.Shown[1].IsChecked = true;
            main.FirstRun.Picks.IsOpen = true;
        });
    }

    private static void Render(EngineSnapshot snapshot, Action<MainViewModel> prepare, IMotionPolicy motion, Size size, string file)
    {
        var viewModel = new MainViewModel(new IdleEngine(), new NoAutostart());
        viewModel.Apply(snapshot);
        prepare(viewModel);
        var window = new MainWindow(viewModel, motion)
        {
            Left = -20000,
            Top = -20000,
            Width = size.Width,
            Height = size.Height,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        try
        {
            window.Show();
            Pump(TimeSpan.FromMilliseconds(700));
            var content = (FrameworkElement)window.Content;
            const double Scale = 1.5;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth * Scale), (int)Math.Ceiling(content.ActualHeight * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(file);
            encoder.Save(stream);
        }
        finally
        {
            window.Close();
        }
    }

    private static void Pump(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(time, DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static ListedDevice Device(string id, string name, ConnectionKind connection, EndpointFormFactor formFactor = EndpointFormFactor.Headphones, bool active = true) =>
        new(new DeviceInfo(id, name, active ? EndpointState.Active : EndpointState.Unplugged, formFactor, null, connection), name);

    private static OutputSnapshot Output(int key, string id, string name, OutputState state, int volume, ConnectionKind connection, int? rate, double? latency) =>
        new(new OutputKey(key), id, name, name, volume, 100, state, null, false, [], connection, rate, 0, latency);

    /// <summary>Still frames: what the window looks like with animation effects off.</summary>
    private sealed class StillMotion : IMotionPolicy
    {
        public bool AnimationsAllowed => false;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class NoAutostart : IAutostart
    {
        public bool SetEnabled(bool enabled) => true;
    }

    /// <summary>An engine that does nothing: the renders only need the window to draw a snapshot.</summary>
    private sealed class IdleEngine : ISharingEngine
    {
        public event Action<EngineSnapshot>? SnapshotPublished
        {
            add { }
            remove { }
        }

        public void StartSharing()
        {
        }

        public void StopSharing()
        {
        }

        public void RequestSnapshot()
        {
        }

        public void SetLiveUpdates(bool live)
        {
        }

        public void DismissNotice(int noticeId)
        {
        }

        public void SetSource(string deviceId)
        {
        }

        public void MakeSourceWindowsOutput()
        {
        }

        public void AddOutput(string deviceId)
        {
        }

        public void RemoveOutput(OutputKey key)
        {
        }

        public void BindOutput(OutputKey key, string deviceId)
        {
        }

        public void RetryOutput(OutputKey key)
        {
        }

        public void SetVolume(OutputKey key, int percent)
        {
        }

        public void SetDelay(OutputKey key, int milliseconds)
        {
        }

        public Task<TestSoundResult> PlayTestSoundAsync(OutputKey key) => Task.FromResult(TestSoundResult.Played);

        public void SetKeepWindowsOutput(bool keep)
        {
        }

        public void SetStartWithWindows(bool start)
        {
        }

        public void CompleteFirstRun(string sourceId, IReadOnlyList<string> outputIds, bool makeWindowsOutput)
        {
        }
    }
}
