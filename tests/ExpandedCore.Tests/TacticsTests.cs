using ExpandedCore;
using Xunit;

public sealed class TacticsTests
{
    private static Fighter Him(int id, float x, float z, int target = 0, Role role = Role.Free, float since = 0f, bool afraid = false) => new(id, x, z, target, role, since, afraid);
    private static Foe Player(int id, float x, float z, bool down = false, bool known = true) => new(id, x, z, down, known, 0f, 1f);

    [Theory]
    [InlineData("LungeAttack", Move.Attack)]
    [InlineData("RunToRunAttack", Move.Attack)]
    [InlineData("MaleAttackMelee", Move.Attack)]
    [InlineData("WalkToAttack", Move.Attack)]
    [InlineData("KickAttack", Move.Attack)]
    [InlineData("MoveToAttackStructure", Move.Other)]
    [InlineData("AttackStructure", Move.Other)]
    [InlineData("DodgeAndCounter", Move.Other)]
    [InlineData("HitProjectile", Move.Other)]
    [InlineData("ThrowSpear", Move.Other)]
    [InlineData("FlankTargetRunWait", Move.Flank)]
    [InlineData("CircleTargetLeft", Move.Flank)]
    [InlineData("TauntFullBody", Move.Taunt)]
    [InlineData("TauntMuddy", Move.Other)]
    [InlineData("WalkToStopFar", Move.Closer)]
    [InlineData("HoldPositionShort", Move.Wait)]
    [InlineData("BackAwayScared", Move.Other)]
    [InlineData("FleeFromStimuli", Move.Flee)]
    [InlineData("RunBack_10m", Move.Flee)]
    [InlineData("RunToHelpFight", Move.Charge)]
    [InlineData(null, Move.Other)]
    public void Names_of_the_game(string name, Move move) => Assert.Equal(move, Moves.Of(name));

    [Fact]
    public void They_split_between_players()
    {
        var plan = Tactics.Plan(Enumerable.Range(1, 4).Select(i => Him(i, i, 10)).ToList(), new[] { Player(1, 0, 0), Player(2, 12, 0) }, Cunning.Smart);
        Assert.Equal(2, plan.Values.Count(o => o.Target == 1));
        Assert.Equal(2, plan.Values.Count(o => o.Target == 2));
    }

    [Fact]
    public void Whoever_is_alone_is_the_better_target()
    {
        var foes = new[] { Player(1, 0, 0), Player(2, 4, 0), Player(3, 40, 0) };
        // In the middle, a little nearer to the two.
        Assert.Equal(3, Tactics.Plan(new[] { Him(1, 19, 0) }, foes, Cunning.Normal)[1].Target);
    }

    [Fact]
    public void Nobody_knows_what_nobody_sees()
    {
        var plan = Tactics.Plan(new[] { Him(1, 5, 0) }, new[] { Player(1, 0, 0, known: false), Player(2, 30, 0) }, Cunning.Brutal);
        Assert.Equal(2, plan[1].Target);
        Assert.Equal(new Order(0, Role.Free), Tactics.Plan(new[] { Him(1, 5, 0) }, new[] { Player(1, 0, 0, known: false) }, Cunning.Brutal)[1]);
    }

    [Fact]
    public void Somebody_on_the_ground_is_bait()
    {
        var foes = new[] { Player(1, 0, 0, down: true), Player(2, 6, 0), Player(3, 0, 14) };
        Assert.Equal(2, Tactics.Plan(new[] { Him(1, -6, 6) }, foes, Cunning.Smart)[1].Target);
        // Alone with him they still know where he is.
        Assert.Equal(1, Tactics.Plan(new[] { Him(1, 5, 0) }, new[] { foes[0] }, Cunning.Smart)[1].Target);
    }

