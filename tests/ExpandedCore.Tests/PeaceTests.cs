using ExpandedCore;
using Xunit;

public sealed class PeaceTests
{
    // 0 and 1 are neighbours, 2 and 3 too.
    private static readonly (float, float)[] Places = { (0f, 0f), (100f, 0f), (1000f, 0f), (1200f, 0f) };

    private static PeaceBook Book() => new(Places);

    private static PeaceBook With(int tribe, float respect)
    {
        var book = Book();
        book.Force(tribe, respect, 0f);
        return book;
    }

    [Fact]
    public void Everybody_begins_hostile_and_neighbours_are_rivals()
    {
        var book = Book();
        Assert.All(Enumerable.Range(0, 4), t => Assert.Equal(Bond.Hostile, book.BondOf(t, 500f)));
        Assert.Equal(new[] { 1, 0, 3, 2 }, Enumerable.Range(0, 4).Select(book.RivalOf));
        Assert.Equal(-1, new PeaceBook(Places.Take(3).ToArray()).RivalOf(2));
        Assert.Equal(Bond.Hostile, book.BondOf(-1, 0f));
        Assert.Equal(-1, book.RivalOf(-1));
        Assert.Equal(default, book.Do(9, Deed.Food, 0f));
    }

    [Fact]
    public void Mercy_makes_friends_step_by_step()
    {
        var book = Book();
        var bonds = Enumerable.Range(0, 6).Select(_ => book.Do(0, Deed.Spared, 1f).After).ToList();
        Assert.Equal(new[] { Bond.Hostile, Bond.Wary, Bond.Tolerated, Bond.Tolerated, Bond.Friendly, Bond.Friendly }, bonds);
        Assert.True(book.Offers(0, 1f));
        Assert.Equal(Bond.Hostile, book.BondOf(2, 1f));
    }

    [Fact]
    public void Being_left_alone_helps_slowly_and_never_makes_friends()
    {
        var book = Book();
        Assert.Equal(0f, book.RespectOf(0, 1000f)); // They never met.
        Assert.True(book.Meet(0, 0f));
        Assert.False(book.Meet(0, 5f));
        Assert.Equal(4f, book.RespectOf(0, 24f), 3);
        Assert.Equal(PeaceRules.QuietEnds, book.RespectOf(0, 24f * 100f));
        Assert.Equal(Bond.Tolerated, book.BondOf(0, 24f * 100f));
        Assert.Equal(70f, With(0, 70f).RespectOf(0, 24f * 100f));
    }

    [Fact]
    public void A_kill_closes_the_way_for_a_while_and_only_food_makes_it_shorter()
    {
        var book = With(0, 50f);
        Assert.Equal((Bond.Tolerated, Bond.Hostile), book.Do(0, Deed.Killed, 10f));
        book.Do(0, Deed.Spared, 11f);
        Assert.Equal(25f, book.RespectOf(0, 11f), 3);
        Assert.Equal(35f, book.ClosedFor(0, 11f), 3);
        book.Do(0, Deed.Food, 11f);
        Assert.Equal(27f, book.ClosedFor(0, 11f), 3);
        // After that peace is possible again.
        Assert.Equal(Bond.Wary, book.BondOf(0, 47f));
        book.Do(0, Deed.Spared, 47f);
        Assert.InRange(book.RespectOf(0, 47f), 39f, 41f);
    }

    [Fact]
    public void Stories_decide_how_bad_it_is()
    {
        Assert.Null(PeaceRules.Of(new Story { Armour = 1f }));
        Assert.Equal(Deed.Killed, PeaceRules.Of(new Story { Kills = 2 }));
        Assert.Equal(Deed.Slaughter, PeaceRules.Of(new Story { Kills = 3 }));
        Assert.Equal(Deed.Slaughter, PeaceRules.Of(new Story { Kills = 1, Cruel = 1 }));
        Assert.Equal(Deed.Slaughter, PeaceRules.Of(new Story { Kills = 1, AtHome = 1 }));
    }

