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

public class BodiesTests
{
    [Fact]
    public void EverybodyHasAHeadOfHisOwn()
    {
        var heads = Looks.All.Select(Looks.Number).Where(n => n != null).Select(n => Bodies.Head(n.Value)).ToList();
        Assert.Equal(8, Bodies.Count);
        Assert.Equal(8, heads.Distinct().Count());
        Assert.All(heads, h => Assert.Matches("^[0-9a-f]{32}$", h));
        Assert.Equal(1.8f, Bodies.Light(Looks.Number("Black 3").Value));
        Assert.Equal(1, Bodies.Light(Looks.Number("Asian").Value));
        Assert.Null(Bodies.Head(8));
        Assert.Null(Bodies.Head(-1));
    }

    [Fact]
    public void ABoneHangsOnTheNearestOneAboveIt()
    {
        var there = new[] { "Hips/Spine", "Hips/Spine/Neck/Head", "Hips/Spine/Ne" };
        Assert.Equal("Hips/Spine/Neck/Head", Bodies.Above("Hips/Spine/Neck/Head/Jaw/Lip", there));
        Assert.Equal("Hips/Spine", Bodies.Above("Hips/Spine/Neck", there));
        Assert.Null(Bodies.Above("Hips/Spine", there));
        Assert.Null(Bodies.Above("Hips", there));
        Assert.Equal("Head", Bodies.Name("Hips/Spine/Neck/Head"));
        Assert.Equal("Hips", Bodies.Name("Hips"));
    }

    [Fact]
    public void AnEyeFindsItsLid()
    {
        Assert.Equal("Head/LeftEyelidUp1_", Bodies.Lid("Head/LeftEye_Asian"));
        Assert.Equal("Head/RightEyelidUp1_", Bodies.Lid("Head/RightEye_FatBlack"));
        Assert.Null(Bodies.Lid("Head/RightEyelidUp1_FatBlack"));
        Assert.Null(Bodies.Lid("Head/Jaw1"));
    }
}