    [Theory]
    [InlineData(Cunning.Normal, 1, 2)]
    [InlineData(Cunning.Smart, 1, 2)]
    [InlineData(Cunning.Brutal, 1, 4)]
    public void Only_a_few_attack_at_once(Cunning level, int players, int most)
    {
        var plan = Tactics.Plan(Enumerable.Range(1, 8).Select(i => Him(i, i, 5)).ToList(), Enumerable.Range(1, players).Select(i => Player(i, 0, 0)).ToList(), level);
        Assert.Equal(most, plan.Values.Count(o => o.Role == Role.Attack));
        Assert.Equal(1, plan.Values.Count(o => o.Role == Role.Distract));
        Assert.Equal(8 - most - 1, plan.Values.Count(o => o.Role == Role.Flank));
    }

    [Fact]
    public void Two_at_once_for_each_player() =>
        Assert.Equal(new[] { 2, 2, 2, 2 }, Enumerable.Range(1, 4).Select(n => Tactics.AttackersPerPlayer(Cunning.Smart, n)));

    [Fact]
    public void One_against_one_attacks() =>
        Assert.Equal(new Order(1, Role.Attack), Tactics.Plan(new[] { Him(7, 9, 0) }, new[] { Player(1, 0, 0) }, Cunning.Normal)[7]);

    [Fact]
    public void Turns_change_and_the_one_behind_goes_first()
    {
        var foes = new[] { Player(1, 0, 0) };
        var fighters = new[] { Him(1, 0, 4, 1, Role.Attack, 3), Him(2, 1, 4, 1, Role.Attack, 9), Him(3, 0, 6, 1, Role.Flank, 5), Him(4, 0, -6, 1, Role.Flank, 5) };
        var plan = Tactics.Plan(fighters, foes, Cunning.Normal);
        Assert.Equal(Role.Attack, plan[1].Role);
        Assert.Equal(Role.Attack, plan[4].Role);
        Assert.NotEqual(Role.Attack, plan[2].Role);
        Assert.NotEqual(Role.Attack, plan[3].Role);
        // Nobody waits: nobody has to stop.
        Assert.All(Tactics.Plan(fighters.Take(2).ToList(), foes, Cunning.Normal).Values, o => Assert.Equal(Role.Attack, o.Role));
    }

    [Fact]
    public void Attackers_are_never_more_than_allowed_over_time()
    {
        var foes = new[] { Player(1, 0, 0) };
        var fighters = Enumerable.Range(1, 6).Select(i => Him(i, i, 5)).ToList();
        var had = new HashSet<int>();
        for (var t = 0; t < 100; t++)
        {
            var plan = Tactics.Plan(fighters, foes, Cunning.Smart);
            Assert.Equal(2, plan.Values.Count(o => o.Role == Role.Attack));
            had.UnionWith(plan.Where(p => p.Value.Role == Role.Attack).Select(p => p.Key));
            fighters = fighters.Select(f => f with { Target = plan[f.Id].Target, Role = plan[f.Id].Role, Since = plan[f.Id].Role == f.Role ? f.Since + 0.5f : 0f }).ToList();
        }

        Assert.Equal(6, had.Count);
    }

    [Fact]
    public void Afraid_and_retreating_ones_are_no_attackers()
    {
        var plan = Tactics.Plan(new[] { Him(1, 3, 0, afraid: true), Him(2, 3, 0, 1, Role.Retreat), Him(3, 5, 0) }, new[] { Player(1, 0, 0) }, Cunning.Smart);
        Assert.Equal(Role.Free, plan[1].Role);
        Assert.Equal(Role.Retreat, plan[2].Role);
        Assert.Equal(Role.Attack, plan[3].Role);
    }

    [Fact]
    public void Off_changes_nothing()
    {
        Assert.All(Tactics.Plan(new[] { Him(1, 3, 0), Him(2, 3, 0) }, new[] { Player(1, 0, 0) }, Cunning.Off).Values, o => Assert.Equal(Role.Free, o.Role));
        Assert.Equal(0, Tactics.Reinforcements(Cunning.Off, 4) + Tactics.Helpers(Cunning.Off, 4));
        Assert.Equal(0, Tactics.Reinforcements(Cunning.Brutal, 1));
    }

