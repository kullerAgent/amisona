using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Amisona.App.Infrastructure;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;

namespace Amisona.App.ViewModels;

/// <summary>The "Sound from" card on the left of the window (spec 7).</summary>
public sealed partial class SourceCardViewModel : ObservableObject
{
    /// <summary>The meter shows −60 dB to 0 dB.</summary>
    private const double FloorDb = -60;

    /// <summary>How fast the meter falls, so it empties in a bit over a second however often snapshots come.</summary>
    private const double FallPerSecond = 0.8;

    /// <summary>How long the source has to stay quiet before the card says nothing is playing.</summary>
    internal const long QuietMilliseconds = 3000;

    private readonly ISharingEngine engine;
    private readonly Func<long> nowMilliseconds;
    private readonly RecentEdit pickEdit;
    private string devicesSignature = "";
    private string? sourceId;

    /// <summary>A device picked in the dropdown but not sent yet: the list is open, or the arrow keys are moving.</summary>
    private string? pickedId;

    /// <summary>The device last sent; snapshots from before it arrived are ignored while <see cref="pickEdit"/> holds.</summary>
    private string? sentId;
    private bool capturing;
    private long loudAt;
    private long levelAt;
    private bool applying;

    public SourceCardViewModel(ISharingEngine engine, Func<long> nowMilliseconds)
    {
        this.engine = engine;
        this.nowMilliseconds = nowMilliseconds;
        pickEdit = new RecentEdit(nowMilliseconds);
    }

    [ObservableProperty]
    public partial IReadOnlyList<DeviceChoice> Choices { get; private set; } = [];

    [ObservableProperty]
    public partial DeviceChoice? Selected { get; set; }

    [ObservableProperty]
    public partial string Name { get; private set; } = "";

    /// <summary>"Your Windows output" hint.</summary>
    [ObservableProperty]
    public partial bool IsWindowsOutput { get; private set; }

    /// <summary>"Windows isn't playing into this device" and its button.</summary>
    [ObservableProperty]
    public partial bool ShowMakeWindowsOutput { get; private set; }

    /// <summary>The level meter, 0–1 on a decibel scale, falling smoothly; 0 while nothing is captured.</summary>
    [ObservableProperty]
    public partial double Level { get; private set; }

    /// <summary>
    /// Sharing, and the source has been silent for a few seconds. Earbuds that pause the music when taken off look like
    /// Amisona went quiet; this says the source itself is silent.
    /// </summary>
    [ObservableProperty]
    public partial bool NothingPlaying { get; private set; }

    [ObservableProperty]
    public partial string? StatusText { get; private set; }

    [ObservableProperty]
    public partial string? LossesText { get; private set; }

    /// <summary>
    /// Sound flows from the source to at least one output, and the source isn't silent: its port lights up and the
    /// cables move. Set by the main view model.
    /// </summary>
    [ObservableProperty]
    public partial bool IsFlowing { get; internal set; }

    public void Apply(EngineSnapshot snapshot)
    {
        applying = true;
        try
        {
            var source = snapshot.Source;
            sourceId = source?.DeviceId;
            var signature = DeviceChoice.Signature(snapshot.Devices) + "\n" + sourceId + "|" + source?.Name;
            if (signature != devicesSignature)
            {
                devicesSignature = signature;
                var choices = snapshot.Devices.Select(device => new DeviceChoice(device)).ToList();
                if (source is not null && choices.All(choice => choice.Id != source.DeviceId))
                {
                    choices.Insert(0, DeviceChoice.Unlisted(source.DeviceId, source.Name));
                }

                // Sorted after the insert: a source Windows no longer lists heads the folded group, not the list.
                Choices = DeviceChoice.ShownFirst(choices);
            }

            var shownId = pickedId ?? (pickEdit.Active ? sentId : sourceId);
            Selected = Choices.FirstOrDefault(choice => choice.Id == shownId);
            Name = source?.Name ?? "";
            IsWindowsOutput = source?.IsWindowsOutput == true;
            ShowMakeWindowsOutput = source is not null && !source.IsWindowsOutput
                && snapshot.Devices.Any(device => device.Device.Id == source.DeviceId && device.Device.IsActive);
            StatusText = source is null ? null : Texts.SourceStatus(source);
            LossesText = snapshot.Sharing && source is not null ? Texts.Losses(source.Losses) : null;
            UpdateLevel(snapshot.Sharing && source?.Status == CaptureStatus.Running ? source : null);
        }
        finally
        {
            applying = false;
        }
    }

    /// <summary>
    /// Sends the device picked in the dropdown, once the pick is final: the list closed, Enter, or the dropdown lost
    /// focus. Moving through the list with the arrow keys picks nothing yet.
    /// </summary>
    public void CommitPick()
    {
        if (pickedId is not { } id)
        {
            return;
        }

        pickedId = null;

        // Compared with what the card shows: right after a pick was sent, that is the pick, not the old source.
        if (id == (pickEdit.Active ? sentId : sourceId))
        {
            return;
        }

        sentId = id;
        pickEdit.Mark();
        engine.SetSource(id);
    }

    /// <summary>Peak 0–1 → meter 0–1 on a −60…0 dB scale.</summary>
    internal static double MeterLevel(float peak) =>
        peak <= 0 ? 0 : Math.Clamp((20 * Math.Log10(peak) - FloorDb) / -FloorDb, 0, 1);

    partial void OnSelectedChanged(DeviceChoice? value)
    {
        if (!applying && value is not null)
        {
            pickedId = value.Id;
        }
    }

    [RelayCommand]
    private void MakeWindowsOutput() => engine.MakeSourceWindowsOutput();

    /// <param name="running">The source while it is captured; null otherwise.</param>
    private void UpdateLevel(SourceSnapshot? running)
    {
        var now = nowMilliseconds();
        if (running is null)
        {
            capturing = false;
            Level = 0;
            NothingPlaying = false;
            return;
        }

        if (!capturing)
        {
            // The quiet stretch is counted from when the capture started, not from the last snapshot before it.
            capturing = true;
            loudAt = now;
            levelAt = now;
        }

        var target = MeterLevel(running.Peak);
        var fallen = Level - (FallPerSecond * (now - levelAt) / 1000.0);
        Level = Math.Max(target, Math.Max(0, fallen));
        levelAt = now;
        if (target > 0)
        {
            loudAt = now;
        }

        NothingPlaying = now - loudAt >= QuietMilliseconds;
    }
}
