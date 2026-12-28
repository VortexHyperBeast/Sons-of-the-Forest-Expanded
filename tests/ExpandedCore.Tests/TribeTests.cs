using ExpandedCore;
using Xunit;

public sealed class TribeTests
{
    private static readonly (float, float)[] Villages = Enumerable.Range(0, 59).Select(i => (MathF.Sin(i * 2.4f) * i * 25f, MathF.Cos(i * 2.4f) * i * 25f)).ToArray();

    [Fact]
    public void Villages_become_a_few_tribes_with_names_of_their_own()
    {
        var book = TribeBook.Make(Villages);
        Assert.Equal(TribeBook.Most, book.Count);
        Assert.Equal(book.Count, Enumerable.Range(0, book.Count).Select(book.NameOf).Distinct().Count());
        Assert.All(Enumerable.Range(0, book.Count), t => Assert.Contains(Villages, v => book.TribeAt(v.Item1, v.Item2) == t));
        var again = TribeBook.Make(Enumerable.Reverse(Villages).ToArray());
        Assert.All(Villages, v => Assert.Equal(book.NameOf(book.TribeAt(v.Item1, v.Item2)), again.NameOf(again.TribeAt(v.Item1, v.Item2))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void Few_villages_are_no_problem(int count)
    {
        var book = TribeBook.Make(Villages.Take(count).ToArray());
        Assert.Equal(count, book.Count);
        Assert.Equal(count == 0 ? -1 : 0, Math.Min(0, book.TribeAt(5f, 5f)));
        Assert.Equal(default, book.Of(-1, "a", 0f));
        Assert.Equal(default, book.Tell(-1, "a", new Story { Kills = 1 }, 0f));
    }

    [Fact]
    public void A_tribe_learns_only_what_was_seen_and_of_whom()
    {
        var book = TribeBook.Make(Villages);
        book.Tell(1, "a", new Story { Kills = 2 }, 10f);
        Assert.Equal(Mood.Afraid, book.Of(1, "a", 10f).Mood);
        Assert.Equal(default, book.Of(1, "b", 10f));
        Assert.Equal(default, book.Of(2, "a", 10f));
    }

    [Fact]
    public void Cruelty_makes_hatred()
    {
        var fair = new Story { Kills = 2 };
        var cruel = new Story { Kills = 2, Cruel = 1, AtHome = 1 };
        Assert.Equal(Mood.Afraid, TribeRules.MoodOf(fair.Fear, fair.Hatred));
        Assert.Equal(Mood.AfraidAndHateful, TribeRules.MoodOf(cruel.Fear, cruel.Hatred));
    }

    [Fact]
    public void Stories_fade_over_days()
    {
        var book = TribeBook.Make(Villages);
        book.Set(0, "a", new Opinion(80f, 80f), 0f);
        Assert.InRange(book.Of(0, "a", 72f).Fear, 39f, 41f);
        Assert.InRange(book.Of(0, "a", 120f).Hatred, 39f, 41f);
        Assert.Equal(Mood.Calm, book.Of(0, "a", 24f * 14f).Mood);
        // The clock was set back.
        Assert.Equal(80f, book.Of(0, "a", -50f).Fear);
    }

    [Fact]
    public void Nothing_goes_over_the_limit()
    {
        var book = TribeBook.Make(Villages);
        for (var i = 0; i < 50; i++)
            book.Tell(0, "a", new Story { Kills = 9, Cruel = 9, AtHome = 9, Armour = 1f }, i);
        Assert.InRange(book.Of(0, "a", 49f).Fear, 90f, 100f);
        Assert.InRange(book.Of(0, "a", 49f).Hatred, 90f, 100f);
    }

    [Fact]
    public void The_group_is_feared_on_average_and_hated_for_the_worst()
    {
        var book = TribeBook.Make(Villages);
        book.Set(0, "a", new Opinion(80f, 60f), 0f);
        Assert.Equal(new Opinion(40f, 60f), book.OfAll(0, new[] { "a", "b" }, 0f));
        Assert.Equal(default, book.OfAll(0, Array.Empty<string>(), 0f));
    }

    [Fact]
    public void The_world_keeps_everything()
    {
        var book = TribeBook.Make(Villages);
        book.Set(2, "host", new Opinion(61.5f, 12f), 100f);
        var text = book.Save(new[] { new Messenger(77, 3, 42.5f, new() { ["host"] = new Story { Kills = 2, Cruel = 1, AtHome = 1, Armour = 0.5f } }) });
        var back = TribeBook.Load(text, out var onTheWay);
        Assert.Equal(new Opinion(61.5f, 12f), back.Of(2, "host", 100f));
        Assert.Equal(book.TribeAt(300f, -200f), back.TribeAt(300f, -200f));
        var m = Assert.Single(onTheWay);
        Assert.Equal((77, 3, 42.5f, 2, 1, 1, 0.5f), (m.Id, m.Tribe, m.SecondsLeft, m.Stories["host"].Kills, m.Stories["host"].Cruel, m.Stories["host"].AtHome, m.Stories["host"].Armour));
        Assert.Equal(text, back.Save(onTheWay));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("2\nT|north|0|0")]
    [InlineData("1\nO|a|1|1|1")]
    [InlineData("1\nT|north|x|0")]
    [InlineData("1\nT|north|NaN|0")]
    [InlineData("1\nT|north")]
    public void Damaged_text_starts_anew(string text)
    {
        Assert.Null(TribeBook.Load(text, out var onTheWay));
        Assert.Empty(onTheWay);
    }

    [Theory]
    [InlineData(10f, false, 999f, false, true)] // Hears it.
    [InlineData(40f, true, 0f, false, true)]
    [InlineData(20f, false, 999f, true, true)] // Fights, his back is turned.
    [InlineData(20f, false, 5f, false, true)] // On a tree, but he saw the killer a moment ago.
    [InlineData(20f, false, 60f, false, false)]
    [InlineData(20f, false, float.MaxValue, false, false)] // Knows of nobody: a quiet kill stays quiet.
    [InlineData(40f, false, 5f, true, false)]
    [InlineData(50f, true, 0f, true, false)]
    public void Who_notices_a_kill(float distance, bool sees, float sinceSeen, bool fights, bool notices) =>
        Assert.Equal(notices, TribeRules.Notices(distance, sees, sinceSeen, fights));

    [Fact]
    public void Big_ones_stand_and_give_courage()
    {
        Assert.Equal(0f, TribeRules.RunsAfterKill(5, 1f, true, true));
        Assert.Equal(0f, TribeRules.RunsOnSight(1f, 100f, 0f, true, true));
        Assert.True(TribeRules.Nerves(true, 100f) < TribeRules.Nerves(false, 0f));
        Assert.True(TribeRules.ScaredByKill(1f, true, false) < TribeRules.ScaredByKill(1f, false, false));
    }

    [Fact]
    public void Armour_alone_scares_and_only_a_known_killer_makes_them_run()
    {
        Assert.True(TribeRules.ScaredByArmour(1f, 1f, false) > TribeRules.ScaredByArmour(0.3f, 1f, false));
        Assert.Equal(0f, TribeRules.ScaredByArmour(0f, 1f, false));
        Assert.Equal(0f, TribeRules.RunsOnSight(1f, 0f, 0f, true, false));
        Assert.True(TribeRules.RunsOnSight(1f, 60f, 0f, false, false) > TribeRules.RunsOnSight(0f, 60f, 0f, false, false));
        Assert.True(TribeRules.RunsOnSight(0f, 60f, 0f, true, false) > TribeRules.RunsOnSight(0f, 60f, 0f, false, false));
    }

    [Fact]
    public void Raids()
    {
        Assert.Equal(0f, TribeRules.StaysAway(20f, 0f));
        Assert.True(TribeRules.StaysAway(80f, 0f) > TribeRules.StaysAway(80f, 80f));
        Assert.Equal(0f, TribeRules.StaysAway(0f, 90f));
        Assert.Equal(5, TribeRules.RaidSize(5, 80f, 0f));
        Assert.Equal(8, TribeRules.RaidSize(5, 80f, 80f));
        Assert.Equal(7, TribeRules.RaidSize(5, 0f, 80f));
        Assert.Equal(0, TribeRules.RaidSize(0, 80f, 80f));
    }
}
