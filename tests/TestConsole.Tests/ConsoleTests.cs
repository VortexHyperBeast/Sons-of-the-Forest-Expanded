using ExpandedTestConsole;
using Xunit;

public sealed class ConsoleTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private static Job Run(IEnumerable<Step> steps, float seconds)
    {
        var job = new Job(steps);
        for (var now = 0f; now < seconds && !job.Finished; now += 0.1f)
            job.Update(now);
        return job;
    }

    [Fact]
    public void Job_runs_all_steps()
    {
        var done = new List<int>();
        IEnumerable<Step> Steps()
        {
            done.Add(1);
            yield return Step.Wait(1);
            done.Add(2);
            yield return Step.WaitUpTo(1, () => false);
            done.Add(3);
            yield return Step.Until("never needed", 1, () => true);
            done.Add(4);
        }

        var job = Run(Steps(), 10);
        Assert.True(job.Finished);
        Assert.Null(job.Error);
        Assert.Equal(new[] { 1, 2, 3, 4 }, done);
    }

    [Fact]
    public void Job_waits_as_long_as_asked()
    {
        IEnumerable<Step> Steps()
        {
            yield return Step.Wait(5);
        }

        Assert.False(Run(Steps(), 4).Finished);
        Assert.True(Run(Steps(), 6).Finished);
    }

    [Fact]
    public void Job_fails_with_the_reason_and_cleans_up()
    {
        var cleaned = false;
        IEnumerable<Step> Steps()
        {
            try
            {
                yield return Step.Until("a friend", 2, () => false);
            }
            finally
            {
                cleaned = true;
            }
        }

        var job = Run(Steps(), 10);
        Assert.Equal("waited 2 s for a friend", job.Error);
        Assert.True(cleaned);
    }

    [Fact]
    public void Job_reports_an_error_in_a_step_or_a_check()
    {
        IEnumerable<Step> InStep()
        {
            yield return Step.Wait(0);
            throw new CommandFailed("no");
        }

        IEnumerable<Step> InCheck()
        {
            yield return Step.Until("x", 1, () => throw new InvalidOperationException("broken"));
        }

        Assert.Equal("no", Run(InStep(), 5).Error);
        Assert.Contains("broken", Run(InCheck(), 5).Error);
    }

    [Fact]
    public void Inbox_takes_the_oldest_once()
    {
        var inbox = new Inbox(_folder);
        File.WriteAllText(Path.Combine(_folder, "2.cmd"), "second\r\n");
        File.WriteAllText(Path.Combine(_folder, "1.cmd"), "first\r\n");
        File.WriteAllText(Path.Combine(_folder, "0.tmp"), "half written");

        Assert.True(inbox.TryTake(DateTime.UtcNow, out var id, out var text, out var expired));
        Assert.Equal(("1", "first", false), (id, text, expired));
        Assert.True(inbox.TryTake(DateTime.UtcNow, out id, out _, out _));
        Assert.Equal("2", id);
        Assert.False(inbox.TryTake(DateTime.UtcNow, out _, out _, out _));
    }

    [Fact]
    public void Cancelled_job_cleans_up_and_stops()
    {
        var log = new List<string>();
        IEnumerable<Step> Steps()
        {
            try
            {
                yield return Step.Wait(100);
                log.Add("went on");
            }
            finally
            {
                log.Add("cleaned");
            }
        }

        var job = new Job(Steps());
        job.Update(0);
        job.Cancel("enough");
        job.Update(200);
        Assert.True(job.Finished);
        Assert.Equal("enough", job.Error);
        Assert.Equal(new[] { "cleaned" }, log);
    }

    [Fact]
    public void Command_is_abandoned_without_a_fresh_sign_of_life()
    {
        var inbox = new Inbox(_folder);
        Assert.True(inbox.IsAbandoned("1", DateTime.UtcNow));
        File.WriteAllText(Path.Combine(_folder, "1.alive"), "");
        Assert.False(inbox.IsAbandoned("1", DateTime.UtcNow));
        Assert.True(inbox.IsAbandoned("1", DateTime.UtcNow.AddMinutes(1)));
    }

    [Fact]
    public void Inbox_marks_old_commands()
    {
        var inbox = new Inbox(_folder);
        File.WriteAllText(Path.Combine(_folder, "1.cmd"), "host");
        Assert.True(inbox.TryTake(DateTime.UtcNow.AddMinutes(16), out _, out _, out var expired));
        Assert.True(expired);
    }

    [Theory]
    [InlineData("76561190000000001", true)]
    [InlineData("76561190000000001 # test\n76561190000000001", true)]
    [InlineData("76561190000000001\n76561190000000002", false)]
    [InlineData("# nobody", false)]
    public void Partner_must_be_exactly_one_account(string content, bool ok)
    {
        var file = Path.Combine(_folder, "allow.txt");
        File.WriteAllText(file, content);
        if (ok)
            Assert.Equal(76561190000000001UL, Accounts.ReadPartner(file));
        else
            Assert.Throws<CommandFailed>(() => Accounts.ReadPartner(file));
    }

    [Fact]
    public void Partner_without_a_list_fails() =>
        Assert.Throws<CommandFailed>(() => Accounts.ReadPartner(Path.Combine(_folder, "none.txt")));

    private static readonly string[] Items = { "ModernAxe", "FirefighterAxe", "Rope", "RopeGun", "9mmAmmo" };

    [Theory]
    [InlineData("modern axe", "ModernAxe")]
    [InlineData("MODERNAXE", "ModernAxe")]
    [InlineData("rope", "Rope")]
    [InlineData("firefighter", "FirefighterAxe")]
    [InlineData("9mm ammo", "9mmAmmo")]
    public void Names_ignore_spaces_and_capitals(string text, string expected) =>
        Assert.Equal(expected, Names.Find(text, Items, i => i, "item"));

    [Fact]
    public void Names_that_fit_several_or_none_fail_with_suggestions()
    {
        Assert.Contains("fits 2 items: ModernAxe, FirefighterAxe", Assert.Throws<CommandFailed>(() => Names.Find("axe", Items, i => i, "item")).Message);
        Assert.Contains("close: ModernAxe", Assert.Throws<CommandFailed>(() => Names.Find("modern bow", Items, i => i, "item")).Message);
        Assert.Contains("no item", Assert.Throws<CommandFailed>(() => Names.Find("-", Items, i => i, "item")).Message);
    }
}
