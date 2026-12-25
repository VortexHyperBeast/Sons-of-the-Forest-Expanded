using ExpandedMenus.Storm;
using Xunit;

public class StormTests
{
    private static IEnumerable<double> Moments => Enumerable.Range(0, 60).Select(i => i * 7.37).Append(65.04).Append(100000.3).Append(1e7);

    [Theory]
    [InlineData(1.25f)]
    [InlineData(1.6f)]
    [InlineData(16 / 9f)]
    [InlineData(21 / 9f)]
    [InlineData(32 / 9f)]
    public void EveryPictureIsWhole(float aspect)
    {
        var picture = new Picture();
        foreach (var t in Moments)
        {
            picture.Draw(t, aspect, true);
            foreach (var layer in picture.Layers)
            {
                Assert.All(layer.At.Take(layer.Points), p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y), $"{layer.Name} at {t}"));
                Assert.All(layer.Uv.Take(layer.Points), p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y), $"{layer.Name} at {t}"));
                Assert.DoesNotContain(layer.Corners, c => c < 0 || c >= layer.At.Length);
                Assert.True(layer.Fixed || layer.Points < layer.At.Length || layer.Name is "Sky" or "Mist" or "Rain", $"{layer.Name} is full at {t}");
                Assert.True(layer.At.Length < 65000);
            }
            // The menu is on the left: the helicopter stays right of the middle of the list and inside the picture.
            var (middle, wide) = picture.Craft;
            Assert.InRange(middle.X, -0.05f, aspect / 2);
            Assert.InRange(middle.Y, -0.3f, 0.45f);
            Assert.InRange(wide, 0.2f, 1.1f);
        }
    }

    [Fact]
    public void TheSeaCoversTheLowerPart()
    {
        var picture = new Picture();
        foreach (var t in Moments)
        {
            picture.Draw(t, 16 / 9f, true);
            var sea = picture.Layers.Single(l => l.Name == "Sea");
            Assert.InRange(sea.At.Min(p => p.Y), -5f, -0.5f);
            Assert.InRange(sea.At.Max(p => p.X), 0.88f, 2);
        }
    }

    [Fact]
    public void FlashesAreFarApart()
    {
        // At most two flashes for one strike, and seconds to the next strike.
        for (var n = 0; n < 5000; n++)
            Assert.True(Lightning.Begins(n + 1) - Lightning.Begins(n) - Lightning.Lasts > 2, $"strike {n}");
        for (var n = 0; n < 200; n++)
        {
            int peaks = 0;
            float before = 0, last = 0;
            for (var t = Lightning.Begins(n) - 0.1; t < Lightning.Begins(n) + Lightning.Lasts + 0.1; t += 0.004)
            {
                var light = Lightning.At(t).Light;
                if (last > before && last > light)
                    peaks++;
                (before, last) = (last, light);
            }
            Assert.InRange(peaks, 1, 2);
        }
    }

    [Fact]
    public void WithoutLightningNothingFlashes()
    {
        var picture = new Picture();
        picture.Draw(65.04, 16 / 9f, false);
        Assert.Equal(0, picture.Layers.Single(l => l.Name == "Bolt").Used);
    }

    [Fact]
    public void CloudsFitTogetherAtTheEdges()
    {
        var cloud = Noise.Cloud();
        for (var i = 0; i < Noise.Size; i++)
        {
            Assert.True(Math.Abs(cloud[i * Noise.Size] - cloud[i * Noise.Size + Noise.Size - 1]) < 60);
            Assert.True(Math.Abs(cloud[i] - cloud[(Noise.Size - 1) * Noise.Size + i]) < 60);
        }
    }

    [Fact]
    public void EveryPartOfTheHelicopterIsClosed()
    {
        // Without gaps the edges of a hull have a neighbour. Only the flat openings of the tail rotor lie on another part.
        var model = new HelicopterModel();
        Assert.InRange(model.Beside.Count(b => b < 0), 0, 40);
        Assert.Equal(model.Points.Count, model.Normals.Count);
    }
}