    [Fact]
    public void More_players_more_of_them()
    {
        Assert.Equal(new[] { 0, 1, 2, 3 }, Enumerable.Range(1, 4).Select(n => Tactics.Reinforcements(Cunning.Smart, n)));
        Assert.Equal(Cunning.Brutal, Tactics.Parse("brutal"));
        Assert.Equal(Cunning.Smart, Tactics.Parse("7"));
    }

    [Fact]
    public void What_becomes_of_an_action()
    {
        Assert.Contains(Move.Attack, Tactics.Wanted(Role.Attack, Move.Wait, 5, true, true));
        Assert.Empty(Tactics.Wanted(Role.Attack, Move.Wait, 5, true, false));
        Assert.Empty(Tactics.Wanted(Role.Attack, Move.Attack, 5, true, true));
        Assert.NotEmpty(Tactics.Wanted(Role.Attack, Move.Attack, 5, false, false)); // The wrong player.
        Assert.Equal(Move.Flank, Tactics.Wanted(Role.Flank, Move.Attack, 8, true, true)[0]);
        Assert.Empty(Tactics.Wanted(Role.Flank, Move.Attack, 2, true, true)); // Defends himself.
        Assert.Equal(Move.Flee, Tactics.Wanted(Role.Retreat, Move.Notice, 8, true, true)[0]);
        Assert.All(new[] { Role.Free, Role.Attack, Role.Flank, Role.Distract, Role.Return }, r => Assert.Empty(Tactics.Wanted(r, Move.Other, 5, false, true)));
    }

    [Theory]
    [InlineData(Move.Attack, 0f, true)]
    [InlineData(Move.Charge, 0f, true)]
    [InlineData(Move.Flank, 50f, true)]
    [InlineData(Move.Flank, 14f, false)]
    [InlineData(Move.Wait, 90f, false)]
    [InlineData(Move.Notice, 90f, false)]
    public void A_fight_begins_when_they_attack_or_chase_not_when_they_are_curious(Move move, float anger, bool begins) =>
        Assert.Equal(begins, Tactics.Begins(move, anger));

    [Fact]
    public void Warming_up_changes_nothing_and_does_not_fail() => Tactics.Warm();

    [Theory]
    [InlineData(70f, 5f, Role.Return)] // Too far away to see anybody, but on his way.
    [InlineData(70f, 60f, Role.Free)] // Never gets there.
    [InlineData(10f, 5f, Role.Return)]
    public void Whoever_was_called_keeps_coming_from_far_away(float metres, float since, Role expected)
    {
        var foes = new[] { new Foe(1, 0f, 0f, false, false, 0f, 1f) };
        if (metres < Tactics.Reach)
            foes[0] = foes[0] with { Known = true };
        var order = Tactics.Plan(new[] { new Fighter(5, metres, 0f, 1, Role.Return, since, false) }, foes, Cunning.Smart)[5];
        Assert.Equal(expected, order.Role);
    }

    [Fact]
    public void Somebody_on_his_way_takes_no_turn_from_those_who_are_there()
    {
        var foes = new[] { new Foe(1, 0f, 0f, false, true, 0f, 1f) };
        var fighters = new List<Fighter> { new(9, 60f, 0f, 1, Role.Return, 2f, false) };
        for (var i = 1; i <= 2; i++)
            fighters.Add(new Fighter(i, i, 5f, 1, Role.Attack, 1f, false));
        var orders = Tactics.Plan(fighters, foes, Cunning.Smart);
        Assert.Equal(2, orders.Values.Count(o => o.Role == Role.Attack));
        Assert.Equal(new Order(1, Role.Return), orders[9]);
    }
}
