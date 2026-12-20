namespace Amisona.Core.Tests;

/// <summary>The old version already uses these names on people's PCs, so a change here would break updating.</summary>
public class OldNameTests
{
    [Fact]
    public void The_old_names_are_the_ones_the_old_version_uses()
    {
        Assert.Equal("doubleSound", OldName.Display);
        Assert.Equal(@"Local\doubleSound-7f3c1e52", OldName.Instance);
        Assert.Equal("doubleSound", OldName.RunValue);
        Assert.Equal("doubleSound", OldName.DataFolder);
    }
}
