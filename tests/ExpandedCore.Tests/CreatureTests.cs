using ExpandedCore;
using Xunit;

public sealed class CreatureTests
{
    // ---- old mutants ----

    [Theory]
    [InlineData(0f)]
    [InlineData(1f)]
    public void No_old_mutant_before_day_21(float chance)
    {
        for (var hours = 0f; hours < 60 * 24f; hours += 5f)
        {
            var due = MutantRules.First((int)(hours / 24f), hours, chance);
            for (var later = hours; later < 21 * 24f; later += 0.5f)
                Assert.False(MutantRules.Comes((int)(later / 24f), later, later % 24f, due));
            Assert.InRange(due, 21 * 24f, Math.Max(hours, 22 * 24f) + 48f);
        }

        // Not even when something says it is due.
        Assert.False(MutantRules.Comes(20, 503f, 23f, 0f));
        Assert.True(MutantRules.Comes(21, 526f, 22f, 0f));
    }

    [Fact]
    public void About_one_old_mutant_in_five_days()
    {
        var random = new Random(4);
        var due = MutantRules.First(0, 0f, 0.5f);
        var came = 0;
        for (var hours = 0f; hours < 521 * 24f; hours += 0.25f)
        {
            if (!MutantRules.Comes((int)(hours / 24f), hours, hours % 24f, due))
                continue;
            came++;
            due = MutantRules.Next(hours, random.NextSingle());
        }

        Assert.InRange(came, 500 / 5.7, 500 / 4.7);
    }

    [Fact]
    public void They_wait_for_the_dark_but_not_for_ever()
    {
        Assert.False(MutantRules.Comes(30, 720f, 8f, 719f));
        Assert.True(MutantRules.Comes(30, 720f, 20f, 719f));
        Assert.True(MutantRules.Comes(30, 734f, 14f, 719f));
    }

    [Fact]
    public void The_diary_comes_back_from_the_save()
    {
        var diary = MutantDiary.Load(new MutantDiary { Due = 530.25f, Id = 77, Leaves = 600f, Came = 3 }.Save());
        Assert.Equal((530.25f, 77, 600f, 3), (diary.Due, diary.Id, diary.Leaves, diary.Came));
        foreach (var nonsense in new[] { null, "", "1|x|2|3|4", "2|1|2|3|4", "1|NaN|2|3|4" })
            Assert.Equal((-1f, 0), (MutantDiary.Load(nonsense).Due, MutantDiary.Load(nonsense).Id));
    }

    // ---- ziplines ----

    private static Ride Rope(RopeSpot a, RopeSpot b, Func<RopeSpot, float?> ground)
    {
        var points = ZipRules.Points(a, b);
        return ZipRules.Find(points, points.Select(ground).ToList());
    }

    [Fact]
    public void A_rope_down_a_hill_can_be_ridden_from_top_to_bottom_only()
    {
        RopeSpot top = new(0f, 33f, 0f), low = new(90f, 3f, 0f);
        float? Hill(RopeSpot p) => p.X < 6f ? 30f : p.X > 84f ? 0f : -10f;
        foreach (var ride in new[] { Rope(top, low, Hill), Rope(low, top, Hill) })
        {
            Assert.NotNull(ride);
            Assert.True(ride.Start.X < 6f && ride.End.X > 80f);
            Assert.InRange(ZipRules.Seconds(ride), 6f, 15f);
            Assert.Equal(ride.Start, ride.At(0f));
            Assert.True(ride.End.To(ride.At(999f)) < 0.01f);
        }
    }

    [Fact]
    public void Nobody_rides_a_rope_without_ground_at_its_ends()
    {
        RopeSpot top = new(0f, 30f, 0f), low = new(90f, 10f, 0f);
        Assert.Null(Rope(top, low, p => p.X > 80f ? 7f : 0f)); // The start is high up on a tree.
        Assert.Null(Rope(top, low, p => p.X < 6f ? 27f : p.X > 80f ? null : 0f)); // It ends over water.
        Assert.Null(Rope(top, low, p => p.X < 6f ? 27f : 0f)); // It ends 10 m up.
        Assert.Null(Rope(new(0f, 3f, 0f), new(6f, 3f, 0f), _ => 0f)); // Too short.
    }

