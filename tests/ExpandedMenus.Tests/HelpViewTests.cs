using ExpandedMenus;
using Xunit;

public class HelpViewTests
{
    private static readonly string[][] Page =
    {
        new[] { "group", "Keys" }, new[] { "button", "Help", "F10", "" }, new[] { "button", "Map", "N", "Hold" },
        new[] { "group", "Team" }, new[] { "entry", "Pings", "Look" }, new[] { "button", "Show", "O", "RB" }, new[] { "entry", "Panel", "Top left" },
    };

    [Fact]
    public void Buttons_belong_to_the_feature_above_them()
    {
        var view = HelpView.Read(Page);
        Assert.Equal(new[] { "Keys", "Team" }, view.Groups.Select(g => g.Name));
        Assert.Null(Assert.Single(view.Groups[0].Entries).Title);
        Assert.Equal(2, view.Groups[0].Entries[0].Buttons.Count);
        Assert.Equal("RB", Assert.Single(view.Groups[1].Entries[0].Buttons).Pad);
        Assert.Empty(view.Groups[1].Entries[1].Buttons);
    }

    [Fact]
    public void Groups_go_round()
    {
        var view = HelpView.Read(Page);
        Assert.Equal(1, view.Step(0, -1));
        Assert.Equal(0, view.Step(1, 1));
        Assert.Equal(0, new HelpView().Step(0, 1));
    }

    [Fact]
    public void Scrolling_stays_inside_and_comes_to_rest()
    {
        var scroll = new Scrolling();
        scroll.Fit(1000f, 400f);
        scroll.By(5000f);
        Assert.Equal(600f, scroll.Goal);
        for (var i = 0; i < 200 && scroll.Move(1f / 60f); i++) { }
        Assert.Equal(600f, scroll.At);
        scroll.Fit(300f, 400f);
        Assert.Equal(0f, scroll.At);
        scroll.By(100f);
        Assert.False(scroll.Move(1f / 60f));
    }
}