    [Fact]
    public void Only_one_ally_and_the_rival_minds()
    {
        var book = With(0, 90f);
        book.Force(1, 75f, 0f);
        Assert.Equal(-1, book.Accept(0, 0f));
        Assert.Equal((0, Bond.Allied), (book.Ally, book.BondOf(0, 0f)));
        Assert.False(book.Offers(0, 0f));
        Assert.Equal(45f, book.RespectOf(1, 0f));
        Assert.Equal(Bond.Wary, book.BondOf(1, 0f)); // Not more while its rival is the ally.
        book.Force(1, 100f, 0f);
        Assert.False(book.Offers(1, 0f));

        book.Force(2, 85f, 0f);
        Assert.Equal(0, book.Accept(2, 0f));
        Assert.Equal((2, Bond.Tolerated), (book.Ally, book.BondOf(0, 0f)));
    }

    [Fact]
    public void Nobody_becomes_an_ally_without_an_offer()
    {
        var book = With(0, 79f);
        book.Accept(0, 0f);
        Assert.Equal(-1, book.Ally);
    }

    [Fact]
    public void Killing_an_ally_ends_everything()
    {
        var book = With(0, 100f);
        book.Accept(0, 0f);
        Assert.Equal((Bond.Allied, Bond.Hostile), book.Do(0, Deed.Betrayed, 0f));
        Assert.Equal((-1, 0f), (book.Ally, book.RespectOf(0, 0f)));
        Assert.True(book.ClosedFor(0, 0f) > 100f);
    }

    [Fact]
    public void Some_hits_do_not_end_an_alliance_at_once()
    {
        var book = With(0, 100f);
        book.Accept(0, 0f);
        Assert.Equal(Bond.Allied, book.Do(0, Deed.HitFriend, 0f).After);
        Assert.Equal(Bond.Allied, book.Do(0, Deed.HitFriend, 0f).After);
        Assert.Equal(Bond.Tolerated, book.Do(0, Deed.HitFriend, 0f).After);
        Assert.Equal(-1, book.Ally);
        Assert.True(PeaceRules.Forgives(Bond.Allied) > PeaceRules.Forgives(Bond.Friendly));
    }

    [Fact]
    public void Peace_stops_attacks_but_not_defence()
    {
        foreach (var bond in new[] { Bond.Wary, Bond.Tolerated, Bond.Friendly, Bond.Allied })
        {
            foreach (var move in new[] { Move.Attack, Move.Charge, Move.Flank })
            {
                Assert.False(PeaceRules.MayDo(bond, move, false));
                Assert.True(PeaceRules.MayDo(bond, move, true));
            }

            Assert.True(PeaceRules.MayDo(bond, Move.Flee, false));
            Assert.True(PeaceRules.MayDo(bond, Move.Other, false));
        }

        Assert.True(PeaceRules.MayDo(Bond.Hostile, Move.Attack, false));
        Assert.True(PeaceRules.MayDo(Bond.Wary, Move.Taunt, false));
        Assert.False(PeaceRules.MayDo(Bond.Tolerated, Move.Taunt, false));
    }

    [Fact]
    public void More_than_half_must_agree()
    {
        Assert.True(PeaceRules.Agrees(1, 1));
        Assert.False(PeaceRules.Agrees(1, 2));
        Assert.True(PeaceRules.Agrees(2, 3));
        Assert.False(PeaceRules.Agrees(2, 4));
        Assert.False(PeaceRules.Agrees(0, 0));
    }

    [Fact]
    public void Mercy_and_patience_are_noticed()
    {
        Assert.True(PeaceRules.IsSpared(0.5f, 20f, 999f, 60f));
        Assert.False(PeaceRules.IsSpared(0.5f, 20f, 999f, 10f)); // The fight may go on.
        Assert.False(PeaceRules.IsSpared(0.9f, 60f, 999f, 60f));
        Assert.False(PeaceRules.IsSpared(0.5f, 60f, 30f, 60f));
        Assert.True(PeaceRules.IsBackedOff(10f, 25f, false));
        Assert.False(PeaceRules.IsBackedOff(10f, 25f, true));
        Assert.False(PeaceRules.IsBackedOff(2f, 25f, false));
    }

