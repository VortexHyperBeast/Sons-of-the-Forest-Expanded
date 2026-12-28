using ExpandedCore;
using Xunit;

public class PartListTests
{
    [Fact]
    public void Nothing_is_off_without_lines() => Assert.False(new PartList(Array.Empty<string>()).IsOff("carts"));

    [Fact]
    public void Named_ones_are_off()
    {
        var list = new PartList(new[] { "# a note", " Carts ", "", "river logs" });
        Assert.True(list.IsOff("carts"));
        Assert.True(list.IsOff("river logs"));
        Assert.False(list.IsOff("bears"));
    }

    [Fact]
    public void All_but_some()
    {
        var list = new PartList(new[] { "all but guns, torch", "torch" });
        Assert.False(list.IsOff("guns"));
        Assert.True(list.IsOff("torch"));
        Assert.True(list.IsOff("bears"));
    }
}
