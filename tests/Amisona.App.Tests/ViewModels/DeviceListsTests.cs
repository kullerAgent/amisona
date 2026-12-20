using Amisona.App.ViewModels;
using Amisona.Core.Devices;

namespace Amisona.App.Tests.ViewModels;

/// <summary>Addendum 2.3: connected real devices first; the rest fold away or sit under a group header.</summary>
public class DeviceListsTests
{
    private static DeviceChoice Choice(string id, bool active = true, ConnectionKind connection = ConnectionKind.Unknown) =>
        new(Snap.Device(id, id, active, connection: connection));

    [Fact]
    public void Devices_that_are_not_connected_virtual_or_hands_free_fold_away_and_say_why()
    {
        var off = Choice("off", active: false);
        var mixer = Choice("mixer", connection: ConnectionKind.Virtual);
        var call = Choice("call", connection: ConnectionKind.HandsFree);
        var buds = Choice("buds", connection: ConnectionKind.Bluetooth);

        Assert.True(off.IsFolded);
        Assert.True(mixer.IsFolded);
        Assert.True(call.IsFolded);
        Assert.False(buds.IsFolded);
        Assert.Equal(new[] { "Not connected", "Virtual", "Hands-free", "Bluetooth" }, new[] { off, mixer, call, buds }.Select(choice => choice.Detail));
        Assert.Equal("Not connected, virtual or hands-free", off.Group);
        Assert.Equal("", buds.Group);
    }

    [Fact]
    public void Connected_real_devices_come_first_in_their_own_order()
    {
        var ordered = DeviceChoice.ShownFirst([Choice("a", active: false), Choice("b"), Choice("c", connection: ConnectionKind.Virtual), Choice("d")]);

        Assert.Equal(new[] { "b", "d", "a", "c" }, ordered.Select(choice => choice.Id));
    }

    [Fact]
    public void A_folding_list_splits_its_devices_and_counts_the_folded_ones()
    {
        var list = new FoldingDeviceList();

        list.Set([Choice("b"), Choice("off", active: false), Choice("mixer", connection: ConnectionKind.Virtual)]);

        Assert.Equal(new[] { "b" }, list.Shown.Select(choice => choice.Id));
        Assert.Equal(new[] { "off", "mixer" }, list.Folded.Select(choice => choice.Id));
        Assert.True(list.HasFolded);
        Assert.Equal("2 more devices", list.MoreText);
        Assert.False(list.IsOpen);

        list.ToggleCommand.Execute(null);
        Assert.True(list.IsOpen);

        list.Set([Choice("b")]);
        Assert.False(list.HasFolded);
        Assert.Equal("1 more device", Texts.MoreDevices(1));
    }

    [Fact]
    public void Opening_survives_new_lists()
    {
        var list = new FoldingDeviceList();
        list.Set([Choice("b"), Choice("off", active: false)]);
        list.ToggleCommand.Execute(null);

        list.Set([Choice("b"), Choice("mixer", connection: ConnectionKind.Virtual)]);
        Assert.True(list.IsOpen);

        list.Set([Choice("b")]);
        Assert.True(list.IsOpen);

        list.Set([Choice("b"), Choice("off", active: false)]);
        Assert.True(list.IsOpen);
    }

    [Fact]
    public void The_more_text_counts_ticked_folded_devices_as_they_change()
    {
        var list = new FoldingDeviceList();
        var off = Choice("off", active: false);
        var mixer = Choice("mixer", connection: ConnectionKind.Virtual);
        var changed = new List<string?>();
        list.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        list.Set([Choice("b"), off, mixer]);

        off.IsChecked = true;
        Assert.Equal("2 more devices, 1 ticked", list.MoreText);
        Assert.Contains(nameof(FoldingDeviceList.MoreText), changed);

        off.IsChecked = false;
        Assert.Equal("2 more devices", list.MoreText);

        // A choice that left the list no longer changes the text.
        mixer.IsChecked = true;
        list.Set([Choice("b"), off]);
        changed.Clear();
        mixer.IsChecked = false;
        Assert.DoesNotContain(nameof(FoldingDeviceList.MoreText), changed);
        Assert.Equal("1 more device", list.MoreText);
    }
}
