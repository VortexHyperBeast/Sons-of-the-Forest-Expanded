using ExpandedMenus;
using Xunit;

public class LooksTests
{
    [Fact]
    public void EveryChoiceIsItsOwnCharacter()
    {
        Assert.Equal(9, Looks.All.Length);
        Assert.Equal(Looks.Any, Looks.All[0]);
        Assert.Equal(Enumerable.Range(0, 8), Looks.All.Skip(1).Select(n => Looks.Number(n)!.Value).OrderBy(n => n));
    }

    [Theory]
    [InlineData("Asian", 3)]
    [InlineData(" white 2 ", 5)]
    [InlineData("As in the game", null)]
    [InlineData("something else", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NamesAreRead(string name, int? number)
    {
        Assert.Equal(number, Looks.Number(name));
        Assert.Contains(Looks.Clean(name), Looks.All);
    }

    [Fact]
    public void NamesAndNumbersFit() => Assert.All(Enumerable.Range(0, 8), n => Assert.Equal(n, Looks.Number(Looks.Name(n))));
}