    [Fact]
    public void Gifts_come_from_friends_now_and_then()
    {
        var book = With(0, 65f);
        Assert.True(book.GiftIsDue(0, 1f));
        book.Gave(0, 1f);
        Assert.False(book.GiftIsDue(0, 40f));
        Assert.True(book.GiftIsDue(0, 50f));
        Assert.False(With(0, 50f).GiftIsDue(0, 1f));
    }

    [Fact]
    public void The_world_keeps_everything()
    {
        var book = With(0, 90f);
        book.Accept(0, 5f);
        book.Do(2, Deed.Slaughter, 7f);
        book.Gave(0, 5f);
        book.NextGuards = 77.5f;
        Assert.True(book.Find(10.5f, -20f));
        Assert.False(book.Find(11f, -20f));
        book.Sent(-55, 3, 99f, true);
        book.Sent(66, 2, 50f);
        var back = Book();
        Assert.True(back.Load(book.Save()));
        Assert.Equal(book.Save(), back.Save());
        Assert.Equal((0, 77.5f, 3), (back.Ally, back.NextGuards, back.TribeOf(-55)));
        Assert.Null(back.TribeOf(5));
        Assert.Equal(2, back.TribeOf(66));
        Assert.True(back.IsFound(10.5f, -20f));
        Assert.Equal(book.ClosedFor(2, 8f), back.ClosedFor(2, 8f));
        Assert.Equal(new[] { -55 }, back.Over(99f));
        Assert.Equal(new[] { -55 }, back.Guards);
        Assert.Null(back.TribeOf(66)); // Raiders are only forgotten.
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("2\nB|1|1|1|1|1")]
    [InlineData("1\nB|x|1|1|1|1")]
    [InlineData("1\nB|1|1")]
    [InlineData("1\nB|1|1|1|1|1\nA|0|0")] // Another number of tribes.
    [InlineData("1\nB|1|1|1|1|1\nB|1|1|1|1|1\nB|1|1|1|1|1\nB|1|1|1|1|1\nA|7|0")]
    public void Damaged_text_changes_nothing(string text)
    {
        var book = With(1, 50f);
        var before = book.Save();
        Assert.False(book.Load(text));
        Assert.Equal(before, book.Save());
    }

    [Fact]
    public void People_close_together_are_one_picture()
    {
        var crowds = PeaceNews.Group(new[] { (0f, 0f, false), (10f, 5f, false), (12f, 0f, true), (300f, 0f, false) });
        Assert.Equal(new[] { new Crowd(0, 0, 2, false), new Crowd(10, 0, 1, true), new Crowd(300, 0, 1, false) }, crowds);
        Assert.Equal(crowds, PeaceNews.Crowds(PeaceNews.PackCrowds(crowds)));
    }

    [Fact]
    public void Enemies_never_show_on_the_map()
    {
        var text = PeaceNews.PackCamps(new[] { (1f, 2f, Bond.Hostile), (3f, 4f, Bond.Wary), (5f, 6f, Bond.Tolerated), (7.4f, 8f, Bond.Friendly), (9f, 10f, Bond.Allied) });
        Assert.Equal(new[] { (7, 8, false), (9, 10, true) }, PeaceNews.Camps(text));
    }

    [Fact]
    public void Each_kind_of_picture_can_be_left_out()
    {
        var all = PeaceNews.Pictures("7,8,0;9,10,1", "0,0,2,0;10,0,1,1", "50,60,3,0", "", true, true, true, true);
        Assert.Equal(5, all.Count);
        Assert.All(all.Values, m => Assert.InRange(m.Shape, Symbols.ForPlayers, Symbols.Names.Count - 1));
        Assert.Equal("2", all["tribe:ally:1"].Text);
        Assert.Equal(2, PeaceNews.Pictures("7,8,0;9,10,1", "0,0,2,0;10,0,1,1", "50,60,3,0", "", true, false, false, true).Count);
        Assert.Single(PeaceNews.Pictures("7,8,0;9,10,1", "0,0,2,0;10,0,1,1", "50,60,3,0", "", false, false, true, true));
        // Only the one who is hurt pulses.
        var dark = PeaceNews.Pictures("7,8,0;9,10,1", "0,0,2,0;10,0,1,1", "50,60,3,0", "", true, true, true, false);
        Assert.Equal(new[] { "tribe:ally:2" }, all.Where(p => dark[p.Key] != p.Value).Select(p => p.Key));
    }

