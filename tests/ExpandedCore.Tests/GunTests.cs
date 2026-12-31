using Xunit;

namespace ExpandedCore.Tests;

public sealed class GunTests
{
    /// <summary>Shots until dead. Armour is gone after the first one.</summary>
    private static int Shots(Gun gun, Victim victim, bool armoured = false, Zone zone = Zone.Body, float distance = 5f)
    {
        var health = 1f;
        for (var shots = 1; shots < 100; shots++)
        {
            health -= GunRules.Share(gun, zone, victim, armoured && shots == 1, distance);
            if (health <= 0f)
                return shots;
        }

        return 100;
    }

    [Theory]
    [InlineData(Gun.Bullet, 2, 4)]
    [InlineData(Gun.HeavyBullet, 1, 2)]
    [InlineData(Gun.Buckshot, 1, 2)]
    [InlineData(Gun.Slug, 1, 2)]
    [InlineData(Gun.Assault, 1, 2)]
    public void Body_shots_and_one_more_with_armour(Gun gun, int regular, int big)
    {
        Assert.Equal(regular, Shots(gun, Victim.Cannibal));
        Assert.Equal(big, Shots(gun, Victim.BigCannibal));
        Assert.Equal(regular + 1, Shots(gun, Victim.Cannibal, armoured: true));
        Assert.InRange(Shots(gun, Victim.BigCannibal, armoured: true), big, big + 1);
    }

    [Theory]
    [InlineData(Victim.Cannibal)]
    [InlineData(Victim.BigCannibal)]
    [InlineData(Victim.SmallMutant)]
    public void One_headshot_kills_with_every_gun_also_with_a_helmet(Victim victim)
    {
        foreach (var gun in new[] { Gun.Bullet, Gun.HeavyBullet, Gun.Buckshot, Gun.Slug, Gun.Assault })
        foreach (var distance in new[] { 1f, 100f })
            Assert.Equal(1, Shots(gun, victim, armoured: true, Zone.Head, distance));
    }

    [Fact]
    public void The_ak_is_the_best_of_the_rifles()
    {
        foreach (var victim in new[] { Victim.Cannibal, Victim.BigCannibal, Victim.SmallMutant })
        foreach (var zone in new[] { Zone.Body, Zone.Arm, Zone.Leg })
        foreach (var armoured in new[] { false, true })
            Assert.True(GunRules.Share(Gun.Assault, zone, victim, armoured, 50f) > GunRules.Share(Gun.HeavyBullet, zone, victim, armoured, 50f));
        Assert.True(GunRules.Share(Gun.Assault, Zone.Head, Victim.BigMutant, false, 50f) > GunRules.Share(Gun.HeavyBullet, Zone.Head, Victim.BigMutant, false, 50f));
    }

    [Fact]
    public void Big_mutants_survive_a_headshot_and_bosses_are_left_to_the_game()
    {
        Assert.InRange(Shots(Gun.HeavyBullet, Victim.BigMutant, zone: Zone.Head), 2, 5);
        Assert.Equal(0f, GunRules.Share(Gun.HeavyBullet, Zone.Body, Victim.BigMutant, false, 5f));
        Assert.Equal(0f, GunRules.Share(Gun.HeavyBullet, Zone.Head, Victim.Boss, false, 5f));
        Assert.Equal(0f, GunRules.Share(Gun.HeavyBullet, Zone.Head, Victim.Other, false, 5f));
    }

    [Fact]
    public void Shotguns_fade_with_distance_and_legs_take_less()
    {
        Assert.True(Shots(Gun.Buckshot, Victim.Cannibal, distance: 20f) > 1);
        Assert.True(Shots(Gun.Buckshot, Victim.Cannibal, distance: 60f) > 4);
        Assert.Equal(1, Shots(Gun.Slug, Victim.Cannibal, distance: 60f));
        Assert.True(Shots(Gun.HeavyBullet, Victim.Cannibal, zone: Zone.Leg) > 1);
    }

