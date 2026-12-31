using ExpandedCore;
using Xunit;

public class NewsReaderTests
{
    [Fact]
    public void A_guest_sees_the_first_news_when_there_was_none_before()
    {
        var reader = new NewsReader();
        Assert.Null(reader.Next(null, true));
        Assert.Equal("Virginia is down", reader.Next("1|Virginia is down", true));
        Assert.Null(reader.Next("1|Virginia is down", true));
    }

    [Fact]
    public void A_guest_does_not_see_what_happened_before()
    {
        var reader = new NewsReader();
        Assert.Null(reader.Next("4|old", true));
        Assert.Null(reader.Next("4|old", true));
        Assert.Equal("old", reader.Next("5|old", true));
    }

    [Fact]
    public void The_host_sees_everything()
    {
        var reader = new NewsReader();
        Assert.Equal("a|b", reader.Next("1|a|b", false));
        Assert.Null(reader.Next("2|", false));
        Assert.Null(reader.Next("broken", false));
    }

    [Fact]
    public void After_a_reset_it_begins_anew()
    {
        var reader = new NewsReader();
        reader.Next("1|a", true);
        reader.Reset();
        Assert.Null(reader.Next("7|b", true));
        Assert.Equal("c", reader.Next("8|c", true));
    }
}
