using Amisona.Core.Devices;

namespace Amisona.Core.Tests.Devices;

public class FriendlyNameTests
{
    [Theory]
    [InlineData("Headphones (2- My Earbuds)", "Headphones (My Earbuds)")]
    [InlineData("Speakers (12- USB Audio)", "Speakers (USB Audio)")]
    [InlineData("Headphones (My Earbuds)", "Headphones (My Earbuds)")]
    [InlineData("Headphones (2-Way Radio)", "Headphones (2-Way Radio)")]
    [InlineData("  Headphones (2- My Earbuds)  ", "Headphones (My Earbuds)")]
    [InlineData("Line (Mixer (3- Channel))", "Line (Mixer (3- Channel))")]
    [InlineData("Speakers", "Speakers")]
    [InlineData("Headphones (٢- My Earbuds)", "Headphones (٢- My Earbuds)")]
    public void Normalize_removes_only_the_counter_after_the_first_parenthesis(string input, string expected)
    {
        Assert.Equal(expected, FriendlyName.Normalize(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_returns_empty_for_missing_names(string? input)
    {
        Assert.Equal("", FriendlyName.Normalize(input));
    }

    [Fact]
    public void AreSame_ignores_the_counter_and_case()
    {
        Assert.True(FriendlyName.AreSame("Headphones (2- My Earbuds)", "headphones (my earbuds)"));
    }

    [Fact]
    public void AreSame_is_false_for_different_devices()
    {
        Assert.False(FriendlyName.AreSame("Headphones (My Earbuds)", "Headphones (Headphones A)"));
    }

    [Theory]
    [InlineData("Headphones (2- My Earbuds)", "Headphones (3- My Earbuds)")]
    [InlineData("Écouteurs (My Earbuds)", "écouteurs (my earbuds)")]
    public void AreSame_matches_different_counters_and_non_ascii_case(string a, string b)
    {
        Assert.True(FriendlyName.AreSame(a, b));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "   ")]
    [InlineData("Headphones (My Earbuds)", null)]
    [InlineData(null, "Headphones (My Earbuds)")]
    public void AreSame_never_matches_a_missing_name(string? a, string? b)
    {
        Assert.False(FriendlyName.AreSame(a, b));
    }

    [Theory]
    [InlineData("Headphones (My Earbuds)", "My Earbuds")]
    [InlineData("Headphones (2- My Earbuds)", "My Earbuds")]
    [InlineData("Speakers (Speaker C)", "Speaker C")]
    [InlineData("Digital Output (USB Audio)", "Digital Output (USB Audio)")]
    [InlineData("Headphones", "Headphones")]
    [InlineData("Headphones ()", "Headphones ()")]
    [InlineData(null, "")]
    public void Short_drops_only_the_generic_kind(string? name, string expected)
    {
        Assert.Equal(expected, FriendlyName.Short(name));
    }
}
