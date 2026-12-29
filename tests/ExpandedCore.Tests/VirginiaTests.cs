using ExpandedCore;
using Xunit;

namespace ExpandedCore.Tests;

public class VirginiaTests
{
    private static Threat At(float distance, bool aware = true) => new(distance, aware, false, false, false, -1f, 0f, false);

    [Fact]
    public void ShootsWhoAttacksAPlayerBeforeWhoIsNearer()
    {
        var near = VirginiaRules.Score(At(8f) with { AttacksHer = true });
        Assert.True(VirginiaRules.Score(At(15f) with { AttacksPlayer = true }) > near);
        Assert.True(near > VirginiaRules.Score(At(8f)));
    }

    [Theory]
    [InlineData("hold", true)]
    [InlineData("free", false)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("HOLD", null)]
    [InlineData("hold hold", null)]
    public void OnlyKnowsTwoOrders(string text, bool? hold)
    {
        Assert.Equal(hold, VirginiaRules.OrderOf(text));
        if (hold is { } known)
            Assert.Equal(text, VirginiaRules.OrderText(known));
    }

    [Fact]
    public void StartsNoFights()
    {
        Assert.Equal(0f, VirginiaRules.Score(At(25f, aware: false)));
        Assert.True(VirginiaRules.Score(At(10f, aware: false)) > 0f);
        Assert.Equal(0f, VirginiaRules.Score(At(20f) with { Afraid = true }));
        Assert.Equal(0f, VirginiaRules.Score(At(60f) with { AttacksPlayer = true }));
    }

    [Fact]
    public void ProtectsThePlayerOnTheGroundFirst()
    {
        var atDowned = VirginiaRules.Score(At(20f, aware: false) with { ToDowned = 3f });
        Assert.True(atDowned > VirginiaRules.Score(At(5f) with { ToDowned = 24f, AttacksPlayer = true }));
    }

    [Fact]
    public void LooksForAnotherWhenTheLineIsBlocked()
    {
        var blocked = VirginiaRules.Score(At(5f) with { BlockedFor = 3f, Current = true, AttacksPlayer = true });
        Assert.InRange(blocked, 1f, VirginiaRules.Score(At(30f) with { AttacksPlayer = true }));
    }

    [Theory]
    [InlineData(true, true, 5f, VirginiaRules.Shotgun)]
    [InlineData(true, true, 20f, VirginiaRules.Pistol)]
    [InlineData(false, true, 20f, VirginiaRules.Shotgun)]
    [InlineData(false, false, 5f, 0)]
    public void TakesTheBetterGun(bool pistol, bool shotgun, float distance, int gun) => Assert.Equal(gun, VirginiaRules.Gun(pistol, shotgun, distance));

    [Fact]
    public void AimsBetterWithTrustAndWorseFarAway()
    {
        Assert.True(VirginiaRules.HeadChance(4, 10f) > VirginiaRules.HeadChance(0, 10f));
        Assert.True(VirginiaRules.HeadChance(4, 40f) < VirginiaRules.HeadChance(4, 5f));
        Assert.True(VirginiaRules.Spread(4, 20f) < VirginiaRules.Spread(0, 20f));
    }

    [Theory]
    [InlineData("Shoot Pistol", true)]
    [InlineData("FireShotgun", true)]
    [InlineData("Sit At Campfire", false)]
    [InlineData("On_Fire", false)]
    [InlineData("Give Pistol", false)]
    [InlineData("Wander", false)]
    [InlineData(null, false)]
    public void KnowsShootingByItsName(string name, bool shoots) => Assert.Equal(shoots, VirginiaRules.SoundsLikeShooting(name));

    [Theory]
    [InlineData("AimAndFirePistol", VirginiaRules.Pistol)]
    [InlineData("AimAndFireShotgun", VirginiaRules.Shotgun)]
    [InlineData("SleepByFire", 0)]
    [InlineData("", 0)]
    public void KnowsTheGunOfAnAnimation(string name, int gun) => Assert.Equal(gun, VirginiaRules.GunOf(name));

