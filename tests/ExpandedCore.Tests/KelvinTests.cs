using ExpandedCore;
using Xunit;

public sealed class KelvinTests
{
    private static AidLook Look(float distance, float enemy = 100f, bool down = true, bool hurt = false, bool safe = false, bool arrived = false) => new(down, distance, enemy, hurt, safe, arrived);

    /// <summary>Quarter seconds until something ends.</summary>
    private static (AidEnd End, float Seconds) Run(SlowAid aid, AidLook look, float needs = 20f, float courage = 30f, float most = 100f)
    {
        for (var time = 0.25f; time <= most; time += 0.25f)
        {
            var end = aid.Next(look, 0.25f, needs, courage);
            if (end != AidEnd.GoesOn)
                return (end, time);
        }

        return (AidEnd.GoesOn, most);
    }

    [Fact]
    public void Helping_takes_long_and_only_next_to_the_player()
    {
        var aid = new SlowAid();
        Assert.Equal(AidEnd.GoesOn, aid.Next(Look(1f), 1f, 20f, 30f));
        Assert.Equal(Aid.None, aid.Step);
        aid.Begin();
        aid.Next(Look(10f), 0.25f, 20f, 30f);
        Assert.Equal(Aid.Walks, aid.Step);
        aid.Next(Look(1f), 0.25f, 20f, 30f);
        Assert.Equal(Aid.Helps, aid.Step);
        var (end, seconds) = Run(aid, Look(1f));
        Assert.Equal(AidEnd.Done, end);
        Assert.InRange(seconds, 19.5f, 20.5f);
        Assert.Equal((Aid.None, 0f), (aid.Step, aid.Progress));
    }

    [Fact]
    public void He_pulls_them_away_from_enemies_once()
    {
        var aid = new SlowAid();
        aid.Begin();
        aid.Next(Look(1f, enemy: 15f, safe: true), 0.25f, 20f, 30f);
        Assert.Equal(Aid.Drags, aid.Step);
        aid.Next(Look(1.1f, enemy: 15f, safe: true), 0.25f, 20f, 30f);
        aid.Next(Look(1.1f, enemy: 20f, safe: true, arrived: true), 0.25f, 20f, 30f);
        Assert.Equal(Aid.Helps, aid.Step);
        // They slip away a little: he walks there, but does not pull again.
        aid.Next(Look(4f, enemy: 20f, safe: true), 0.25f, 20f, 30f);
        aid.Next(Look(1f, enemy: 20f, safe: true), 0.25f, 20f, 30f);
        Assert.Equal(Aid.Helps, aid.Step);
    }

    [Fact]
    public void Pulling_ends_by_itself()
    {
        var aid = new SlowAid();
        aid.Begin();
        aid.Next(Look(1f, enemy: 15f, safe: true), 0.25f, 20f, 30f);
        for (var i = 0; i < 90; i++)
            aid.Next(Look(1.1f, enemy: 15f, safe: true), 0.25f, 20f, 30f);
        Assert.Equal(Aid.Helps, aid.Step);
    }

    [Fact]
    public void Enemies_break_it_off_and_what_he_did_counts_for_a_while()
    {
        var aid = new SlowAid();
        aid.Begin();
        aid.Next(Look(1f), 0.25f, 20f, 30f);
        Run(aid, Look(1f), most: 10f);
        Assert.InRange(aid.Progress, 0.45f, 0.55f);
        Assert.Equal(AidEnd.Broken, aid.Next(Look(1f, enemy: 5f), 0.25f, 20f, 30f));
        aid.Wait(6f);
        Assert.InRange(aid.Progress, 0.35f, 0.45f);
        aid.Wait(100f);
        Assert.Equal(0f, aid.Progress);
        aid.Begin();
        aid.Next(Look(1f), 0.25f, 20f, 70f);
        // Brave: he goes on.
        Assert.Equal(AidEnd.GoesOn, aid.Next(Look(1f, enemy: 5f, hurt: true), 0.25f, 20f, 70f));
        Assert.Equal(AidEnd.Broken, aid.Next(Look(1f, hurt: true), 0.25f, 20f, 30f));
    }

    [Fact]
    public void He_gives_up_on_somebody_he_cannot_reach_or_who_is_up_again()
    {
        var aid = new SlowAid();
        aid.Begin();
        Assert.Equal(AidEnd.Broken, Run(aid, Look(20f)).End);
        aid.Begin();
        Assert.Equal(AidEnd.Broken, aid.Next(Look(1f, down: false), 0.25f, 20f, 30f));
        Assert.Equal(Aid.None, aid.Step);
    }

