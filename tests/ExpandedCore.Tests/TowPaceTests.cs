using Xunit;

namespace ExpandedCore.Tests;

public sealed class TowPaceTests
{
    private const double Frame = 1.0 / 60;

    /// <summary>How often the game is asked, and how often the carts are put in their places.</summary>
    private static (int Asked, int Pulled) Run(TowPace pace, double from, double seconds, bool moves, bool near)
    {
        var (asked, pulled) = (0, 0);
        for (var now = from; now < from + seconds; now += Frame)
        {
            if (!pace.Due(now))
                continue;
            asked++;
            if (pace.Pull(moves, near, now))
                pulled++;
        }

        return (asked, pulled);
    }

    [Fact]
    public void A_moving_train_near_a_player_has_every_frame()
    {
        var (asked, pulled) = Run(new TowPace(), 100, 2, true, true);
        Assert.InRange(pulled, 119, 121);
        Assert.Equal(asked, pulled);
    }

    [Fact]
    public void Far_away_ten_times_a_second_is_enough() => Assert.InRange(Run(new TowPace(), 100, 2, true, false).Pulled, 15, 21);

    [Fact]
    public void A_standing_one_settles_and_is_then_only_watched()
    {
        var pace = new TowPace();
        pace.Wake(100);
        Assert.InRange(Run(pace, 100, 1.1, false, true).Pulled, 58, 62);
        Assert.True(pace.Resting);
        var (asked, pulled) = Run(pace, 102, 2, false, true);
        Assert.Equal(0, pulled);
        Assert.InRange(asked, 15, 21);
    }

    [Fact]
    public void It_follows_again_within_a_tenth_of_a_second()
    {
        var pace = new TowPace();
        Run(pace, 100, 3, false, true);
        Assert.InRange(Run(pace, 103, 1, true, true).Pulled, 53, 61);
    }
}
