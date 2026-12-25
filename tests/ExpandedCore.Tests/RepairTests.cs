using ExpandedCore;
using Xunit;

public sealed class RepairTests
{
    private const float GameStep = 0.2f;

    /// <summary>A few pieces, each resting on the one before it, repaired as the game does it: a fixed step, and never before the one below is whole.</summary>
    private sealed class Tower
    {
        public readonly float[] Missing;
        private readonly RepairPlan _plan = new();
        private readonly float _step;

        public Tower(float step, params float[] missing) => (_step, Missing) = (step, missing);

        public bool Whole => Missing.All(m => m <= 0f);

        public void Look(float hours, int fullHours)
        {
            _plan.Pass(Enumerable.Range(0, Missing.Length).Where(i => Missing[i] > 0f).ToDictionary(i => (long)i, i => Missing[i]), hours, fullHours);
            for (var again = true; again;)
            {
                again = false;
                // From the top, so that the order is the worst one.
                for (var i = Missing.Length - 1; i >= 0; i--)
                {
                    if (Missing[i] <= 0f || !_plan.Due(i, Missing[i]))
                        continue;
                    var before = Missing[i];
                    if (i == 0 || Missing[i - 1] <= 0f)
                        Missing[i] = Math.Max(0f, before - _step);
                    again |= _plan.Repaired(i, before, Missing[i]);
                }
            }
        }
    }

    [Theory]
    [InlineData(6, GameStep)]
    [InlineData(8, GameStep)]
    [InlineData(12, GameStep)]
    [InlineData(8, 0.05f)] // The game may give another step than expected.
    [InlineData(8, 0.5f)]
    public void The_worst_damage_is_gone_after_the_set_hours_and_not_long_before(int hours, float step)
    {
        var tower = new Tower(step, 0.99f, 0.99f, 0.99f, 0.99f);
        tower.Look(0f, hours);
        const float look = 0.1f;
        var passed = 0f;
        for (; !tower.Whole && passed < 50f; passed += look)
            tower.Look(look, hours);
        Assert.InRange(passed, hours * 0.95f, hours + 2 * look);
    }

    [Fact]
    public void Half_the_damage_takes_half_the_time()
    {
        var wall = new Tower(GameStep, 0.5f);
        wall.Look(0f, 8);
        wall.Look(3.9f, 8);
        Assert.False(wall.Whole);
        wall.Look(0.2f, 8);
        Assert.True(wall.Whole);
    }

    [Fact]
    public void Sleeping_counts_in_one_go()
    {
        var tower = new Tower(GameStep, 0.9f, 0.9f, 0.9f);
        tower.Look(0f, 8);
        tower.Look(8f, 8);
        Assert.True(tower.Whole);
    }

    [Fact]
    public void Nothing_happens_at_once_or_when_the_clock_is_set_back()
    {
        var wall = new Tower(GameStep, 0.9f);
        wall.Look(100f, 6); // Damage that is new now has not waited yet.
        wall.Look(-5f, 6);
        Assert.Equal(0.9f, wall.Missing[0]);
    }

    [Fact]
    public void Saved_waiting_time_comes_back()
    {
        var plan = new RepairPlan();
        var missing = new Dictionary<long, float> { [RepairPlan.Key(7, uint.MaxValue)] = 0.8f, [RepairPlan.Key(8, 1)] = 0.8f };
        plan.Pass(missing, 0f, 8);
        plan.Pass(missing, 1f, 8);
        var again = RepairPlan.Load(plan.Save());
        Assert.Equal(2, again.Count);
        Assert.All(missing.Keys, k => Assert.Equal(0.125f, again.CreditOf(k), 3));
        again.Pass(new Dictionary<long, float>(), 1f, 8);
        Assert.Equal(0, again.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2|1:0.5")]
    [InlineData("1|x:0.5,3:NaN,4:-1,5:9,6")]
    public void Damaged_text_is_no_problem(string text) => Assert.Equal(0, RepairPlan.Load(text).Count);

    [Fact]
    public void Only_the_base_itself_is_repaired()
    {
        Assert.All(new[] { "PilarStructure", "RockFloorStructure", "WallStructure", "DoorStructure", "StairsStructure", "DefensiveWallStructure" }, k => Assert.True(RepairPlan.IsBase(k)));
        Assert.All(new[] { "FireStructure", "TarpStructure", "StakeStructure", "EffigyStructure", "FurnitureStructure", "SomethingNew" }, k => Assert.False(RepairPlan.IsBase(k)));
    }
}