    [Fact]
    public void His_feet_never_touch_a_hill_in_between()
    {
        var ride = Rope(new(0f, 33f, 0f), new(90f, 3f, 0f), p => p.X < 6f ? 30f : p.X is > 40f and < 50f ? p.Y - 1f : p.X > 84f ? 0f : -10f);
        Assert.True(ride == null || ride.End.X <= 50f);
    }

    [Fact]
    public void He_takes_the_rope_only_when_it_helps()
    {
        var ride = new Ride(new(0f, 33f, 0f), new(90f, 3f, 0f), new(0f, 30f, 0f), new(90f, 0f, 0f));
        var time = ZipRules.Seconds(ride);
        Assert.True(ZipRules.Takes(ZipRules.Gain(new(-5f, 30f, 0f), new(120f, 0f, 0f), ride, time)));
        Assert.False(ZipRules.Takes(ZipRules.Gain(new(-5f, 30f, 0f), new(-30f, 30f, 0f), ride, time)));
        Assert.False(ZipRules.Takes(ZipRules.Gain(new(95f, 0f, 0f), new(120f, 0f, 0f), ride, time)));
        Assert.False(ZipRules.Takes(ZipRules.Gain(new(-60f, 30f, 0f), new(120f, 0f, 0f), ride, time)));
    }