    [Theory]
    [InlineData("a,b,1")]
    [InlineData("99999,0,1")]
    [InlineData("-2147483648,0,1")]
    [InlineData(";;,,;1")]
    [InlineData(null)]
    public void Broken_news_show_nothing(string text)
    {
        Assert.Empty(PeaceNews.Camps(text));
        Assert.Empty(PeaceNews.Crowds(text));
        Assert.Empty(PeaceNews.Cloths(text));
    }

    [Fact]
    public void Cloths_go_to_the_right_bodies_and_the_text_stays_short()
    {
        var text = PeaceNews.PackCloths(Enumerable.Range(0, 60).Select(i => ($"{ulong.MaxValue - (ulong)i:x}", i % 6)).Append(("", 1)));
        var cloths = PeaceNews.Cloths(text);
        Assert.Equal(PeaceNews.MostCloths, cloths.Count);
        Assert.True(text.Length < 900);
        Assert.True(PeaceNews.PackCamps(Enumerable.Range(0, 99).Select(i => (-1999f + i, -1999f, Bond.Allied))).Length < 900);
    }

    [Fact]
    public void The_cloth_is_a_whole_shape()
    {
        var shape = ClothShape.Make();
        var points = shape.Points.Length / 3;
        Assert.InRange(points, 100, 600);
        Assert.All(shape.Dark.Concat(shape.Bright), i => Assert.InRange(i, 0, points - 1));
        Assert.All(shape.Points, p => Assert.InRange(p, -2f, 2f));
        Assert.True(shape.Bright.Length > 60 && shape.Dark.Length > shape.Bright.Length);
        // The band faces outwards: Unity shows the side whose corners go clockwise.
        for (var t = 0; t < 32 * 3; t += 3)
        {
            float P(int corner, int axis) => shape.Points[shape.Dark[32 * 3 + t + corner] * 3 + axis];
            var (ax, ay, az) = (P(1, 0) - P(0, 0), P(1, 1) - P(0, 1), P(1, 2) - P(0, 2));
            var (bx, by, bz) = (P(2, 0) - P(0, 0), P(2, 1) - P(0, 1), P(2, 2) - P(0, 2));
            var (nx, nz) = (ay * bz - az * by, ax * by - ay * bx);
            Assert.True(nx * P(0, 0) + nz * P(0, 2) > 0f);
        }
    }

    // ---- calling, asking for help, the cloth of players ----

    [Fact]
    public void Helping_the_ally_is_worth_something_and_ignoring_him_three_times_ends_it()
    {
        var book = With(0, 82f);
        book.Accept(0, 0f);
        Assert.Equal(Bond.Allied, book.Do(0, Deed.Ignored, 1f).After);
        Assert.Equal(Bond.Allied, book.Do(0, Deed.Ignored, 2f).After);
        Assert.Equal(Bond.Tolerated, book.Do(0, Deed.Ignored, 3f).After);
        var other = With(0, 82f);
        other.Accept(0, 0f);
        other.Do(0, Deed.Ignored, 1f);
        other.Do(0, Deed.Helped, 2f);
        Assert.Equal(87f, other.RespectOf(0, 2f));
    }

    [Fact]
    public void The_nearest_camp_that_is_not_too_near_asks()
    {
        Assert.Equal(2, PleaRules.Camp(new[] { 50f, 900f, 300f, 2000f }));
        Assert.Equal(-1, PleaRules.Camp(new[] { 50f, 2000f }));
        Assert.Equal(-1, PleaRules.Camp(Array.Empty<float>()));
        Assert.Equal(new[] { 3, 3, 4, 6, 7, 7 }, new[] { 0, 1, 2, 3, 4, 8 }.Select(PleaRules.Attackers));
    }

    [Fact]
    public void It_ends_as_the_players_deserve()
    {
        Assert.Equal(PleaEnd.GoesOn, PleaRules.Judge(false, 0, 10f, 500f));
        Assert.Equal(PleaEnd.Ignored, PleaRules.Judge(false, 0, 0f, 500f));
        Assert.Equal(PleaEnd.GoesOn, PleaRules.Judge(true, 2, 10f, 50f));
        Assert.Equal(PleaEnd.Helped, PleaRules.Judge(true, 0, 0f, 50f));
        Assert.Equal(PleaEnd.Lost, PleaRules.Judge(true, 1, 0f, 50f));
        Assert.Equal(PleaEnd.Lost, PleaRules.Judge(true, 1, 99f, 300f));
    }

