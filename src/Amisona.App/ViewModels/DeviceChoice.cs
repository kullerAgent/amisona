using CommunityToolkit.Mvvm.ComponentModel;
using Amisona.Core.Devices;
using Amisona.Core.Hosting;

namespace Amisona.App.ViewModels;

/// <summary>A playback device in a list: the source dropdown, the Add output menu, the first-run checklist, a picker.</summary>
public sealed partial class DeviceChoice(ListedDevice listed) : ObservableObject
{
    public ListedDevice Listed => listed;

    public string Id => listed.Device.Id;

    public string Name => listed.DisplayName;

    /// <summary>The Windows name, which tells same-named devices apart ("Headphones (2- Twin)").</summary>
    public string FullName => listed.Device.Name;

    /// <summary>Inactive devices are shown greyed with "Not connected"; they can still be picked and will wait.</summary>
    public bool IsActive => listed.Device.IsActive;

    /// <summary>Why a folded device is folded, or the connection of a shown one: "Not connected", "Virtual", "USB".</summary>
    public string Detail => IsActive ? Texts.Connection(listed.Device.Connection) ?? "" : "Not connected";

    /// <summary>
    /// Addendum 2.3: a device that isn't connected, a virtual one or a Bluetooth hands-free endpoint is rarely what a
    /// listener wants, so lists fold it away under "N more devices" or put it under a group header.
    /// </summary>
    public bool IsFolded => !IsActive || listed.Device.Connection is ConnectionKind.Virtual or ConnectionKind.HandsFree;

    /// <summary>The group a Sound from list shows it in: none for a connected real device.</summary>
    public string Group => IsFolded ? Texts.FoldedGroup : "";

    /// <summary>Ticked in the first-run checklist.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    /// <summary>What a closed dropdown and a screen reader show, and what typing in the dropdown searches.</summary>
    public override string ToString() => Name;

    /// <summary>A device Windows doesn't list (removed, or not reported yet), shown greyed so the dropdown isn't blank.</summary>
    internal static DeviceChoice Unlisted(string id, string name) =>
        new(new ListedDevice(new DeviceInfo(id, name, EndpointState.Unplugged), name));

    /// <summary>Connected real devices first, then the folded ones, each in the order given.</summary>
    internal static List<DeviceChoice> ShownFirst(IEnumerable<DeviceChoice> choices) =>
        choices.OrderBy(choice => choice.IsFolded).ToList();

    /// <summary>A string that changes whenever a list of devices would look different.</summary>
    internal static string Signature(IEnumerable<ListedDevice> devices) =>
        string.Join("\n", devices.Select(d => $"{d.Device.Id}|{d.DisplayName}|{d.Device.IsActive}|{d.Device.Connection}"));
}