    [Fact]
    public void KnowsWhoStandsInTheLine()
    {
        Assert.Equal(1f, VirginiaRules.DistanceToLine((0, 0, 0), (0, 0, 1), 10f, (1, 0, 5)), 3);
        Assert.Equal(5f, VirginiaRules.DistanceToLine((0, 0, 0), (0, 0, 1), 10f, (0, 0, 15)), 3); // Behind the target.
        Assert.Equal(2f, VirginiaRules.DistanceToLine((0, 0, 0), (0, 0, 1), 10f, (0, 0, -2)), 3); // Behind her.
    }

    [Fact]
    public void GetsUpWhenAPlayerStays()
    {
        var fall = new Fall();
        fall.GoDown(100f);
        Assert.Equal(FallStep.None, fall.Next(101f, true));
        Assert.Equal(FallStep.None, fall.Next(104f, false)); // Went away: from the start.
        Assert.Equal(FallStep.None, fall.Next(105f, true));
        Assert.Equal(FallStep.None, fall.Next(109f, true));
        Assert.Equal(0.8f, fall.Help(109f), 3);
        Assert.Equal(FallStep.HelpedUp, fall.Next(110f, true));
        fall.GetUp();
        Assert.Equal(FallStep.None, fall.Next(500f, true));
    }

    [Fact]
    public void GetsUpAloneAfterThreeMinutes()
    {
        var fall = new Fall();
        fall.GoDown(0f);
        Assert.Equal(FallStep.None, fall.Next(179f, false));
        Assert.Equal(FallStep.UpAlone, fall.Next(180f, false));
    }

    [Theory]
    [InlineData(true, 60f)]
    [InlineData(false, 60f, 12f)] // One is here already.
    [InlineData(false, 90f)]
    [InlineData(false)]
    public void FeelsEnemiesOnlyBeforeTheyAreHere(bool uneasy, params float[] distances) => Assert.Equal(uneasy, VirginiaRules.IsUneasy(distances));

    [Fact]
    public void EveryFallCostsHealthUntilTheNextDay()
    {
        var fall = new Fall();
        fall.NewDay(3);
        for (var i = 0; i < 3; i++)
        {
            fall.GoDown(i);
            fall.GoDown(i); // Only once.
            fall.GetUp();
        }

        Assert.Equal(0.5f, fall.MaxFactor);
        var loaded = new Fall();
        loaded.Read(fall.ToString());
        Assert.Equal((3, 3), (loaded.Day, loaded.FallsToday));
        loaded.GoDown(0f, again: true);
        Assert.Equal(3, loaded.FallsToday);
        loaded.NewDay(4);
        Assert.Equal(1f, loaded.MaxFactor);
        loaded.Read("nonsense");
        Assert.Equal(4, loaded.Day);
    }

    [Fact]
    public void DiesOnlyAfterSeveralHitsOnTheGround()
    {
        var hits = new LastHits();
        hits.Fell(100f);
        Assert.False(hits.Hit(101f, false)); // Still what brought her down.
        Assert.True(hits.Hit(103f, false));
        Assert.False(hits.Hit(103.1f, false)); // The other pellets.
        Assert.False(hits.Hit(104f, true)); // In a fight.
        Assert.True(hits.Hit(105f, false));
        Assert.True(hits.Hit(106f, false));
        Assert.True(hits.Count < LastHits.Needed);
        Assert.True(hits.Hit(107f, false));
        Assert.Equal(LastHits.Needed, hits.Count);
    }

    [Fact]
    public void StrayHitsAreForgotten()
    {
        var hits = new LastHits();
        hits.Fell(0f);
        for (var i = 1; i < 10; i++)
            Assert.True(hits.Hit(i * 11f, false));
        Assert.Equal(1, hits.Count);
        hits.Hit(100f, false);
        hits.Fell(200f);
        Assert.Equal(0, hits.Count);
    }

