using ExpandedCore;
using Xunit;

public sealed class EventTests
{
    private static readonly Happening[] All = { Happening.Supplies, Happening.Wish, Happening.Siege };

    [Theory]
    [InlineData(0f, 3f)]
    [InlineData(0.5f, 6.5f)]
    [InlineData(1f, 10f)]
    public void The_first_one_comes_between_day_3_and_day_10(float chance, float days)
    {
        Assert.Equal(days * 24f, EventRules.First(0, 0f, chance), 2);
        // The mod sees a new world a little later, or on its second day.
        Assert.Equal(days * 24f + 8f, EventRules.First(1, 32f, chance), 2);
        Assert.Equal(1000f + days * 24f, EventRules.First(40, 1000f, chance), 2);
    }

    [Fact]
    public void Never_the_same_twice_in_a_row_and_all_of_them_come()
    {
        var random = new Random(5);
        var last = Happening.None;
        var seen = new Dictionary<Happening, int>();
        for (var i = 0; i < 900; i++)
        {
            var next = EventRules.Choose(All, last, 0f, random.NextSingle());
            Assert.NotEqual(last, next);
            Assert.NotEqual(Happening.None, next);
            seen[next] = seen.GetValueOrDefault(next) + 1;
            last = next;
        }

        Assert.All(All, h => Assert.InRange(seen[h], 230, 370));
    }

    [Fact]
    public void One_alone_comes_again_only_after_some_days()
    {
        var one = new[] { Happening.Supplies };
        Assert.Equal(Happening.None, EventRules.Choose(one, Happening.Supplies, 71f, 0.3f));
        Assert.Equal(Happening.Supplies, EventRules.Choose(one, Happening.Supplies, 72f, 1f));
        Assert.Equal(Happening.None, EventRules.Choose(Array.Empty<Happening>(), Happening.None, 500f, 0.3f));
    }

    [Fact]
    public void Sleeping_does_not_use_up_the_time()
    {
        Assert.Equal(0.01f, EventRules.Passed(0.01f, 2f), 4);
        Assert.Equal(0.04f, EventRules.Passed(9f, 2f), 4);
        Assert.Equal(0f, EventRules.Passed(-5f, 2f));
    }

    [Fact]
    public void Never_more_than_ten_enemies()
    {
        for (var players = 0; players <= 6; players++)
        {
            Assert.InRange(EventRules.Guards(players), 3, 6);
            for (var wave = 1; wave <= 3; wave++)
                for (var alive = 0; alive <= 10; alive++)
                    Assert.InRange(EventRules.Wave(wave, players, alive) + alive, 1, EventRules.MostAlive);
        }

        Assert.Equal(new[] { 2, 3, 4 }, Enumerable.Range(1, 3).Select(w => EventRules.Wave(w, 1, 0)));
        Assert.Equal(new[] { 5, 6, 7 }, Enumerable.Range(1, 3).Select(w => EventRules.Wave(w, 4, 0)));
    }

    [Theory]
    [InlineData(0, 100f, 0, 0f, SiegeStep.Waits)]
    [InlineData(0, 0f, 0, 0f, SiegeStep.NextWave)]
    [InlineData(0, 100f, 0, 999f, SiegeStep.Waits)] // Fetching things before it begins.
    [InlineData(1, 100f, 2, 0f, SiegeStep.Waits)]
    [InlineData(1, 100f, 0, 0f, SiegeStep.Hurries)]
    [InlineData(1, 20f, 0, 0f, SiegeStep.Waits)]
    [InlineData(2, 0f, 4, 0f, SiegeStep.NextWave)]
    [InlineData(3, 100f, 1, 0f, SiegeStep.Waits)]
    [InlineData(3, 100f, 0, 0f, SiegeStep.Won)]
    [InlineData(3, 0f, 1, 0f, SiegeStep.Lost)]
    [InlineData(2, 100f, 3, 60f, SiegeStep.Lost)]
    public void A_siege_has_three_waves(int waves, float left, int standing, float away, SiegeStep step) => Assert.Equal(step, EventRules.Siege(waves, left, standing, away));

    [Fact]
    public void Everybody_adds_to_a_wish()
    {
        var needs = new List<Loot> { new(433, 10), new(415, 2) };
        var left = EventLoot.Bring(needs, new List<Loot> { new(433, 4), new(999, 1) }, out var over);
        Assert.Equal(new[] { new Loot(433, 6), new Loot(415, 2) }, left);
        Assert.Equal(new[] { new Loot(999, 1) }, over);
        // Two bring the last ones at the same time: the second one gets his back.
        left = EventLoot.Bring(left, new List<Loot> { new(433, 6), new(415, 5) }, out over);
        Assert.Empty(left);
        Assert.Equal(new[] { new Loot(415, 3) }, over);
    }

