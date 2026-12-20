using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Amisona.App.Infrastructure;
using Amisona.App.Motion;
using Amisona.App.Startup;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;

namespace Amisona.App.ViewModels;

/// <summary>
/// The window and the tray menu (spec 7). <see cref="Apply"/> takes each snapshot on the UI thread; commands go to the
/// engine, which answers with the next snapshot.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    /// <summary>How long a removed output's tile takes to collapse before it leaves the list, with a frame or two to spare.</summary>
    internal static readonly TimeSpan LeaveTime = MotionTimings.Normal.TimeSpan + TimeSpan.FromMilliseconds(40);

    private readonly ISharingEngine engine;
    private readonly IAutostart autostart;
    private readonly Func<long> now;
    private readonly Action<TimeSpan, Action> later;
    private readonly RecentEdit keepEdit;
    private readonly RecentEdit autostartEdit;
    private string addableSignature = "";
    private int? noticeId;
    private bool autostartSynced;
    private bool applying;

    /// <param name="later">Runs an action after a wait, on the UI thread; at once when left out (tests).</param>
    public MainViewModel(ISharingEngine engine, IAutostart autostart, Func<long>? nowMilliseconds = null, Action<TimeSpan, Action>? later = null)
    {
        this.engine = engine;
        this.autostart = autostart;
        now = nowMilliseconds ?? (() => Environment.TickCount64);
        this.later = later ?? ((_, action) => action());
        keepEdit = new RecentEdit(now);
        autostartEdit = new RecentEdit(now);
        Source = new SourceCardViewModel(engine, now);
        FirstRun = new FirstRunViewModel(engine);
    }

    public SourceCardViewModel Source { get; }

    public FirstRunViewModel FirstRun { get; }

    public ObservableCollection<OutputNodeViewModel> Outputs { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleSharingCommand))]
    public partial bool IsFirstRun { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TraySharingText))]
    public partial bool Sharing { get; private set; }

    /// <summary>Sound is captured and at least one output plays it.</summary>
    [ObservableProperty]
    public partial bool IsFlowing { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "Not sharing";

    /// <summary>Playback devices not yet added, without the source (spec 7: Add output); connected real ones first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAddOutput))]
    public partial IReadOnlyList<DeviceChoice> AddableDevices { get; private set; } = [];

    /// <summary>The Add output menu: connected real devices, the rest under "N more devices" (addendum 2.3).</summary>
    public FoldingDeviceList Addable { get; } = new();

    /// <summary>False shows the empty state that says how to add one.</summary>
    [ObservableProperty]
    public partial bool HasOutputs { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? NoticeText { get; private set; }

    [ObservableProperty]
    public partial bool KeepWindowsOutput { get; set; }

    [ObservableProperty]
    public partial string KeepWindowsLabel { get; private set; } = "Keep Windows on the source";

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    /// <summary>
    /// "Start sharing" or "Stop sharing": the tray menu, and the halo button's screen-reader name and tooltip, which
    /// have no words of their own.
    /// </summary>
    public string TraySharingText => Sharing ? "Stop sharing" : "Start sharing";

    public bool HasNotice => NoticeText is not null;

    public bool CanAddOutput => AddableDevices.Count > 0;

    public void Apply(EngineSnapshot snapshot)
    {
        applying = true;
        try
        {
            IsFirstRun = snapshot.IsFirstRun;
            Sharing = snapshot.Sharing;
            StatusText = Texts.SharingStatus(snapshot);
            IsFlowing = snapshot.Sharing
                && snapshot.Source?.Status == CaptureStatus.Running
                && snapshot.Outputs.Any(output => output.State == OutputState.Playing);
            NoticeText = snapshot.Notice?.Text;
            noticeId = snapshot.Notice?.Id;
            KeepWindowsLabel = $"Keep Windows on {snapshot.Source?.Name ?? "the source"}";
            if (!keepEdit.Active)
            {
                KeepWindowsOutput = snapshot.KeepWindowsOutput;
            }

            if (!autostartEdit.Active)
            {
                StartWithWindows = snapshot.StartWithWindows;
            }

            Source.Apply(snapshot);
            Source.IsFlowing = IsFlowing && !Source.NothingPlaying;
            FirstRun.Apply(snapshot);
            ApplyOutputs(snapshot);
            HasOutputs = Outputs.Any(node => !node.IsLeaving);
            ApplyAddable(snapshot);
        }
        finally
        {
            applying = false;
        }

        // Once set up, the Run entry is rewritten at every launch, so it follows the exe if it moves.
        if (!autostartSynced && !snapshot.IsFirstRun)
        {
            autostartSynced = true;
            autostart.SetEnabled(snapshot.StartWithWindows);
        }
    }

    partial void OnKeepWindowsOutputChanged(bool value)
    {
        if (!applying)
        {
            keepEdit.Mark();
            engine.SetKeepWindowsOutput(value);
        }
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (applying)
        {
            return;
        }

        if (!autostart.SetEnabled(value))
        {
            // Windows' setting couldn't be written: the switch goes back rather than show something untrue.
            applying = true;
            try
            {
                StartWithWindows = !value;
            }
            finally
            {
                applying = false;
            }

            return;
        }

        autostartEdit.Mark();
        engine.SetStartWithWindows(value);
    }

    /// <summary>The first run starts sharing with its own button, once a source and outputs are picked.</summary>
    private bool CanToggleSharing() => !IsFirstRun;

    [RelayCommand(CanExecute = nameof(CanToggleSharing))]
    private void ToggleSharing()
    {
        if (Sharing)
        {
            engine.StopSharing();
        }
        else
        {
            engine.StartSharing();
        }
    }

    [RelayCommand]
    private void DismissNotice()
    {
        if (noticeId is int id)
        {
            engine.DismissNotice(id);
        }
    }

    [RelayCommand]
    private void AddOutput(DeviceChoice choice) => engine.AddOutput(choice.Id);

    /// <summary>
    /// Keeps each node's view model (and so its expanded state and fader) while its output stays. A removed output's
    /// node stays, leaving, until its tile has collapsed (addendum 2.5); one that comes back meanwhile stays put.
    /// </summary>
    private void ApplyOutputs(EngineSnapshot snapshot)
    {
        var source = snapshot.Source;
        var wanted = snapshot.Outputs;
        foreach (var gone in Outputs.Where(node => !node.IsLeaving && wanted.All(output => output.Key != node.Key)).ToList())
        {
            gone.IsLeaving = true;
            var leave = ++gone.Leaves;
            later(LeaveTime, () =>
            {
                if (gone.IsLeaving && gone.Leaves == leave)
                {
                    Outputs.Remove(gone);
                }
            });
        }

        var ordered = new List<OutputNodeViewModel>();
        foreach (var output in wanted)
        {
            var node = Outputs.FirstOrDefault(n => n.Key == output.Key);
            if (node is null)
            {
                node = new OutputNodeViewModel(engine, output, source, now);
                Outputs.Add(node);
            }
            else
            {
                node.IsLeaving = false;
                node.Apply(output, source);
            }

            ordered.Add(node);
        }

        // The staying nodes in the engine's order; leaving ones stay listed while they collapse.
        for (var k = 0; k < ordered.Count; k++)
        {
            var staying = Outputs.Where(node => !node.IsLeaving).ToList();
            if (!ReferenceEquals(staying[k], ordered[k]))
            {
                Outputs.Move(Outputs.IndexOf(ordered[k]), Outputs.IndexOf(staying[k]));
            }
        }
    }

    private void ApplyAddable(EngineSnapshot snapshot)
    {
        var taken = snapshot.Outputs.Select(output => output.DeviceId).ToHashSet();
        var addable = snapshot.Devices
            .Where(device => !taken.Contains(device.Device.Id) && device.Device.Id != snapshot.Source?.DeviceId)
            .ToList();
        var signature = DeviceChoice.Signature(addable);
        if (signature != addableSignature)
        {
            addableSignature = signature;
            AddableDevices = DeviceChoice.ShownFirst(addable.Select(device => new DeviceChoice(device)));
            Addable.Set(AddableDevices);
        }
    }
}
