using Amisona.Core.Devices;

namespace Amisona.Core.Tests.Devices;

public class DeviceMatcherTests
{
    private static DeviceInfo Device(string id, string name, EndpointState state = EndpointState.Active) => new(id, name, state);

    private static readonly SavedDevice Saved = new("id-classic", "Headphones (My Earbuds)");

    [Fact]
    public void Prefers_the_saved_id_when_it_is_active()
    {
        var result = DeviceMatcher.Match(Saved, [Device("id-classic", "Headphones (My Earbuds)"), Device("id-other", "Headphones (My Earbuds)")]);

        Assert.Equal(MatchKind.ActiveById, result.Kind);
        Assert.Equal("id-classic", result.Device!.Id);
    }

    [Fact]
    public void Falls_back_to_an_active_device_with_the_same_name_ignoring_the_counter()
    {
        var result = DeviceMatcher.Match(Saved, [
            Device("id-classic", "Headphones (My Earbuds)", EndpointState.Unplugged),
            Device("id-le", "Headphones (2- My Earbuds)"),
        ]);

        Assert.Equal(MatchKind.ActiveByName, result.Kind);
        Assert.Equal("id-le", result.Device!.Id);
        Assert.True(result.IsActive);
    }

    [Fact]
    public void Follows_the_earbuds_through_repeated_connection_type_switches()
    {
        var saved = Saved;
        string[] activeSequence = ["id-le", "id-classic", "id-le", "id-classic"];
        foreach (var activeId in activeSequence)
        {
            var devices = new[]
            {
                Device("id-classic", "Headphones (My Earbuds)", activeId == "id-classic" ? EndpointState.Active : EndpointState.Unplugged),
                Device("id-le", "Headphones (2- My Earbuds)", activeId == "id-le" ? EndpointState.Active : EndpointState.Unplugged),
            };

            var result = DeviceMatcher.Match(saved, devices);

            Assert.True(result.IsActive);
            Assert.Equal(activeId, result.Device!.Id);
            saved = saved with { Id = result.Device.Id };
        }
    }

    [Fact]
    public void Several_active_name_matches_are_ambiguous()
    {
        var result = DeviceMatcher.Match(new SavedDevice("gone", "Headphones (My Earbuds)"), [
            Device("a", "Headphones (My Earbuds)"),
            Device("b", "Headphones (2- My Earbuds)"),
        ]);

        Assert.Equal(MatchKind.Ambiguous, result.Kind);
        Assert.Null(result.Device);
        Assert.Equal(2, result.Candidates.Count);
    }

    [Fact]
    public void Stays_bound_to_the_saved_id_while_nothing_matching_is_active()
    {
        var result = DeviceMatcher.Match(Saved, [Device("id-classic", "Headphones (My Earbuds)", EndpointState.Unplugged)]);

        Assert.Equal(MatchKind.InactiveById, result.Kind);
        Assert.False(result.IsActive);
    }

    [Fact]
    public void Falls_back_to_an_unplugged_device_with_the_same_name()
    {
        var result = DeviceMatcher.Match(new SavedDevice("gone", "Headphones (My Earbuds)"), [
            Device("other", "Headphones (2- My Earbuds)", EndpointState.Unplugged),
        ]);

        Assert.Equal(MatchKind.InactiveByName, result.Kind);
        Assert.Equal("other", result.Device!.Id);
    }

    [Fact]
    public void A_name_match_skips_endpoints_claimed_by_other_outputs()
    {
        // Two identical speakers: "y" belongs to another saved entry, so "x" must not take it by name.
        var devices = new[]
        {
            Device("x", "Speakers (Speaker C)", EndpointState.Unplugged),
            Device("y", "Speakers (Speaker C)"),
        };
        var saved = new SavedDevice("x", "Speakers (Speaker C)");

        Assert.Equal(MatchKind.ActiveByName, DeviceMatcher.Match(saved, devices).Kind);

        var result = DeviceMatcher.Match(saved, devices, new HashSet<string> { "y" });

        Assert.Equal(MatchKind.InactiveById, result.Kind);
        Assert.Equal("x", result.Device!.Id);

        // The unplugged-by-name step skips claimed endpoints too.
        var unpluggedOnly = DeviceMatcher.Match(
            new SavedDevice("gone", "Speakers (Speaker C)"),
            [Device("y", "Speakers (Speaker C)", EndpointState.Unplugged)],
            new HashSet<string> { "y" });
        Assert.Equal(MatchKind.NotFound, unpluggedOnly.Kind);

        // A saved device's own ID always wins, claimed or not.
        var byOwnId = DeviceMatcher.Match(new SavedDevice("y", "Speakers (Speaker C)"), devices, new HashSet<string> { "y" });
        Assert.Equal(MatchKind.ActiveById, byOwnId.Kind);
        Assert.Equal("y", byOwnId.Device!.Id);
    }

    [Fact]
    public void A_shared_name_offers_name_matches_as_candidates_instead_of_taking_one()
    {
        var devices = new[]
        {
            Device("id-classic", "Headphones (My Earbuds)", EndpointState.Unplugged),
            Device("id-le", "Headphones (2- My Earbuds)"),
        };

        var result = DeviceMatcher.Match(Saved, devices, nameIsShared: true);

        Assert.Equal(MatchKind.Ambiguous, result.Kind);
        Assert.Null(result.Device);
        Assert.Equal("id-le", Assert.Single(result.Candidates).Id);
        Assert.False(result.IsActive);
    }

    [Fact]
    public void A_shared_name_still_matches_the_saved_id()
    {
        var active = DeviceMatcher.Match(
            Saved,
            [Device("id-classic", "Headphones (My Earbuds)"), Device("id-le", "Headphones (2- My Earbuds)")],
            nameIsShared: true);
        Assert.Equal(MatchKind.ActiveById, active.Kind);
        Assert.Equal("id-classic", active.Device!.Id);

        var inactive = DeviceMatcher.Match(Saved, [Device("id-classic", "Headphones (My Earbuds)", EndpointState.Unplugged)], nameIsShared: true);
        Assert.Equal(MatchKind.InactiveById, inactive.Kind);
        Assert.Equal("id-classic", inactive.Device!.Id);
    }

    [Fact]
    public void A_shared_name_offers_only_unclaimed_candidates_and_never_binds_an_unplugged_one()
    {
        var devices = new[]
        {
            Device("mine", "Headphones (My Earbuds)", EndpointState.Unplugged),
            Device("theirs", "Headphones (2- My Earbuds)"),
        };

        var claimed = DeviceMatcher.Match(Saved, devices, new HashSet<string> { "theirs" }, nameIsShared: true);
        Assert.Equal(MatchKind.NotFound, claimed.Kind);
        Assert.Empty(claimed.Candidates);

        var unplugged = DeviceMatcher.Match(Saved, [Device("mine", "Headphones (My Earbuds)", EndpointState.Unplugged)], nameIsShared: true);
        Assert.Equal(MatchKind.NotFound, unplugged.Kind);
        Assert.Null(unplugged.Device);
    }

    [Fact]
    public void Reports_not_found()
    {
        var result = DeviceMatcher.Match(Saved, [Device("x", "Speakers (Headphones A)")]);

        Assert.Equal(MatchKind.NotFound, result.Kind);
        Assert.Null(result.Device);
    }
}