    [Fact]
    public void The_world_keeps_a_camp_in_need()
    {
        var book = With(0, 90f);
        book.Accept(0, 5f);
        Assert.Equal(1, book.EnemyOfAlly(5f));
        Assert.Equal(5f + PleaRules.FirstAfter, book.NextPlea);
        book.NextCall = 80f;
        foreach (var attackers in new[] { Array.Empty<int>(), new[] { 5, -7 } })
        {
            book.Plea = new Plea(10.5f, -20f, 1, 700f, attackers);
            var back = Book();
            Assert.True(back.Load(book.Save()));
            Assert.Equal(book.Save(), back.Save());
            Assert.Equal((80f, 53f, attackers.Length > 0), (back.NextCall, back.NextPlea, back.Plea.Fights));
            Assert.Equal(attackers, back.Plea.Attackers);
        }

        // Without an ally nobody asks.
        book.Do(0, Deed.Betrayed, 6f);
        Assert.Null(book.Plea);
        Assert.Equal(-1, book.EnemyOfAlly(6f));
    }

    [Fact]
    public void Worlds_from_before_are_still_read()
    {
        var book = With(0, 90f);
        book.Accept(0, 5f);
        var old = string.Join('\n', book.Save().Split('\n').Select(l => l.StartsWith("A|") ? "A|0|12" : l));
        var back = Book();
        Assert.True(back.Load(old));
        Assert.Equal((0, 12f, 0f, 0f), (back.Ally, back.NextGuards, back.NextCall, back.NextPlea));
        foreach (var bad in new[] { "P|1", "P|1|2|1|9", "P|1|2|x|9|", "P|1|2|1|9|z" })
            Assert.False(back.Load(old + "\n" + bad));
    }

    [Fact]
    public void Rivals_attack_the_cloth_and_attackers_do_not_warn()
    {
        Assert.Equal(Bond.Hostile, PeaceRules.Of(Bond.Wary, false, 20f));
        Assert.Equal(Bond.Wary, PeaceRules.Of(Bond.Wary, false, 50f));
        Assert.Equal(Bond.Hostile, PeaceRules.Of(Bond.Wary, true, float.MaxValue));
        Assert.Equal(Bond.Tolerated, PeaceRules.Of(Bond.Tolerated, true, 1f));
    }

    [Fact]
    public void A_camp_in_need_pulses_on_the_map()
    {
        var bright = PeaceNews.Pictures("", "", "", PeaceNews.PackPlace(7.6f, -8f), true, true, true, true)["tribe:plea"];
        var dark = PeaceNews.Pictures("", "", "", "8,-8", true, true, true, false)["tribe:plea"];
        Assert.Equal((8, -8, "Camp attacked"), (bright.X, bright.Z, bright.Text));
        Assert.NotEqual(bright, dark);
        Assert.Empty(PeaceNews.Pictures("", "", "", "8,-8", true, true, false, true));
        foreach (var broken in new[] { null, "", "8", "x,1", "99999,0" })
            Assert.Null(PeaceNews.Place(broken));
    }

    [Fact]
    public void The_horn_is_a_sound_file_without_clicks()
    {
        var file = HornSound.Make();
        Assert.Equal(44 + 2 * (int)(EngineSound.Rate * HornSound.Seconds), file.Length);
        var samples = Enumerable.Range(0, (file.Length - 44) / 2).Select(i => (int)BitConverter.ToInt16(file, 44 + i * 2)).ToArray();
        Assert.InRange(samples.Max(), 15000, 30000);
        Assert.InRange(Math.Abs(samples[0]) + Math.Abs(samples[^1]), 0, 600);
        Assert.True(samples.Zip(samples.Skip(1), (a, b) => Math.Abs(a - b)).Max() < 14000);
    }