    [Fact]
    public void Wishes_are_possible_and_grow_with_the_group()
    {
        for (var chance = 0f; chance <= 1f; chance += 0.05f)
        {
            Assert.DoesNotContain(WishList.Pick(1, 3, chance), l => l.Item is 437 or 414);
            var (one, four) = (WishList.Pick(1, 9, chance), WishList.Pick(4, 9, chance));
            Assert.Equal(one.Select(l => l.Item), four.Select(l => l.Item));
            Assert.All(one.Zip(four), p => Assert.True(p.First.Count > 0 && p.Second.Count > p.First.Count && p.Second.Count <= 14));
        }
    }

    [Fact]
    public void A_guest_cannot_ask_for_more_than_a_share()
    {
        var rest = EventLoot.Rest(Happening.Supplies, new[] { new Loot(362, 100), new Loot(364, 5), new Loot(418, 2), new Loot(554, 9), new Loot(437, 50) });
        Assert.Equal(new[] { new Loot(362, 40), new Loot(418, 2), new Loot(437, 2) }, rest);
        Assert.Equal(4, EventLoot.Pieces(rest[0]));
        Assert.Equal(2, EventLoot.Pieces(rest[1]));
        Assert.Empty(EventLoot.Rest(Happening.None, rest));
    }

    [Fact]
    public void Rounds_fit_the_gun()
    {
        Assert.Equal(362, EventLoot.AmmoFor(_ => false));
        Assert.Equal(364, EventLoot.AmmoFor(i => i == 358));
        Assert.Equal(387, EventLoot.AmmoFor(i => i is 361 or 355));
    }

    [Fact]
    public void Prizes_are_things_that_can_be_had_more_than_once()
    {
        var known = TradeGoods.Goods.Select(g => g.Item).Concat(TradeGoods.Wants.Select(w => w.Item)).ToHashSet();
        foreach (var what in All)
        {
            Assert.NotEmpty(EventLoot.Prize(what));
            Assert.All(EventLoot.Share(what).Concat(EventLoot.Prize(what)).Where(l => l.Item != EventLoot.Rounds), l => Assert.Contains(l.Item, known));
        }
    }

    [Fact]
    public void The_book_comes_back()
    {
        var book = new EventBook { Due = 123.5f, Last = Happening.Wish, Chosen = Happening.Siege, ChosenAt = 130f, Count = 4 };
        Assert.Equal(book.Save(), EventBook.Load(book.Save()).Save());
        book.Run = new EventRun { What = Happening.Wish, Number = 4, X = -12.5f, Z = 900f, Tribe = 2, Left = 40.25f, Needs = { new Loot(433, 3) }, Enemies = { 7, 8 }, Found = true, Waves = 1 };
        var again = EventBook.Load(book.Save());
        Assert.Equal(book.Save(), again.Save());
        Assert.Equal(new[] { 7, 8 }, again.Run.Enemies);
        foreach (var bad in new[] { null, "", "x", "1|NaN|0|0|0|0", "2|1|0|0|0|0" })
            Assert.Equal(-1f, EventBook.Load(bad).Due);
        Assert.Null(EventBook.Load("1|5|0|0|0|0\n9|1|1|1").Run);
        Assert.Equal(5f, EventBook.Load("1|5|0|0|0|0\n9|1|1|1").Due);
    }

    [Fact]
    public void Players_are_told_only_the_area_until_somebody_is_close()
    {
        var run = new EventRun { What = Happening.Supplies, Number = 3, X = 100f, Z = 200f };
        var news = EventNews.Read(EventNews.Pack(run, ""));
        Assert.False(news.Found);
        Assert.False(news.HasCrate);
        Assert.InRange(Tactics.Distance(news.X, news.Z, 100f, 200f), 60f, 80f);
        run.Found = true;
        news = EventNews.Read(EventNews.Pack(run, ""));
        Assert.True(news.HasCrate);
        Assert.Equal((100, 200), (news.X, news.Z));
        Assert.Null(EventNews.Read(null));
        Assert.Null(EventNews.Read("1|9|0|0|1|0||x"));
        Assert.Null(EventNews.Read("1|1|99999|0|1|0||x"));
    }

    [Fact]
    public void Messages_say_who_what_and_where()
    {
        var wish = EventNews.Read(EventNews.Pack(new EventRun { What = Happening.Wish, Number = 1, X = 0f, Z = 400f, Needs = { new Loot(433, 10) } }, "north"));
        var text = wish.Begins(0f, 0f, true, _ => "Meat");
        Assert.Contains("The tribe in the north asks you for 10 Meat", text);
        Assert.Contains("400 m north", text);
        Assert.True(wish.HasCrate);
        var siege = EventNews.Read(EventNews.Pack(new EventRun { What = Happening.Siege, Number = 2 }, ""));
        Assert.Contains("5 minutes", siege.Begins(0f, 0f, true, _ => ""));
        Assert.False(siege.HasCrate);
        foreach (var news in new[] { wish, siege })
            Assert.NotNull(Mark.Read(news.Picture().ToString()));
    }
}
