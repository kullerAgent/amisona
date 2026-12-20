using Amisona.Core.Devices;

namespace Amisona.Core.Tests.Devices;

public class DeviceEventsTests
{
    [Theory]
    [InlineData(EndpointState.Unplugged, EndpointState.Active, ActivityChange.BecameActive)]
    [InlineData(null, EndpointState.Active, ActivityChange.BecameActive)]
    [InlineData(EndpointState.Active, EndpointState.Unplugged, ActivityChange.BecameInactive)]
    [InlineData(EndpointState.Active, null, ActivityChange.BecameInactive)]
    [InlineData(EndpointState.Unplugged, EndpointState.NotPresent, ActivityChange.None)]
    [InlineData(EndpointState.NotPresent, EndpointState.Unplugged, ActivityChange.None)]
    [InlineData(EndpointState.Active, EndpointState.Active, ActivityChange.None)]
    [InlineData(EndpointState.Active, EndpointState.NotPresent, ActivityChange.BecameInactive)]
    [InlineData(EndpointState.Active, EndpointState.Disabled, ActivityChange.BecameInactive)]
    [InlineData(EndpointState.Disabled, EndpointState.Active, ActivityChange.BecameActive)]
    [InlineData(null, null, ActivityChange.None)]
    [InlineData(null, EndpointState.Unplugged, ActivityChange.None)]
    public void Only_moves_into_or_out_of_Active_count(EndpointState? before, EndpointState? after, ActivityChange expected)
    {
        Assert.Equal(expected, DeviceEvents.Classify(before, after));
    }

    [Theory]
    [InlineData("{0.0.0.00000000}.{guid}", true)]
    [InlineData("{0.0.1.00000000}.{guid}", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Recognises_playback_endpoint_ids(string? id, bool expected)
    {
        Assert.Equal(expected, DeviceEvents.IsPlayback(id));
    }
}
