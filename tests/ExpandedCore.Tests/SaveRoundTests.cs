using ExpandedCore;
using Xunit;

public sealed class SaveRoundTests
{
    private static SaveRound Three()
    {
        var round = new SaveRound(1, 0f);
        round.Add("host", "host", 0f, SaveState.Saved);
        round.Add("guest 1", "Anna", 0f);
        round.Add("guest 2", "Ben", 0f);
        return round;
    }

    [Fact]
    public void Everybody_saves()
    {
        var round = Three();
        Assert.Equal("1/3 saved. Waiting for Anna, Ben", round.Text());
        Assert.True(round.Hear("guest 1", SaveState.Saved, "", 1f));
        Assert.False(round.Hear("guest 1", SaveState.Failed, "late", 1f));
        Assert.False(round.Done);
        round.Hear("guest 2", SaveState.Waiting, "is down", 1f);
        Assert.Equal("2/3 saved. Waiting for Ben (is down)", round.Text());
        round.Hear("guest 2", SaveState.Saved, "", 9f);
        Assert.True(round.Done);
        Assert.Equal("3/3 saved", round.Text());
    }

    [Fact]
    public void Whoever_fails_is_asked_once_more_and_then_named()
    {
        var round = Three();
        round.Hear("guest 1", SaveState.Saved, "", 1f);
        round.Hear("guest 2", SaveState.Failed, "is in a cutscene", 1f);
        Assert.False(round.Done);
        Assert.Empty(round.Update(2f));
        Assert.Equal(new[] { "guest 2" }, round.Update(1f + SaveRound.AskAgainAfter));
        Assert.Empty(round.Update(1f + SaveRound.AskAgainAfter));
        round.Hear("guest 2", SaveState.Failed, "is in a cutscene", 20f);
        Assert.True(round.Done);
        Assert.Empty(round.Update(100f));
        Assert.Equal("2/3 saved. NOT saved: Ben (is in a cutscene)", round.Text());
    }

    [Fact]
    public void Silence_ends_too()
    {
        var round = Three();
        round.Hear("guest 1", SaveState.Saved, "", 1f);
        var asked = 0;
        for (var now = 0f; now < 400f; now++)
            asked += round.Update(now).Count;
        Assert.Equal(1, asked);
        Assert.True(round.Done);
        Assert.Contains("Ben (no answer)", round.Text());
        // An answer that comes after all still counts.
        Assert.True(round.Hear("guest 2", SaveState.Saved, "", 400f));
        Assert.Equal("3/3 saved", round.Text());
    }

    [Fact]
    public void Leaving_does_not_hold_up_the_others()
    {
        var round = Three();
        round.Left("guest 2", 1f);
        round.Hear("guest 1", SaveState.Saved, "", 2f);
        round.Left("guest 1", 3f);
        Assert.True(round.Done);
        Assert.Empty(round.Update(300f));
        Assert.Equal("2/3 saved. NOT saved: Ben (left the game)", round.Text());
    }

    [Fact]
    public void Waiting_is_told_once()
    {
        var round = Three();
        Assert.False(round.TellWaiting(1f));
        Assert.True(round.TellWaiting(SaveRound.TellAfter));
        Assert.False(round.TellWaiting(SaveRound.TellAfter + 1f));
    }

    [Fact]
    public void Names_of_others_are_cleaned()
    {
        Assert.Equal("bAnna/b", SaveRound.CleanName("<b>Anna</b>\n"));
        Assert.Equal("a player", SaveRound.CleanName(" \t"));
        Assert.Equal(SaveRound.LongestName, SaveRound.CleanName(new string('x', 500)).Length);
        Assert.DoesNotContain("Anna", Named().Describe());

        static SaveRound Named()
        {
            var round = Three();
            round.Hear("guest 1", SaveState.Failed, "is down", 1f);
            return round;
        }
    }

    [Fact]
    public void Messages_survive_the_way()
    {
        Assert.Equal(7, SaveTalk.Asked(SaveTalk.Go(7)));
        Assert.Null(SaveTalk.Asked(SaveTalk.Wish));
        Assert.Equal((7, SaveState.Waiting, "a/b"), SaveTalk.Answered(SaveTalk.Answer(7, SaveState.Waiting, "a|b")));
        Assert.Null(SaveTalk.Answered("answer|7|99|x"));
        Assert.Null(SaveTalk.Answered("answer|x|1|x"));
        Assert.Equal("Anna", SaveTalk.Named(SaveTalk.Name("Anna")));
        Assert.Null(SaveTalk.Named("wish"));
    }

    [Fact]
    public void Each_world_keeps_its_slot()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var slots = new SharedSlots(file);
            Assert.Equal(0, slots.Of("world-a"));
            slots.Set("world-a", 12);
            slots.Set("world-b", 34);
            slots.Set("world-a", 56);
            File.AppendAllText(file, "broken line here\nworld-c -4\n");
            var again = new SharedSlots(file);
            Assert.Equal((56, 34, 0, 0), (again.Of("world-a"), again.Of("world-b"), again.Of("world-c"), again.Of(null)));
            Assert.Throws<ArgumentException>(() => again.Set("two words", 1));
        }
        finally
        {
            File.Delete(file);
        }

        Assert.Equal("Base (shared)", SharedSlots.NameFor("Base"));
        Assert.Equal("Base (shared)", SharedSlots.NameFor(SharedSlots.NameFor("Base")));
    }
}
