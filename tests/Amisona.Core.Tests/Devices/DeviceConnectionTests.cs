using Amisona.Core.Devices;

namespace Amisona.Core.Tests.Devices;

public class DeviceConnectionTests
{
    [Theory]
    [InlineData("BTHENUM", EndpointFormFactor.Headphones, ConnectionKind.Bluetooth)]
    [InlineData("BTHLEDEVICE", EndpointFormFactor.Headphones, ConnectionKind.Bluetooth)]
    [InlineData("USB", EndpointFormFactor.Spdif, ConnectionKind.Usb)]
    [InlineData("HDAUDIO", EndpointFormFactor.DisplayAudio, ConnectionKind.Hdmi)]
    [InlineData("HDAUDIO", EndpointFormFactor.Speakers, ConnectionKind.Unknown)]
    [InlineData("ROOT", EndpointFormFactor.Speakers, ConnectionKind.Virtual)]
    [InlineData("Root", EndpointFormFactor.Speakers, ConnectionKind.Virtual)]
    [InlineData("BTHHFENUM", EndpointFormFactor.Headset, ConnectionKind.HandsFree)]
    [InlineData(null, EndpointFormFactor.Unknown, ConnectionKind.Unknown)]
    public void Classifies_by_enumerator_and_form_factor(string? enumerator, EndpointFormFactor formFactor, ConnectionKind expected)
    {
        Assert.Equal(expected, DeviceConnection.Classify(enumerator, formFactor));
    }
}