    [Fact]
    public void MeasuresTheTimeBetweenShots()
    {
        var pace = new ShotPace();
        pace.Shot(10f, 1, 9f, false);
        pace.Shot(10.6f, 1, 9f, false);
        Assert.True(pace.IsFast(0.9f, 1.3f));
        pace.Shot(20.5f, 2, 20f, false); // Nobody was there before.
        Assert.True(pace.IsFast(0.9f, 1.3f));
        pace.Reset();
        Assert.False(pace.IsFast(0.9f, 1.3f));
        pace.Shot(30f, 1, 29.5f, false);
        pace.Shot(32f, 1, 29.5f, false);
        Assert.False(pace.IsFast(0.9f, 1.3f));
    }

    [Theory]
    [InlineData(60f, 50f, 85f, true)]
    [InlineData(60f, 50f, 10f, false)]
    [InlineData(60f, 59f, 85f, false)]
    [InlineData(50f, 60f, 85f, false)]
    public void FeelsWhoComesInAnger(float before, float distance, float anger, bool comes) => Assert.Equal(comes, VirginiaRules.Comes(before, distance, anger));

    [Fact]
    public void FeelsNobodySeenForTheFirstTime() => Assert.False(VirginiaRules.Comes(null, 50f, 85f));

    [Fact]
    public void TakesAnotherEnemyWhenOneIsHidden()
    {
        var hidden = new Threat(8f, true, false, true, false, -1f, 0.6f, true);
        var free = new Threat(20f, true, false, false, false, -1f, 0f, false);
        Assert.True(VirginiaRules.Score(free) > VirginiaRules.Score(hidden));
    }

    [Fact]
    public void ShootsFasterTheMoreSheLikesThePlayers()
    {
        foreach (var shotgun in new[] { false, true })
        {
            var last = float.MaxValue;
            for (var liking = 0f; liking <= VirginiaRules.FullTrust; liking += 0.05f)
            {
                var wait = VirginiaRules.ShotWait(shotgun, liking) + VirginiaRules.TargetWait(liking);
                Assert.True(wait < last);
                last = wait;
            }
        }

        Assert.Equal(1f, VirginiaRules.ShotWait(false, -1f), 3);
        Assert.Equal(2.4f, VirginiaRules.TargetWait(float.NaN), 3);
        Assert.Equal(0f, VirginiaRules.TargetWait(1f), 3);
        Assert.Equal(0.2f, VirginiaRules.ShotWait(false, 1f), 3);
    }

    [Theory]
    [InlineData(false, Magazines.Pistol)]
    [InlineData(true, Magazines.Shotgun)]
    public void ReloadsWhenEmpty(bool shotgun, int size)
    {
        var guns = new Magazines();
        for (var i = 1; i < size; i++)
            Assert.False(guns.Shot(shotgun, i));
        Assert.True(guns.Shot(shotgun, size));
        Assert.True(guns.IsLoading(size + 2f));
        Assert.False(guns.IsLoading(size + 3.1f));
        Assert.False(guns.Shot(shotgun, size + 4f));
    }

    [Fact]
    public void FillsHerGunsWhenNobodyIsThere()
    {
        var guns = new Magazines();
        for (var i = 1; i < Magazines.Pistol; i++)
            guns.Shot(false, i);
        guns.Shot(true, 9f); // The other gun counts for itself.
        guns.Fill();
        Assert.False(guns.Shot(false, 20f));
        Assert.False(guns.IsLoading(20f));
    }

    [Fact]
    public void ReloadingIsNoSlowShot()
    {
        var pace = new ShotPace();
        pace.Shot(10f, 1, 9f, false);
        pace.Shot(11.1f, 1, 9f, false);
        pace.Break();
        pace.Shot(14f, 1, 9f, false);
        pace.Shot(22f, 2, 19.5f, false);
        Assert.True(pace.IsSlow(0.95f, 2f));
        Assert.Contains("(1 times)", pace.ToString());
    }

    [Theory]
    [InlineData(true, 8f, false)]
    [InlineData(true, 20f, true)]
    [InlineData(false, 20f, false)]
    [InlineData(false, 3f, true)]
    public void KnowsTheWrongGun(bool shotgun, float distance, bool wrong) => Assert.Equal(wrong, VirginiaRules.IsWrongGun(shotgun, distance));
}
