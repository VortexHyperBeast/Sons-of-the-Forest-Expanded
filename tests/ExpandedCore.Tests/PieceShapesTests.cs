using System.Numerics;
using Xunit;

namespace ExpandedCore.Tests;

public class PieceShapesTests
{
    private const float Plank = 0.1875f;

    private static readonly long Key = RepairPlan.Key(4, 3);

    private static List<PieceShapes.Part> Floor(params float[] slots) =>
        slots.Select(s => new PieceShapes.Part(new Vector3(-499f + s * Plank, 93.25f, 679f), Quaternion.CreateFromYawPitchRoll(0.3f, 0.1f, 0f))).ToList();

    [Fact]
    public void Planks_the_game_put_on_the_place_of_their_neighbour_get_back()
    {
        var shapes = new PieceShapes();
        shapes.Remember(Key, Floor(0, 1, 2, 3));
        var now = Floor(0, 2, 2, 1);
        var before = shapes.Take(Key, now);
        Assert.Equal(Floor(0, 1, 2, 3), before);
        Assert.Equal(new[] { true, false, true, false }, now.Zip(before, PieceShapes.Same));
        Assert.Null(shapes.Take(Key, now));
    }

    [Fact]
    public void A_piece_somebody_rebuilt_is_left_alone()
    {
        var shapes = new PieceShapes();
        shapes.Remember(Key, Floor(0, 1, 2));
        Assert.Null(shapes.Take(Key, Floor(0, 1)));
        shapes.Remember(Key, Floor(0, 1, 2));
        Assert.Null(shapes.Take(Key, Floor(0, 1, 20)));
        Assert.Null(shapes.Take(Key + 1, Floor(0, 1, 2)));
    }

    [Fact]
    public void Shapes_survive_saving_without_the_destroyed_pieces()
    {
        var shapes = new PieceShapes();
        shapes.Remember(Key, Floor(0, 1, 2));
        shapes.Remember(Key + 1, Floor(5));
        var again = new PieceShapes();
        again.Load(shapes.Save(k => k == Key));
        Assert.Equal(1, again.Count);
        var now = Floor(0, 1, 2);
        Assert.All(now.Zip(again.Take(Key, now), PieceShapes.Same), Assert.True);
    }

    [Fact]
    public void What_was_bent_since_the_start_counts_more_than_the_save()
    {
        var old = new PieceShapes();
        old.Remember(Key, Floor(7));
        var shapes = new PieceShapes();
        shapes.Remember(Key, Floor(1));
        shapes.Load(old.Save(_ => true));
        Assert.Equal(Floor(1), shapes.Take(Key, Floor(1)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1|")]
    [InlineData("2|5:0,0,0,0,0,0,1")]
    [InlineData("1|x:0,0,0,0,0,0,1;5:0,0,0;6:0,0,NaN,0,0,0,1;7;8:")]
    public void Damaged_text_is_no_problem(string text)
    {
        var shapes = new PieceShapes();
        shapes.Load(text);
        Assert.Equal(0, shapes.Count);
    }
}