    [Fact]
    public void One_leg_shot_never_kills_somebody_healthy_whatever_the_game_makes_of_it()
    {
        foreach (var gun in new[] { Gun.Bullet, Gun.HeavyBullet, Gun.Buckshot, Gun.Slug })
        foreach (var victim in new[] { Victim.Cannibal, Victim.BigCannibal, Victim.SmallMutant })
            Assert.InRange(GunRules.Damage(GunRules.Share(gun, Zone.Leg, victim, false, 2f), Zone.Leg, false, 500f, 100f), 1f, 60f);
        Assert.Equal(70f, GunRules.Damage(0.55f, Zone.Body, false, 70f, 100f));
        Assert.Equal(55f, GunRules.Damage(0.55f, Zone.Body, false, 35f, 100f), 3);
        Assert.Equal(13f, GunRules.Damage(0.13f, Zone.Arm, true, 138f, 100f), 3); // Measured: not in a fight, five times the damage.
    }

    [Theory]
    [InlineData("Combat", true)]
    [InlineData("OnTree", false)]
    [InlineData("WallWalking", false)]
    [InlineData("Dying", false)]
    [InlineData(null, false)]
    public void Nobody_falls_in_a_tree(string state, bool falls) => Assert.Equal(falls, GunRules.CanFall(state));

    [Theory]
    [InlineData("guns3", "guns3", "PASS")]
    [InlineData("guns3", "guns2", "FAIL the note")]
    [InlineData("guns3", null, "FAIL the note")]
    [InlineData("guns3", "guns4", "FAIL too late")]
    [InlineData("guns3", "help4", "FAIL the note")]
    [InlineData("guns9", "guns10", "FAIL too late")]
    [InlineData("done", "help4", "FAIL the note")]
    public void A_guest_does_not_wait_for_what_is_over(string wanted, string now, string answer) => Assert.StartsWith(answer, TestNotes.Expect(wanted, now));

    [Theory]
    [InlineData("Head", Zone.Head)]
    [InlineData("LeftHeadJnt", Zone.Head)]
    [InlineData("LeftArm", Zone.Arm)]
    [InlineData("RightLeg", Zone.Leg)]
    [InlineData("ChestArmour", Zone.Body)]
    [InlineData("Armor", Zone.Body)]
    [InlineData("Chest", Zone.Body)]
    [InlineData(null, Zone.Body)]
    public void Zones_come_from_the_names(string name, Zone zone) => Assert.Equal(zone, GunRules.ZoneOf(name));

    [Fact]
    public void The_first_name_that_says_something_counts()
    {
        Assert.Equal(Zone.Head, GunRules.ZoneOf("ArmourPiece", "HeadJnt", "LeftLeg"));
        Assert.Equal(Zone.Leg, GunRules.ZoneOf("", "LeftLeg", "Head"));
    }

    [Fact]
    public void Only_guns_are_guns()
    {
        Assert.Equal(Gun.Bullet, GunRules.GunOf(1, 1));
        Assert.Equal(Gun.Slug, GunRules.GunOf(1, 7));
        Assert.Equal(Gun.None, GunRules.GunOf(1, 2)); // Arrow.
        Assert.Equal(Gun.None, GunRules.GunOf(1, 4)); // Stun gun.
        Assert.Equal(Gun.None, GunRules.GunOf(2, 1)); // An axe.
    }

    [Fact]
    public void A_blast_counts_once_and_the_next_one_again()
    {
        var blasts = new Blasts();
        Assert.Equal(0.5f, blasts.Add(1, 9, 0.5f, 10f));
        Assert.Equal(0f, blasts.Add(1, 9, 0.5f, 10.1f));
        Assert.Equal(0.5f, blasts.Add(1, 9, 1f, 10.1f), 3);
        Assert.Equal(0.5f, blasts.Add(1, 8, 0.5f, 10.1f)); // Another player.
        Assert.Equal(0.5f, blasts.Add(2, 9, 0.5f, 10.1f)); // Another victim.
        Assert.Equal(0.5f, blasts.Add(1, 9, 0.5f, 11f));
    }
}
