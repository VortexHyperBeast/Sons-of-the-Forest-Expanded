using System.Numerics;
using ExpandedCore;
using Xunit;
using Xunit.Abstractions;

/// <summary>Rolling, taking off and landing on ground as it is in the game: the body bumps into the ground as well, and things lie on it.</summary>
public class GyroRollTests
{
    /// <summary>Works like the game's ray and ball: a ball that already touches something does not feel it.</summary>
    private sealed class Rough : IGyroWorld
    {
        public Func<float, float, float> Ground = (_, _) => 0f;

        public GyroFloor Floor(Vector3 wheels)
        {
            const float e = 0.4f;
            var (x, z) = (wheels.X, wheels.Z);
            var normal = Vector3.Normalize(new Vector3(Ground(x - e, z) - Ground(x + e, z), 2f * e, Ground(x, z - e) - Ground(x, z + e)));
            return new(Ground(x, z), normal, false);
        }

        public bool Blocked(Vector3 center, float radius, Vector3 way, out float share, out Vector3 normal)
        {
            (share, normal) = (1f, default);
            var from = Nearest(center);
            if ((center - from).LengthSquared() < radius * radius)
                return false;
            const int steps = 6;
            for (var i = 1; i <= steps; i++)
            {
                var at = center + way * i / steps;
                var point = Nearest(at);
                var off = at - point;
                if (off.LengthSquared() >= radius * radius || Vector3.Dot(off, way) >= 0f)
                    continue;
                (share, normal) = ((i - 1f) / steps, Vector3.Normalize(off));
                return true;
            }

            return false;
        }

        private Vector3 Nearest(Vector3 at)
        {
            var (best, least) = (default(Vector3), float.MaxValue);
            for (var x = -1.2f; x <= 1.21f; x += 0.4f)
            {
                for (var z = -1.2f; z <= 1.21f; z += 0.1f)
                {
                    var point = new Vector3(at.X + x, Math.Min(at.Y, Ground(at.X + x, at.Z + z)), at.Z + z);
                    var far = (point - at).LengthSquared();
                    if (far < least)
                        (best, least) = (point, far);
                }
            }

            return best;
        }
    }

    private readonly ITestOutputHelper _out;
    public GyroRollTests(ITestOutputHelper output) => _out = output;

    private static float Snow(float x, float z, float high) =>
        high * (MathF.Sin(z * 0.9f + x * 0.3f) * 0.5f + MathF.Sin(z * 0.37f - x * 0.5f + 1f) + MathF.Sin(z * 0.13f + 2f) * 2f);

    private static float Log(float z, float at, float high) => MathF.Abs(z - at) < high ? MathF.Sqrt(high * high - (z - at) * (z - at)) : 0f;

    public static readonly Dictionary<string, Func<float, float, float>> Places = new()
    {
        ["flat"] = (_, _) => 0f,
        ["soft snow"] = (x, z) => Snow(x, z, 0.1f),
        ["bumpy snow"] = (x, z) => Snow(x, z, 0.25f),
        ["uphill 15 %"] = (x, z) => z * 0.15f + Snow(x, z, 0.1f),
        ["uphill 30 %"] = (x, z) => z * 0.3f + Snow(x, z, 0.1f),
        ["downhill 15 %"] = (x, z) => z * -0.15f + Snow(x, z, 0.1f),
        ["downhill 35 %"] = (x, z) => z * -0.35f + Snow(x, z, 0.1f),
        ["over a round top"] = (x, z) => 6f - (z - 45f) * (z - 45f) * 0.003f + Snow(x, z, 0.1f),
        ["bank of 25 degrees"] = (_, z) => Math.Clamp(z - 30f, 0f, 20f) * 0.466f,
        ["log of 20 cm"] = (_, z) => Log(z, 18f, 0.2f),
        ["log of 40 cm, slow"] = (_, z) => Log(z, 6f, 0.4f),
        ["log of 40 cm, fast"] = (_, z) => Log(z, 22f, 0.4f),
    };