    [Fact]
    public void Dead_friends_are_replaced_one_after_the_other()
    {
        var book = With(0, 90f);
        book.Accept(0, 0f);
        Assert.True(book.Fell(0, 10f, 20f, 5, 100f));
        Assert.True(book.Fell(0, 11f, 21f, 6, 101f));
        Assert.Null(book.Due(123f));
        var first = book.Due(124f);
        Assert.Equal(new Fallen(0, 10f, 20f, 5, 100f), first);
        book.Replaced(first, 130f);
        Assert.Null(book.Due(153f)); // A day after the last one, not after his death.
        Assert.Equal(6, book.Due(154f).Type);
        book.Replaced(book.Due(154f), 154f);
        Assert.Empty(book.Dead);
        Assert.Null(book.Due(9999f));
    }

    [Fact]
    public void Friends_need_longer_and_tribes_do_not_wait_for_each_other()
    {
        var book = With(0, 70f);
        book.Force(2, 90f, 0f);
        book.Accept(2, 0f);
        Assert.True(book.Fell(0, 0f, 0f, 1, 10f));
        Assert.True(book.Fell(2, 0f, 0f, 2, 11f));
        Assert.Equal(2, book.Due(35f).Tribe);
        book.Replaced(book.Due(35f), 35f);
        Assert.Null(book.Due(57f));
        Assert.Equal(0, book.Due(58f).Tribe);
    }

    [Fact]
    public void Nobody_comes_for_the_dead_of_enemies()
    {
        var book = With(0, 50f);
        Assert.False(book.Fell(0, 0f, 0f, 1, 10f));
        Assert.False(book.Fell(-1, 0f, 0f, 1, 10f));
        book.Force(0, 70f, 10f);
        Assert.True(book.Fell(0, 0f, 0f, 1, 10f));
        // Less trust: he waits until they are friends again.
        book.Do(0, Deed.HitFriend, 11f);
        Assert.Single(book.Dead);
        Assert.Null(book.Due(500f));
        book.Do(0, Deed.Helped, 501f);
        Assert.NotNull(book.Due(501f));
        book.Do(0, Deed.Betrayed, 502f);
        Assert.Empty(book.Dead);
    }

    [Fact]
    public void Only_some_dead_are_remembered()
    {
        var book = With(0, 70f);
        Assert.Equal(PeaceRules.MostFallen, Enumerable.Range(0, 50).Count(i => book.Fell(0, 0f, 0f, 1, i)));
    }

    [Fact]
    public void The_world_keeps_the_dead()
    {
        var book = With(0, 70f);
        book.Fell(0, 1.5f, -2f, 5, 10f);
        book.Fell(0, 3f, 4f, 6, 12f);
        book.Replaced(book.Due(60f), 60f);
        var text = book.Save();
        var back = Book();
        Assert.True(back.Load(text));
        Assert.Equal(text, back.Save());
        Assert.Equal(new[] { new Fallen(0, 3f, 4f, 6, 12f) }, back.Dead);
        Assert.Null(back.Due(107f));
        Assert.NotNull(back.Due(108f));
        Assert.False(back.Load(text + "\nF|0|1|2"));
        Assert.True(back.Load(text + "\nF|99|1|2|3|4"));
        Assert.Single(back.Dead);
        // Worlds of older versions.
        var old = string.Join('\n', text.Split('\n').Where(l => !l.StartsWith("F|")).Select(l => l.StartsWith("B|") ? l[..l.LastIndexOf('|')] : l));
        Assert.True(back.Load(old));
        Assert.Empty(back.Dead);
        Assert.Equal(Bond.Friendly, back.BondOf(0, 60f));
    }

    [Fact]
    public void Somebody_new_lives_in_the_nearest_camp_with_room_that_nobody_sees()
    {
        Assert.Null(PeaceRules.HomeForNew(Array.Empty<(float, int, float)>()));
        Assert.Null(PeaceRules.HomeForNew(new[] { (10f, 12, 500f) }));
        Assert.Equal(-1, PeaceRules.HomeForNew(new[] { (10f, 12, 500f), (20f, 0, 129f) }));
        Assert.Equal(2, PeaceRules.HomeForNew(new[] { (10f, 0, 20f), (300f, 0, 500f), (200f, 11, 130f), (100f, 12, 500f) }));
    }
}
