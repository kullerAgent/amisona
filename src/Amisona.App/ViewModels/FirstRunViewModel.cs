using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Amisona.Core.Devices;
using Amisona.Core.Hosting;

namespace Amisona.App.ViewModels;

/// <summary>The first-run screen (spec 7): pick the source, tick the outputs, start sharing.</summary>
public sealed partial class FirstRunViewModel(ISharingEngine engine) : ObservableObject
{
    private string devicesSignature = "";
    private string? windowsOutputId;
    private string? lastSourceId;
    private DeviceChoice? suggestion;

    /// <summary>Ids the user ticked; kept while a device is the source or gone, so its tick returns with it.</summary>
    private readonly HashSet<string> tickedIds = [];

    [ObservableProperty]
    public partial IReadOnlyList<DeviceChoice> SourceChoices { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowMakeWindowsOutput), nameof(ShowTip))]
    public partial DeviceChoice? SelectedSource { get; set; }

    /// <summary>"Make it the Windows output": switch Windows to the source when sharing starts.</summary>
    [ObservableProperty]
    public partial bool MakeWindowsOutput { get; set; }

    /// <summary>Every device except the source, ticked ones kept across device changes; connected real ones first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DeviceChoice> Checklist { get; private set; } = [];

    /// <summary>The checklist as the screen shows it: connected real devices, the rest under "N more devices".</summary>
    public FoldingDeviceList Picks { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTip))]
    public partial string? TipText { get; private set; }

    public bool ShowMakeWindowsOutput => SelectedSource is { IsActive: true } source && source.Id != windowsOutputId;

    /// <summary>At least one device is ticked: the footer's hint to tick one goes.</summary>
    public bool HasTicked => Checklist.Any(choice => choice.IsChecked);

    /// <summary>Spec 7's silent-output tip, until that device is the source.</summary>
    public bool ShowTip => suggestion is not null && SelectedSource?.Id != suggestion.Id;

    public void Apply(EngineSnapshot snapshot)
    {
        windowsOutputId = snapshot.WindowsOutputId;
        var signature = DeviceChoice.Signature(snapshot.Devices) + "\n" + windowsOutputId;
        if (signature == devicesSignature)
        {
            return;
        }

        devicesSignature = signature;
        var selectedId = SelectedSource?.Id ?? snapshot.WindowsOutputId;
        SourceChoices = DeviceChoice.ShownFirst(snapshot.Devices.Select(device => new DeviceChoice(device)));
        SelectedSource = SourceChoices.FirstOrDefault(choice => choice.Id == selectedId) ?? SourceChoices.FirstOrDefault(choice => choice.IsActive);

        var suggested = SilentOutputSuggester.Suggest(snapshot.Devices.Select(device => device.Device));
        suggestion = suggested is null ? null : SourceChoices.First(choice => choice.Id == suggested.Id);
        TipText = suggestion is null ? null : Texts.Tip(suggestion.Name);
        RebuildChecklist();
        OnPropertyChanged(nameof(ShowMakeWindowsOutput));
        OnPropertyChanged(nameof(ShowTip));
    }

    partial void OnSelectedSourceChanged(DeviceChoice? value)
    {
        // WPF's ComboBox clears its pick while its list is replaced and pushes null in here; Apply puts the
        // source back right after, so a null is not a real choice.
        if (value is null)
        {
            return;
        }

        // "Use it" ticks "Make it the Windows output" for the device it picks (right after this); another device
        // starts unticked. A device-list refresh picks the same device again (even via that null) and keeps the tick.
        if (value.Id != lastSourceId)
        {
            MakeWindowsOutput = false;
        }

        lastSourceId = value.Id;
        RebuildChecklist();
    }

    private void RebuildChecklist()
    {
        foreach (var old in Checklist)
        {
            old.PropertyChanged -= OnChoiceChanged;
        }

        Checklist = SourceChoices
            .Where(choice => choice.Id != SelectedSource?.Id)
            .Select(choice => new DeviceChoice(choice.Listed) { IsChecked = tickedIds.Contains(choice.Id) })
            .ToList();
        Picks.Set(Checklist);
        foreach (var choice in Checklist)
        {
            choice.PropertyChanged += OnChoiceChanged;
        }

        OnChoiceChanged(null, new PropertyChangedEventArgs(nameof(DeviceChoice.IsChecked)));
    }

    private void OnChoiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is DeviceChoice choice && e.PropertyName == nameof(DeviceChoice.IsChecked))
        {
            if (choice.IsChecked)
            {
                tickedIds.Add(choice.Id);
            }
            else
            {
                tickedIds.Remove(choice.Id);
            }
        }

        StartCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasTicked));
    }

    [RelayCommand]
    private void UseTip()
    {
        if (suggestion is not null)
        {
            SelectedSource = suggestion;
            MakeWindowsOutput = true;
        }
    }

    private bool CanStart() => SelectedSource is not null && Checklist.Any(choice => choice.IsChecked);

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start() => engine.CompleteFirstRun(
        SelectedSource!.Id,
        Checklist.Where(choice => choice.IsChecked).Select(choice => choice.Id).ToList(),
        MakeWindowsOutput && ShowMakeWindowsOutput);
}
