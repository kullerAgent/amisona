using Amisona.App.Startup;

namespace Amisona.App.Tests.Startup;

public class StartupOptionsTests
{
    [Fact]
    public void No_arguments_shows_the_window()
    {
        Assert.False(StartupOptions.Parse([]).Minimized);
    }

    [Theory]
    [InlineData("--minimized")]
    [InlineData("--MINIMIZED")]
    public void The_minimized_switch_starts_in_the_tray(string argument)
    {
        Assert.True(StartupOptions.Parse([argument]).Minimized);
    }

    [Fact]
    public void Unknown_arguments_are_ignored()
    {
        Assert.False(StartupOptions.Parse(["--something-else"]).Minimized);
    }
}
