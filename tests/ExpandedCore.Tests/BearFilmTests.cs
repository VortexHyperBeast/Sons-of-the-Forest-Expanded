using System.Numerics;
using Xunit;

namespace ExpandedCore.Tests;

public class BearFilmTests
{
    /// <summary>Walks along x. One paw is on the ground at a time and stays there, unless it slides.</summary>
    private static List<BearFilm.Shot> Walk(Func<int, float> speed, float slides)
    {
        var shots = new List<BearFilm.Shot>();
        var (x, paw) = (0f, 0f);
        for (var i = 0; i < 300; i++)
        {
            x += speed(i) / 60f;
            paw += slides / 60f;
            shots.Add(new BearFilm.Shot { Seconds = 1f / 60f, Place = new Vector3(x, 0f, 0f), Does = "Walk", Paws = new[] { new Vector3(paw, 0f, 0f), new Vector3(x, 0.3f, 0f) } });
        }

        return shots;
    }

    [Fact]
    public void An_even_walk_is_smooth() => Assert.True(BearFilm.Judge(Walk(_ => 1.6f, 0.1f)).Good);

    [Fact]
    public void Sliding_paws_are_not() => Assert.False(BearFilm.Judge(Walk(_ => 1.6f, 1.2f)).Good);

    [Fact]
    public void Neither_is_a_stutter() => Assert.False(BearFilm.Judge(Walk(i => i % 4 == 0 ? 3.2f : 1.2f, 0.1f)).Good);

    [Fact]
    public void A_bear_that_stands_proves_nothing() => Assert.False(BearFilm.Judge(Walk(_ => 0f, 0f)).Good);
}
