using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Amisona.App.Infrastructure;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;

namespace Amisona.App.ViewModels;

/// <summary>One output node on the right of the window (spec 7). Updated from snapshots on the UI thread.</summary>
public sealed partial class OutputNodeViewModel : ObservableObject
{
    private readonly ISharingEngine engine;
    private readonly RecentEdit volumeEdit;
    private readonly RecentEdit delayEdit;
    private string candidatesSignature = "";
    private int? shownLatency;

    /// <summary>True while a snapshot is applied: those changes come from the engine and aren't sent back.</summary>
    private bool applying;

    public OutputNodeViewModel(ISharingEngine engine, OutputSnapshot snapshot, SourceSnapshot? source, Func<long> nowMilliseconds)
    {
        this.engine = engine;
        Key = snapshot.Key;
        DeviceId = snapshot.DeviceId;
        volumeEdit = new RecentEdit(nowMilliseconds);
        delayEdit = new RecentEdit(nowMilliseconds);
        Apply(snapshot, source);
    }

    public OutputKey Key { get; }

    /// <summary>The device this output was created for.</summary>
    public string DeviceId { get; }

    [ObservableProperty]
    public partial string Name { get; private set; } = "";

    [ObservableProperty]
    public partial string FullName { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFlowing), nameof(IsError), nameof(CanRetry))]
    public partial OutputState State { get; private set; }

    /// <summary>The source is being captured, so "Try again" can work (the Router waits for the source otherwise).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    public partial bool SourceRunning { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    public partial int Volume { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DelayText))]
    public partial int DelayMs { get; set; }

    /// <summary>Spec 7's info line, as separate facts: connection, sample rate, what the app adds.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> InfoParts { get; private set; } = [];

    [ObservableProperty]
    public partial string? DropoutText { get; private set; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>The output was removed: its tile collapses out, then it leaves the list (addendum 2.5).</summary>
    [ObservableProperty]
    public partial bool IsLeaving { get; internal set; }

    /// <summary>How many times it started leaving: a collapse's wait removes it only if no newer leave began.</summary>
    internal int Leaves { get; set; }

    /// <summary>Same-named devices to pick from (spec 6.2); empty when there is nothing to pick.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCandidates))]
    public partial IReadOnlyList<DeviceChoice> Candidates { get; private set; } = [];

    /// <summary>What the last test sound did, when it didn't play; cleared when the output's state changes.</summary>
    [ObservableProperty]
    public partial string? TestSoundMessage { get; private set; }

    public bool IsFlowing => State == OutputState.Playing;

    /// <summary>The details show the whole error, whether or not Try again can work yet.</summary>
    public bool IsError => State == OutputState.Error;

    public bool CanRetry => State == OutputState.Error && SourceRunning;

    public bool HasCandidates => Candidates.Count > 0;

    public string DelayText => $"{DelayMs} ms";

    /// <summary>What a screen reader names each card in the output list; without it, the type's name.</summary>
    public override string ToString() => Name;

    public void Apply(OutputSnapshot snapshot, SourceSnapshot? source)
    {
        applying = true;
        try
        {
            Name = snapshot.Name;
            FullName = snapshot.FullName;
            if (snapshot.State != State)
            {
                TestSoundMessage = null;
            }

            State = snapshot.State;
            SourceRunning = source?.Status == CaptureStatus.Running;
            StatusText = Texts.OutputStatus(snapshot, source);
            shownLatency = Texts.ShownLatency(snapshot.AddedLatencyMs, shownLatency);
            var info = Texts.OutputInfo(snapshot, shownLatency);
            if (!info.SequenceEqual(InfoParts))
            {
                InfoParts = info;
            }

            DropoutText = Texts.Dropouts(snapshot.Dropouts);
            if (!volumeEdit.Active)
            {
                Volume = snapshot.Volume;
            }

            if (!delayEdit.Active)
            {
                DelayMs = snapshot.DelayMs;
            }

            var signature = DeviceChoice.Signature(snapshot.Candidates);
            if (signature != candidatesSignature)
            {
                var hadCandidates = HasCandidates;
                candidatesSignature = signature;
                Candidates = snapshot.Candidates.Select(listed => new DeviceChoice(listed)).ToList();

                // The choice lives in the details, so open them when one is needed.
                if (!hadCandidates && HasCandidates)
                {
                    IsExpanded = true;
                }
            }
        }
        finally
        {
            applying = false;
        }
    }

    partial void OnVolumeChanged(int value)
    {
        if (!applying)
        {
            volumeEdit.Mark();
            engine.SetVolume(Key, value);
        }
    }

    partial void OnDelayMsChanged(int value)
    {
        if (!applying)
        {
            delayEdit.Mark();
            engine.SetDelay(Key, value);
        }
    }

    /// <summary>Spec 6.4: Waiting shows "Not connected"; the status line already gives an error's reason.</summary>
    [RelayCommand]
    private async Task TestSound()
    {
        TestSoundMessage = null;
        TestSoundMessage = await engine.PlayTestSoundAsync(Key) switch
        {
            TestSoundResult.Played => null,
            TestSoundResult.NotConnected => "Not connected",
            _ => "Couldn't play the test sound",
        };
    }

    [RelayCommand]
    private void Remove() => engine.RemoveOutput(Key);

    [RelayCommand]
    private void Retry() => engine.RetryOutput(Key);

    [RelayCommand]
    private void Pick(DeviceChoice choice) => engine.BindOutput(Key, choice.Id);
}
