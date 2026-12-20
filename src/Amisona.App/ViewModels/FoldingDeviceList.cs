using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Amisona.App.ViewModels;

/// <summary>
/// A device list split as addendum 2.3 says: connected real devices shown, the rest folded away under "N more
/// devices" until opened. The Add output menu and the first run's step 2 use it. Opening survives new lists.
/// </summary>
public sealed partial class FoldingDeviceList : ObservableObject
{
    [ObservableProperty]
    public partial IReadOnlyList<DeviceChoice> Shown { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolded), nameof(MoreText))]
    public partial IReadOnlyList<DeviceChoice> Folded { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    public bool HasFolded => Folded.Count > 0;

    /// <summary>"N more devices", with ", K ticked" when a folded device is ticked, so a tick never hides.</summary>
    public string MoreText => Texts.MoreDevices(Folded.Count, Folded.Count(choice => choice.IsChecked));

    public void Set(IReadOnlyList<DeviceChoice> choices)
    {
        foreach (var old in Folded)
            old.PropertyChanged -= OnFoldedChoiceChanged;
        Shown = choices.Where(choice => !choice.IsFolded).ToList();
        Folded = choices.Where(choice => choice.IsFolded).ToList();
        foreach (var choice in Folded)
            choice.PropertyChanged += OnFoldedChoiceChanged;
    }

    private void OnFoldedChoiceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(DeviceChoice.IsChecked))
            OnPropertyChanged(nameof(MoreText));
    }

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;
}