    [Fact]
    public void Practice_makes_him_better_step_by_step()
    {
        var book = new KelvinBook();
        Assert.Equal(20f, KelvinRules.HelpSeconds(book.Level(Skill.FirstAid)));
        Assert.True(book.Practise(Skill.FirstAid));
        Assert.False(book.Practise(Skill.FirstAid));
        Assert.True(book.Practise(Skill.FirstAid));
        for (var i = 0; i < 500; i++)
            book.Practise(Skill.FirstAid);
        Assert.Equal(KelvinRules.MostLevel, book.Level(Skill.FirstAid));
        Assert.Equal(12f, KelvinRules.HelpSeconds(book.Level(Skill.FirstAid)));
        Assert.Equal(0, book.Level(Skill.Trees));
        Assert.Equal(1, KelvinRules.Level(Skill.Trees, 5));
        Assert.InRange(KelvinRules.DoubleBlow(5), 0.5f, 0.7f);
    }

    [Fact]
    public void Courage_decides_what_he_does()
    {
        Assert.Null(KelvinRules.FearCap(10f));
        Assert.Equal(45f, KelvinRules.FearCap(30f));
        Assert.Equal(20f, KelvinRules.FearCap(60f));
        Assert.True(KelvinRules.RunsToPlayer(40f, 8f, 20f));
        Assert.False(KelvinRules.RunsToPlayer(20f, 8f, 20f));
        Assert.False(KelvinRules.RunsToPlayer(80f, 8f, 20f));
        Assert.False(KelvinRules.RunsToPlayer(40f, 8f, 3f));
        Assert.True(KelvinRules.HitsBack(60f, 3f));
        Assert.False(KelvinRules.HitsBack(50f, 3f));
    }

    [Fact]
    public void He_remembers_who_was_good_to_him()
    {
        var book = new KelvinBook();
        Assert.Null(book.Favourite);
        book.Like("host", 10f);
        book.Like("ab12", -15f);
        book.Like(null, 50f);
        Assert.Equal("host", book.Favourite);
        Assert.True(KelvinRules.Prefers(20f, book.Likes("host")) < KelvinRules.Prefers(18f, book.Likes("ab12")));
        book.Encourage(500f);
        Assert.Equal(100f, book.Courage);
    }

    [Fact]
    public void The_book_survives_saving_and_nonsense()
    {
        var book = new KelvinBook();
        book.Encourage(12.5f);
        book.GetUsed(33f);
        book.Like("host", 10f);
        book.SetDone(Skill.Repairs, 16);
        var read = KelvinBook.Read(book.ToString());
        Assert.Equal((42.5f, 33f, 60f, 2, 0), (read.Courage, read.Used, read.Likes("host"), read.Level(Skill.Repairs), read.Level(Skill.Trees)));
        foreach (var text in new[] { null, "", "x", "1|NaN|2|3|4", "2|1|1|1|1", "1|50|0||host:x,:5,a" })
            Assert.InRange(KelvinBook.Read(text).Courage, 30f, 50f);
    }

    [Fact]
    public void A_job_list_goes_on_step_by_step()
    {
        var list = new JobList();
        Assert.False(list.Start());
        var (logs, rest) = (new JobStep(1, 0, 3), new JobStep(4, 0, 0));
        list.Add(logs);
        list.Add(rest);
        Assert.Null(list.Now);
        Assert.True(list.Start());
        Assert.Equal(logs, list.Now);
        Assert.Equal(rest, list.Next());
        Assert.Null(list.Next());
        Assert.False(list.Runs);
        list.Repeats = true;
        list.Start();
        list.Next();
        Assert.Equal(logs, list.Next());
    }

    [Fact]
    public void Removing_from_a_running_list_keeps_the_place()
    {
        var list = new JobList();
        for (var i = 0; i < 20; i++)
            list.Add(new JobStep(1, i, 0));
        Assert.Equal(JobList.Most, list.Steps.Count);
        list.Start();
        list.Next();
        list.Next();
        list.Remove(0);
        Assert.Equal(2, list.Now?.Sub);
        Assert.True(list.Runs);
        list.Remove(1);
        Assert.False(list.Runs);
        Assert.False(list.Remove(99));
    }

    [Fact]
    public void A_job_list_travels_as_text()
    {
        var list = new JobList { Repeats = true };
        list.Add(new JobStep(1, 4, 3));
        list.Add(new JobStep(7, 0, 0));
        list.Start();
        list.Next();
        var read = JobList.Read(list.ToString());
        Assert.Equal(list.Steps, read.Steps);
        Assert.Equal((true, true, 1), (read.Runs, read.Repeats, read.At));
        Assert.Empty(JobList.Read("1;0;0;-1.2.3,1.2,9999.1.1,a.b.c").Steps);
        Assert.False(JobList.Read("1;5;0;1.2.3").Runs);
        Assert.Empty(JobList.Read(null).Steps);
    }
}
