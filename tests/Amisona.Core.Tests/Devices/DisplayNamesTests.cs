using Amisona.Core.Devices;

namespace Amisona.Core.Tests.Devices;

public class DisplayNamesTests
{
    [Fact]
    public void Short_names_are_used_when_no_other_device_has_them()
    {
        var names = DisplayNames.Build(
        [
            new DeviceInfo("a", "Headphones (Headphones A)", EndpointState.Active),
            new DeviceInfo("c", "Speakers (Speaker C)", EndpointState.Unplugged),
        ]);

        Assert.Equal("Headphones A", names["a"]);
        Assert.Equal("Speaker C", names["c"]);
    }

    [Fact]
    public void Two_devices_with_the_same_short_name_show_their_whole_names()
    {
        var names = DisplayNames.Build(
        [
            new DeviceInfo("h", "Headphones (USB Audio)", EndpointState.Active),
            new DeviceInfo("s", "Speakers (USB Audio)", EndpointState.Active),
        ]);

        Assert.Equal("Headphones (USB Audio)", names["h"]);
        Assert.Equal("Speakers (USB Audio)", names["s"]);
    }

    [Fact]
    public void Two_endpoints_of_one_device_share_its_short_name()
    {
        var names = DisplayNames.Build(
        [
            new DeviceInfo("b-classic", "Headphones (Earbuds B)", EndpointState.Unplugged),
            new DeviceInfo("b-le", "Headphones (2- Earbuds B)", EndpointState.Active),
        ]);

        Assert.Equal("Earbuds B", names["b-classic"]);
        Assert.Equal("Earbuds B", names["b-le"]);
    }

    [Fact]
    public void A_hands_free_endpoint_and_the_headphones_of_one_headset_show_their_whole_names()
    {
        // Intended: the hands-free endpoint plays in call quality, so the window must tell the two apart.
        var names = DisplayNames.Build(
        [
            new DeviceInfo("h", "Headphones (Earbuds B)", EndpointState.Active),
            new DeviceInfo("hf", "Headset (Earbuds B)", EndpointState.Active),
        ]);

        Assert.Equal("Headphones (Earbuds B)", names["h"]);
        Assert.Equal("Headset (Earbuds B)", names["hf"]);

        // The same on a Windows whose word for headphones isn't English but whose word for a headset is.
        var german = DisplayNames.Build(
        [
            new DeviceInfo("h", "Kopfhörer (Earbuds B)", EndpointState.Active),
            new DeviceInfo("hf", "Headset (Earbuds B)", EndpointState.Active),
        ]);
        Assert.Equal("Headset (Earbuds B)", german["hf"]);
    }
}