    /// <summary>Ground, pull, whether it has to be in the air after 8 s.</summary>
    [Theory]
    [InlineData("flat", true)]
    [InlineData("soft snow", true)]
    [InlineData("bumpy snow", true)]
    [InlineData("uphill 15 %", true)]
    [InlineData("uphill 30 %", false)]
    [InlineData("downhill 15 %", true)]
    [InlineData("downhill 35 %", true)]
    [InlineData("over a round top", true)]
    [InlineData("bank of 25 degrees", true)]
    [InlineData("log of 20 cm", true)]
    [InlineData("log of 40 cm, slow", true)]
    [InlineData("log of 40 cm, fast", true)]
    public void Rolls_over_what_the_wheels_can_climb_and_takes_off(string place, bool flies)
    {
        var world = new Rough { Ground = Places[place] };
        var gyro = new GyroFlight(world) { Wind = 0f, Position = new Vector3(0f, world.Ground(0f, 0f), 0f) };
        for (var t = 0f; t < 8f; t += 0.02f)
            gyro.Update(new GyroInput(1f, gyro.Speed > 9f ? 0.45f : 0f, 0f), 0.02f);
        Assert.Equal(100f, gyro.Health);
        Assert.Equal(0f, gyro.TakeRiderDamage());
        if (flies)
            Assert.True(!gyro.OnGround && gyro.Height > 5f, $"height {gyro.Height}, at {gyro.Position}");
    }

    [Theory]
    [InlineData(25f, 0f)]
    [InlineData(12f, 0.4f)]
    [InlineData(40f, 0f)]
    public void Lands_by_itself_on_uneven_ground(float from, float power)
    {
        foreach (var (name, ground) in Places)
        {
            var world = new Rough { Ground = ground };
            var gyro = new GyroFlight(world) { Power = power, Rotor = 1f, Position = new Vector3(0f, ground(0f, -60f) + from, -60f), Velocity = new Vector3(0f, -1f, 20f) };
            for (var t = 0f; t < 60f && !gyro.Resting; t += 0.02f)
                gyro.Update(new GyroInput(gyro.Height < 8f || t > 5f ? -1f : 0f, gyro.Height < 3f ? 0.35f : 0f, 0f), 0.02f);
            Assert.True(gyro.Resting, name);
            Assert.True(gyro.Health > 80f, $"{name}: {gyro.Health}, {gyro.HardestHit} m/s");
            Assert.Equal(0f, gyro.TakeRiderDamage());
        }
    }

    [Theory]
    [InlineData(0.9f)]
    [InlineData(3f)]
    public void Something_high_still_breaks_it_when_it_is_fast(float high)
    {
        var world = new Rough { Ground = (_, z) => z > 40f ? high : 0f };
        var gyro = new GyroFlight(world) { Wind = 0f, Power = 0.2f, Velocity = new Vector3(0f, 0f, 20f) };
        for (var t = 0f; t < 3f; t += 0.02f)
            gyro.Update(default, 0.02f);
        _out.WriteLine($"{gyro.Health} {gyro.HardestHit} {gyro.Position} {gyro.Speed}");
        Assert.InRange(gyro.Health, 0f, 75f);
    }

    [Fact]
    public void A_flight_into_a_mountain_breaks_it()
    {
        var world = new Rough { Ground = (_, z) => Math.Max(0f, z - 40f) };
        var gyro = new GyroFlight(world) { Wind = 0f, Power = 0.57f, Rotor = 1f, Position = new Vector3(0f, 15f, 0f), Velocity = new Vector3(0f, 0f, 24f) };
        for (var t = 0f; t < 4f; t += 0.02f)
            gyro.Update(default, 0.02f);
        Assert.InRange(gyro.Health, 0f, 60f);
    }

    [Theory]
    [InlineData("soft snow")]
    [InlineData("bumpy snow")]
    public void The_test_pilot_flies_a_whole_round_on_uneven_ground(string place)
    {
        var world = new Rough { Ground = Places[place] };
        float? Ground(Vector3 at) => world.Ground(at.X, at.Z);
        var strip = Assert.NotNull(GyroStrip.Find(Vector3.Zero, 100f, Ground, _ => true));
        var pilot = new GyroPilot(strip, Ground);
        var gyro = new GyroFlight(world) { Position = strip.Start, Yaw = strip.Yaw };
        var t = 0f;
        for (; t < 240f && !(pilot.TookOff && gyro.Resting); t += 0.02f)
        {
            if (t > 40f)
                pilot.Land();
            gyro.Update(pilot.Next(gyro), 0.02f);
        }

        Assert.True(pilot.TookOff && gyro.Resting, $"{pilot.Doing} at {gyro.Position}");
        Assert.Equal(100f, gyro.Health);
    }
}
