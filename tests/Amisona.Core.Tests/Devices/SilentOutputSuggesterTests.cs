using Amisona.Core.Devices;

namespace Amisona.Core.Tests.Devices;

public class SilentOutputSuggesterTests
{
    [Fact]
    public void Suggests_an_active_digital_output()
    {
        var suggestion = SilentOutputSuggester.Suggest([
            new DeviceInfo("h", "Headphones (Headphones A)", EndpointState.Active, EndpointFormFactor.Headphones),
            new DeviceInfo("d", "Digital Output (USB Audio)", EndpointState.Active, EndpointFormFactor.Spdif),
        ]);

        Assert.Equal("d", suggestion?.Id);
    }

    [Fact]
    public void Prefers_a_virtual_cable_over_a_digital_output()
    {
        var suggestion = SilentOutputSuggester.Suggest([
            new DeviceInfo("d", "Digital Output (USB Audio)", EndpointState.Active, EndpointFormFactor.Spdif),
            new DeviceInfo("v", "CABLE Input (VB-Audio Virtual Cable)", EndpointState.Active, EndpointFormFactor.Speakers),
        ]);

        Assert.Equal("v", suggestion?.Id);
    }

    [Fact]
    public void Ignores_unplugged_candidates()
    {
        var suggestion = SilentOutputSuggester.Suggest([
            new DeviceInfo("d", "Digital Output (USB Audio)", EndpointState.Unplugged, EndpointFormFactor.Spdif),
        ]);

        Assert.Null(suggestion);
    }

    [Fact]
    public void Suggests_nothing_without_a_candidate()
    {
        Assert.Null(SilentOutputSuggester.Suggest([
            new DeviceInfo("h", "Headphones (Headphones A)", EndpointState.Active, EndpointFormFactor.Headphones),
        ]));
    }
}