    [Fact]
    public void Riders_keep_apart_and_wait_for_players()
    {
        Assert.True(ZipRules.Free(Array.Empty<float>(), 99f, false));
        Assert.False(ZipRules.Free(Array.Empty<float>(), 99f, true));
        Assert.False(ZipRules.Free(new[] { 3f }, 99f, false));
        Assert.False(ZipRules.Free(new[] { 20f }, 1f, false));
        Assert.True(ZipRules.Free(new[] { 20f }, 5f, false));
        Assert.False(ZipRules.Free(new[] { 20f, 40f }, 5f, false));
        Assert.True(ZipRules.Falls(80f, 60f));
        Assert.False(ZipRules.Falls(80f, 80f));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.3f)]
    [InlineData(0.9f)]
    public void The_speed_stays_sensible(float slope)
    {
        var speed = 1.5f;
        for (var i = 0; i < 600; i++)
        {
            speed = ZipRules.Faster(speed, slope, 1f / 60f);
            Assert.InRange(speed, 1.5f, 14f);
        }

        Assert.True(speed >= 3.9f);
    }

    // ---- bears ----

    private static BearSees Sees(float nearest, bool hurt = false, float home = 0f, float mood = 0f, float contact = 0f) => new(nearest, hurt, home, mood, contact, 1f);

    [Fact]
    public void A_bear_warns_before_it_attacks()
    {
        Assert.Equal(BearMood.Calm, BearRules.Next(BearMood.Calm, 0.5f, Sees(60f)));
        Assert.Equal(BearMood.Warns, BearRules.Next(BearMood.Calm, 0.5f, Sees(15f)));
        Assert.Equal(BearMood.Warns, BearRules.Next(BearMood.Warns, 0.5f, Sees(15f, mood: 1f)));
        Assert.Equal(BearMood.Attacks, BearRules.Next(BearMood.Warns, 0.5f, Sees(15f, mood: 3f)));
        Assert.Equal(BearMood.Calm, BearRules.Next(BearMood.Warns, 0.5f, Sees(40f, mood: 3f)));
        Assert.Equal(BearMood.Attacks, BearRules.Next(BearMood.Calm, 0f, Sees(30f, hurt: true)));
        Assert.Equal(BearMood.Attacks, BearRules.Next(BearMood.Warns, 0f, Sees(4f)));
    }

    [Fact]
    public void A_bear_lets_go_in_the_end()
    {
        Assert.Equal(BearMood.Attacks, BearRules.Next(BearMood.Attacks, 1f, Sees(10f, contact: 5f)));
        Assert.Equal(BearMood.GoesHome, BearRules.Next(BearMood.Attacks, 1f, Sees(60f)));
        Assert.Equal(BearMood.GoesHome, BearRules.Next(BearMood.Attacks, 1f, Sees(10f, home: 300f)));
        Assert.Equal(BearMood.GoesHome, BearRules.Next(BearMood.Attacks, 1f, Sees(10f, contact: 60f)));
        Assert.Equal(BearMood.GoesHome, BearRules.Next(BearMood.GoesHome, 1f, Sees(12f, mood: 3f)));
        Assert.Equal(BearMood.Calm, BearRules.Next(BearMood.GoesHome, 1f, Sees(60f, mood: 30f)));
    }

    [Fact]
    public void Bears_differ_and_small_cannibals_run()
    {
        var tempers = Enumerable.Range(1, 200).Select(BearRules.Temper).ToList();
        Assert.All(tempers, t => Assert.InRange(t, 0f, 1f));
        Assert.True(tempers.Count(t => t < 0.3f) > 30 && tempers.Count(t => t > 0.7f) > 30);
        Assert.Equal(0f, BearRules.Dare(false, 1));
        Assert.True(BearRules.Dare(true, 0) > BearRules.Dare(false, 5));
    }

    [Fact]
    public void Its_moves_begin_and_end_on_all_fours()
    {
        foreach (var (act, length) in new[] { (BearAct.Roars, BearRules.RoarSeconds), (BearAct.Swipes, BearRules.SwipeSeconds) })
        {
            Assert.InRange(BearRules.Rises(act, 0f), -0.01f, 0.01f);
            Assert.InRange(BearRules.Rises(act, length), -0.01f, 0.01f);
            Assert.Contains(Enumerable.Range(0, 30), i => BearRules.Rises(act, i * length / 30f) > 0.4f);
        }

        Assert.InRange(BearRules.Paw(0f), -0.01f, 0.01f);
        Assert.InRange(BearRules.Paw(BearRules.SwipeSeconds), -0.01f, 0.01f);
        Assert.InRange(BearRules.Paw(0.4f), -1.01f, -0.99f);
    }

    [Fact]
    public void Bears_come_back_from_the_save_and_from_the_host()
    {
        var bears = BearRecord.Load(BearRecord.Save(new[] { new BearRecord { Id = 5, X = -100.5f, Z = 20f, Health = 0.5f }, new BearRecord { BackAt = 99.5f } }));
        Assert.Equal(2, bears.Count);
        Assert.Equal((5, -100.5f, 20f, 0.5f, 0f), (bears[0].Id, bears[0].X, bears[0].Z, bears[0].Health, bears[0].BackAt));
        Assert.Equal(99.5f, bears[1].BackAt);
        Assert.Empty(BearRecord.Load("nonsense"));
        Assert.Empty(BearRecord.Load(null));
        Assert.Single(BearRecord.Load("1|1,2,3,1,0;x,2"));
        var news = new List<BearNews> { new("a1f", BearAct.Roars, 3), new("b", BearAct.None, 0) };
        Assert.Equal(news, BearNews.Unpack(BearNews.Pack(news)));
        Assert.Empty(BearNews.Unpack("a,99,1;,1,1;a,1"));
        Assert.Empty(BearNews.Unpack(null));
    }

    [Fact]
    public void The_shape_of_the_bear_is_whole()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "bear.bin"));
        var bear = BearShape.Read(file);
        Assert.InRange(bear.Count, 1000, 200000);
        Assert.Equal(bear.Bones.Length, bear.Bones.Distinct().Count());
        Assert.All(bear.Body.Concat(bear.Tufts), i => Assert.InRange(i, 0, bear.Count - 1));
        Assert.All(bear.BoneOf, b => Assert.InRange(b, 0, bear.Bones.Length - 1));
        Assert.True(Enumerable.Range(0, bear.Count).All(i => bear.Weights.Skip(i * 4).Take(4).Sum(w => w) is > 250 and < 260));
        Assert.All(bear.Points, p => Assert.InRange(p, -4f, 4f));
    }
}
