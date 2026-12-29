using System.Numerics;
using ExpandedCore;
using Xunit;

public class GyroFlightTests
{
    private sealed class Plain : IGyroWorld
    {
        public bool Water;
        public Func<Vector3, float> Ground = _ => 0f;
        public float WallAt = float.MaxValue;

        public GyroFloor Floor(Vector3 wheels) => new(Ground(wheels), Vector3.UnitY, Water);

        public bool Blocked(Vector3 center, float radius, Vector3 way, out float share, out Vector3 normal)
        {
            (share, normal) = (1f, -Vector3.UnitZ);
            if (center.Z + way.Z + radius < WallAt || way.Z <= 0f)
                return false;
            share = Math.Clamp((WallAt - radius - center.Z) / way.Z, 0f, 1f);
            return true;
        }
    }

    private static readonly GyroInput Nothing = default;

    private static void Run(GyroFlight gyro, GyroInput input, float seconds, Action look = null)
    {
        for (var t = 0f; t < seconds; t += 1f / 50f)
        {
            gyro.Update(input, 1f / 50f);
            look?.Invoke();
        }
    }

    private static GyroFlight Flying(Plain world, float height = 80f, float power = 0.57f)
    {
        var gyro = new GyroFlight(world) { Wind = 0f, Power = power, Rotor = 1f, Position = new Vector3(0f, height, 0f), Velocity = new Vector3(0f, 0f, 24f) };
        return gyro;
    }

    [Fact]
    public void Takes_off_after_a_run_up_and_not_on_the_spot()
    {
        var gyro = new GyroFlight(new Plain()) { Wind = 0f };
        Run(gyro, new GyroInput(1f, 0f, 0f), 1f);
        Assert.True(gyro.OnGround);
        var left = 0f;
        for (var t = 0f; t < 20f && left == 0f; t += 0.02f)
        {
            gyro.Update(new GyroInput(1f, 0.5f, 0f), 0.02f);
            if (!gyro.OnGround)
                left = gyro.Position.Z;
        }

        Assert.InRange(left, 15f, 90f);
        Run(gyro, new GyroInput(0f, 0.2f, 0f), 8f);
        Assert.InRange(gyro.Height, 10f, 150f);
        Assert.Equal(100f, gyro.Health);
    }

    [Fact]
    public void Holds_its_height_with_a_bit_more_than_half_power()
    {
        var gyro = Flying(new Plain());
        Run(gyro, Nothing, 30f);
        Assert.InRange(gyro.Speed, 18f, 28f);
        Assert.InRange(gyro.Velocity.Y, -1f, 1f);
    }

    [Fact]
    public void Full_power_climbs_and_never_gets_absurdly_fast()
    {
        var gyro = Flying(new Plain(), power: 1f);
        var fastest = 0f;
        Run(gyro, Nothing, 20f, () => fastest = Math.Max(fastest, gyro.Speed));
        Assert.True(gyro.Velocity.Y > 2f, $"{gyro.Velocity}");
        Assert.InRange(fastest, 24f, 40f);
    }

    [Theory]
    [InlineData(0f, 5f)]
    [InlineData(0.4f, 4f)]
    [InlineData(1f, 2f)]
    public void Without_power_it_glides_down_and_can_be_landed(float flare, float from)
    {
        var gyro = Flying(new Plain(), 100f, 0f);
        Run(gyro, Nothing, 10f);
        Assert.InRange(gyro.Velocity.Y, -5.4f, -2f);
        while (gyro.Position.Y > from)
            gyro.Update(Nothing, 0.02f);
        Run(gyro, new GyroInput(0f, flare, 0f), 15f);
        Assert.True(gyro.OnGround);
        Assert.Equal(100f, gyro.Health);
        Assert.True(gyro.Resting);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void Cannot_stand_in_the_air(float nose)
    {
        var gyro = Flying(new Plain(), 120f, 1f);
        var slowestHeld = float.MaxValue;
        Run(gyro, new GyroInput(0f, nose, 0f), 20f, () =>
        {
            if (gyro.Velocity.Y > -0.5f)
                slowestHeld = Math.Min(slowestHeld, gyro.Speed);
        });
        Assert.True(slowestHeld > 6f, $"{slowestHeld}");
    }

    [Fact]
    public void Turns_to_the_right_and_keeps_most_of_its_height()
    {
        var gyro = Flying(new Plain(), 100f, 0.7f);
        Run(gyro, new GyroInput(0f, 0f, 1f), 2f);
        Assert.InRange(gyro.Yaw, 10f, 120f);
        Assert.True(gyro.Velocity.X > 3f);
        Run(gyro, new GyroInput(0f, 0f, 1f), 10f);
        Assert.InRange(gyro.Position.Y, 70f, 140f);
    }

    [Fact]
    public void Stays_under_the_ceiling()
    {
        var gyro = Flying(new Plain(), 200f, 1f);
        var highest = 0f;
        Run(gyro, new GyroInput(0f, 0.5f, 0f), 60f, () => highest = Math.Max(highest, gyro.Height));
        Assert.InRange(highest, 200f, GyroFlight.Ceiling + 15f);
    }

    [Fact]
    public void Cannot_leave_the_island()
    {
        var gyro = Flying(new Plain(), 100f, 1f);
        gyro.Position = new Vector3(0f, 100f, 1800f);
        var farthest = 0f;
        Run(gyro, new GyroInput(0f, 0f, 0f), 120f, () => farthest = Math.Max(farthest, gyro.Position.Length()));
        Assert.InRange(farthest, 1900f, GyroFlight.Edge + 350f);
    }

    [Fact]
    public void A_wall_stops_and_breaks_it_but_a_slow_bump_does_not()
    {
        var world = new Plain { WallAt = 40f };
        var gyro = Flying(world);
        Run(gyro, Nothing, 4f);
        Assert.True(gyro.Position.Z < 40f);
        Assert.Equal(0f, gyro.Health);
        Assert.InRange(gyro.TakeRiderDamage(), 40f, 120f);
        Assert.Equal(0f, gyro.TakeRiderDamage());

        var slow = new GyroFlight(world) { Wind = 0f, Position = new Vector3(0f, 0f, 34f), Velocity = new Vector3(0f, 0f, 3f) };
        slow.Update(Nothing, 0.02f);
        Run(slow, Nothing, 3f);
        Assert.Equal(100f, slow.Health);
        Assert.Equal(0f, slow.TakeRiderDamage());
    }

    [Fact]
    public void Broken_it_has_no_power_but_still_comes_down_softly()
    {
        var gyro = Flying(new Plain(), 60f);
        gyro.Health = 0f;
        Run(gyro, new GyroInput(1f, 0f, 0f), 40f);
        Assert.Equal(0f, gyro.Power);
        Assert.True(gyro.OnGround);
        Assert.Equal(0f, gyro.TakeRiderDamage());
    }

    [Fact]
    public void Starts_from_water_and_floats()
    {
        var gyro = new GyroFlight(new Plain { Water = true }) { Wind = 0f };
        Run(gyro, Nothing, 1f);
        Assert.True(gyro.OnWater);
        Run(gyro, new GyroInput(1f, 0.5f, 0f), 20f);
        Assert.False(gyro.OnGround);
    }

    [Fact]
    public void Falls_from_the_sky_only_as_fast_as_the_rotor_lets_it()
    {
        // The pilot jumped off on the way up.
        var gyro = new GyroFlight(new Plain()) { Wind = 0f, Rotor = 0.6f, Position = new Vector3(0f, 150f, 0f) };
        var fastest = 0f;
        Run(gyro, Nothing, 60f, () => fastest = Math.Min(fastest, gyro.Velocity.Y));
        Assert.InRange(fastest, -12f, -3f);
        Assert.True(gyro.Resting);
    }

    [Fact]
    public void The_same_flight_at_any_frame_rate()
    {
        var ends = new[] { 30, 60, 144 }.Select(rate =>
        {
            var gyro = Flying(new Plain(), 100f, 0.8f);
            for (var i = 0; i < rate * 10; i++)
                gyro.Update(new GyroInput(0f, 0.2f, 0.3f), 1f / rate);
            return gyro.Position;
        }).ToList();
        Assert.True(Vector3.Distance(ends[0], ends[1]) < 8f && Vector3.Distance(ends[1], ends[2]) < 8f, string.Join(" ", ends));
    }

    [Fact]
    public void Follows_a_slope_and_stays_parked_on_it()
    {
        var gyro = new GyroFlight(new Plain { Ground = p => p.Z * 0.1f }) { Wind = 0f };
        Run(gyro, new GyroInput(0.5f, 0f, 0f), 2f);
        Assert.True(gyro.OnGround);
        Assert.InRange(gyro.Position.Y - gyro.Position.Z * 0.1f, -0.05f, 0.3f);
        Run(gyro, new GyroInput(-1f, 0f, 0f), 20f);
        Assert.True(gyro.Resting);
    }

    [Fact]
    public void Broken_input_does_no_harm()
    {
        var gyro = Flying(new Plain());
        gyro.Update(new GyroInput(float.NaN, float.PositiveInfinity, 50f), 5f);
        Assert.True(float.IsFinite(gyro.Position.Length()));
        Assert.InRange(gyro.Power, 0f, 1f);
    }

    [Fact]
    public void Axes_point_where_they_should()
    {
        var (forward, up, right) = GyroFlight.Axes(90f, 10f, 0f);
        Assert.True(forward.X > 0.9f && forward.Y > 0.1f);
        Assert.True(up.Y > 0.9f && up.X < 0f);
        Assert.True(right.Z < -0.9f);
        Assert.True(GyroFlight.Axes(0f, 0f, 20f).Up.X > 0.3f);
        Assert.InRange(MathF.Abs(Vector3.Dot(forward, up)) + MathF.Abs(Vector3.Dot(up, right)), 0f, 0.001f);
    }
}

public class GyroBookTests
{
    private readonly GyroBook _book = new();
    private readonly List<(string Net, int Item, int Count)> _returned = new();

    public GyroBookTests() => _book.Returned += (net, items) => _returned.AddRange(items.Select(i => (net, i.Item, i.Count)));

    private Gyro Site()
    {
        Assert.Null(_book.Do("host", GyroBook.AskSpot(new Vector3(-1000f, 90f, 120f), 30f)));
        Assert.Null(_book.Do("host", GyroBook.AskFound()));
        Assert.Null(_book.Do("host", GyroBook.AskPlace(new Vector3(10f, 5f, -20f), 90f)));
        return _book.Gyros[1];
    }

    private Gyro Finished()
    {
        var gyro = Site();
        for (var m = 0; m < GyroBook.Materials.Count; m++)
        {
            for (var i = 0; i < GyroBook.Materials[m].Count; i++)
                Assert.Null(_book.Do("host", GyroBook.AskAdd(1, m, "a1")));
        }

        return gyro;
    }

    [Fact]
    public void Nothing_is_built_without_the_blueprint()
    {
        Assert.NotNull(_book.Do("host", GyroBook.AskFound()));
        Assert.NotNull(_book.Do("host", GyroBook.AskPlace(Vector3.Zero, 0f)));
        Assert.Empty(_book.Gyros);
    }

    [Fact]
    public void Is_finished_with_the_last_material_and_gives_back_what_is_too_much()
    {
        var gyro = Finished();
        Assert.True(gyro.Built);
        Assert.Equal(1f, gyro.Progress);
        Assert.Empty(_returned);
        Assert.NotNull(_book.Do("guest 2", GyroBook.AskAdd(1, 0, "b2")));
        Assert.NotNull(_book.Do("guest 2", GyroBook.AskAdd(7, 6, "b2")));
        Assert.Equal(new[] { ("b2", 392, 1), ("b2", 504, 1) }, _returned);
    }

    [Fact]
    public void Two_seats_one_each()
    {
        var gyro = Finished();
        Assert.Null(_book.Do("host", GyroBook.AskSit(1, 0, "a1")));
        Assert.NotNull(_book.Do("guest 2", GyroBook.AskSit(1, 0, "b2")));
        Assert.NotNull(_book.Do("host", GyroBook.AskSit(1, 1, "a1")));
        Assert.Null(_book.Do("guest 2", GyroBook.AskSit(1, 1, "b2")));
        Assert.NotNull(_book.Do("guest 3", GyroBook.AskLeave(1)));
        Assert.NotNull(_book.Do("host", GyroBook.AskRemove(1, "a1")));
        Assert.Null(_book.Do("host", GyroBook.AskLeave(1)));
        Assert.Equal(-1, gyro.SeatOf("a1"));
        _book.FreeSeats(rider => rider.Net == "b2");
        Assert.True(gyro.Empty);
    }

    [Fact]
    public void Not_entered_while_it_flies_alone()
    {
        var gyro = Finished();
        _book.Moved(gyro, new GyroPose(new Vector3(1f, 50f, 1f), 10f, 0f, 0f, 0f, 1f), 80f, true);
        Assert.NotNull(_book.Do("host", GyroBook.AskSit(1, 0, "a1")));
        Assert.NotNull(_book.Do("host", GyroBook.AskRemove(1, "a1")));
    }

    [Fact]
    public void Taken_down_everything_comes_back()
    {
        Finished();
        Assert.Null(_book.Do("host", GyroBook.AskRemove(1, "a1")));
        Assert.Empty(_book.Gyros);
        Assert.Equal(GyroBook.Materials.Select(m => ("a1", m.Item, m.Count)), _returned);
    }

    [Fact]
    public void Tape_repairs_until_it_is_whole()
    {
        var gyro = Finished();
        gyro.Health = 40f;
        for (var i = 0; i < 3; i++)
            Assert.Null(_book.Do("host", GyroBook.AskRepair(1, "a1")));
        Assert.Equal(100f, gyro.Health);
        Assert.NotNull(_book.Do("host", GyroBook.AskRepair(1, "a1")));
        Assert.Equal(("a1", 419, 1), Assert.Single(_returned));
    }

    [Fact]
    public void Comes_back_from_the_world_without_its_riders()
    {
        var gyro = Finished();
        Assert.Null(_book.Do("host", GyroBook.AskSit(1, 0, "a1")));
        _book.Moved(gyro, new GyroPose(new Vector3(-1.25f, 50.5f, 1f), -170f, 0f, 0f, 1f, 1f), 62f, true);
        Assert.Null(_book.Do("host", GyroBook.AskPlace(new Vector3(3f, 3f, 3f), 0f)));

        var again = new GyroBook();
        Assert.Equal(0, again.Load(_book.Save()));
        Assert.True(again.BlueprintFound);
        Assert.Equal(_book.Spot, again.Spot);
        Assert.Equal(2, again.Gyros.Count);
        var first = again.Gyros[1];
        Assert.True(first.Built && first.Empty && !first.Moving);
        Assert.Equal(new Vector3(-1.25f, 50.5f, 1f), first.Position);
        Assert.Equal(62f, first.Health);
        Assert.False(again.Gyros[2].Built);
    }

    [Fact]
    public void What_guests_see_is_what_the_host_has()
    {
        var gyro = Finished();
        Assert.Null(_book.Do("guest 2", GyroBook.AskSit(1, 1, "b2")));
        var seen = Gyro.Read(1, gyro.Write(withRiders: true));
        Assert.Equal(1, seen.SeatOf("b2"));
        Assert.Equal(gyro.Have, seen.Have);
    }

    [Theory]
    [InlineData("")]
    [InlineData("place|NaN|0|0|0")]
    [InlineData("place|0|0|99999|0")]
    [InlineData("place|1|2|3")]
    [InlineData("add|1|99|a1")]
    [InlineData("add|1|-1|a1")]
    [InlineData("sit|1|2|a1")]
    [InlineData("sit|1|0|x;y")]
    [InlineData("sit|1|0|")]
    [InlineData("remove|1")]
    [InlineData("leave|zzz")]
    [InlineData("nonsense|1|2|3|4|5|6")]
    public void Nonsense_changes_nothing(string request)
    {
        Finished();
        var before = _book.Save();
        Assert.NotNull(_book.Do("guest 9", request));
        Assert.Equal(before, _book.Save());
    }

    [Fact]
    public void Broken_lines_in_the_world_are_left_out()
    {
        Finished();
        var again = new GyroBook();
        Assert.Equal(3, again.Load("site;1;2\nblueprint;found;x\n" + _book.Save() + "\nbuilt;0;0;0;0;500;1,1;rests;;;0;0"));
        Assert.Single(again.Gyros);
        Assert.True(again.BlueprintFound);
    }
}

public class GyroStreamTests
{
    private static GyroPacket Packet(float time, float z, float yaw = 0f, bool rests = false) =>
        new(3, time, new GyroPose(new Vector3(1f, 2f, z), yaw, 5f, -20f, 0.5f, 1f), new Vector3(0f, 0f, 20f), 75f, rests);

    [Fact]
    public void Survives_the_trip()
    {
        Assert.True(GyroPacket.TryRead(Packet(12.5f, 300f, 179f, true).Write(), out var packet));
        Assert.Equal((3, 12.5f, true), (packet.Id, packet.Time, packet.Rests));
        Assert.Equal(300f, packet.Pose.Position.Z);
        Assert.Equal(-20f, packet.Pose.Bank, 0.02f);
        Assert.Equal(20f, packet.Velocity.Z, 0.02f);
        Assert.Equal(75f, packet.Health, 0.5f);
        Assert.False(GyroPacket.TryRead(new byte[5], out _));
        Assert.False(GyroPacket.TryRead(Packet(1f, float.NaN).Write(), out _));
    }

    [Fact]
    public void Moves_evenly_although_messages_come_late_mixed_up_and_not_at_all()
    {
        var buffer = new GyroBuffer();
        var random = new Random(3);
        var coming = Enumerable.Range(0, 150).Where(_ => random.NextDouble() > 0.1)
            .Select(i => (Packet: Packet(i / 15f, i / 15f * 20f), At: 1000f + i / 15f + 0.05f + (float)random.NextDouble() * 0.05f)).OrderBy(p => p.At).ToList();
        float? last = null;
        for (var now = 1001f; now < 1009f; now += 1f / 60f)
        {
            foreach (var p in coming.Where(p => p.At <= now).ToList())
            {
                buffer.Add(p.Packet, p.At);
                coming.Remove(p);
            }

            var z = buffer.At(now).Position.Z;
            if (last != null)
                Assert.InRange(z - last.Value, 0.1f, 0.7f); // 0.33 would be perfect.
            last = z;
        }
    }

    [Fact]
    public void Turns_the_short_way_and_does_not_fly_on_for_ever()
    {
        var buffer = new GyroBuffer();
        buffer.Add(Packet(1f, 0f, 170f), 1f);
        buffer.Add(Packet(2f, 20f, -170f), 2f);
        Assert.Equal(180f, Math.Abs(buffer.At(1.5f + GyroBuffer.Delay).Yaw), 0.1f);
        Assert.InRange(buffer.At(60f).Position.Z, 20f, 30f);
        buffer.Add(Packet(2.1f, 21f, rests: true), 2.1f);
        Assert.Equal(21f, buffer.At(60f).Position.Z);
        // Somebody else flies now, with another clock.
        buffer.Add(Packet(900f, 500f), 61f);
        Assert.Equal(500f, buffer.At(61f).Position.Z);
    }
}

public class GyroLookTests
{
    [Fact]
    public void Sounds_repeat_without_a_click()
    {
        foreach (var wave in new[] { EngineSound.Engine(), EngineSound.Rotor() })
        {
            var samples = Enumerable.Range(0, EngineSound.Rate).Select(i => (int)BitConverter.ToInt16(wave, 44 + i * 2)).ToArray();
            Assert.InRange(samples.Max(Math.Abs), 8000, 30000);
            var steps = samples.Skip(1).Zip(samples, (a, b) => Math.Abs(a - b)).OrderBy(d => d).ToList();
            Assert.True(Math.Abs(samples[0] - samples[^1]) <= steps[^1]);
        }
    }

    [Fact]
    public void Every_side_of_the_model_looks_outward()
    {
        foreach (var part in GyroShape.Parts)
        {
            var mesh = part.Mesh;
            for (var i = 0; i < mesh.Triangles.Count; i += 3)
            {
                var (a, b, c) = (mesh.Triangles[i], mesh.Triangles[i + 1], mesh.Triangles[i + 2]);
                var side = Vector3.Cross(mesh.Points[b] - mesh.Points[a], mesh.Points[c] - mesh.Points[a]);
                Assert.True(Vector3.Dot(side, mesh.Normals[a]) > 0f, $"{part.Paint} {i}");
                Assert.InRange(mesh.Normals[a].Length(), 0.99f, 1.01f);
            }
        }
    }

    [Fact]
    public void The_whole_is_the_sum_of_what_is_built_and_what_is_missing()
    {
        var all = GyroShape.Join(GyroPiece.Body, null, 0f, 1f);
        foreach (var share in new[] { 0f, 0.3f, 0.77f, 1f })
            Assert.Equal(all.Points.Count, GyroShape.Join(GyroPiece.Body, null, 0f, share).Points.Count + GyroShape.Join(GyroPiece.Body, null, share, 1f).Points.Count);
        Assert.InRange(all.Points.Count, 1000, 8000);
        Assert.InRange(all.Points.Min(p => p.Y), -0.01f, 0.05f);
    }
}

public class GyroPilotTests
{
    private sealed class Hills : IGyroWorld
    {
        public float Rise;
        public float At(Vector3 p) => 100f + p.X * Rise + MathF.Sin(p.X / 90f) * MathF.Cos(p.Z / 110f) * 9f * Math.Clamp(Rise * 20f, 0f, 1f);

        public GyroFloor Floor(Vector3 wheels)
        {
            var (dx, dz) = (At(wheels + Vector3.UnitX) - At(wheels), At(wheels + Vector3.UnitZ) - At(wheels));
            return new GyroFloor(At(wheels), Vector3.Normalize(new Vector3(-dx, 1f, -dz)), false);
        }

        public bool Blocked(Vector3 center, float radius, Vector3 way, out float share, out Vector3 normal)
        {
            (share, normal) = (1f, default);
            return false;
        }
    }

    [Theory]
    [InlineData(0f, 0f, 1f)]
    [InlineData(0f, 1f, 5f)]
    [InlineData(0.03f, 1f, 1f)]
    [InlineData(0.06f, 1f, 20f)]
    [InlineData(0.06f, 1f, 47f)]
    public void Takes_off_goes_around_and_lands_on_the_strip(float rise, float wind, float roundFor)
    {
        var world = new Hills { Rise = rise };
        var strip = GyroStrip.Find(new Vector3(30f, 0f, 50f), 250f, p => world.At(p), _ => true);
        Assert.NotNull(strip);
        var pilot = new GyroPilot(strip.Value, p => world.At(p));
        var gyro = new GyroFlight(world) { Wind = wind, Position = strip.Value.Start, Yaw = strip.Value.Yaw };
        var time = 0f;
        for (; time < 25f && !pilot.TookOff; time += 0.03f)
            gyro.Update(pilot.Next(gyro), 0.03f);
        Assert.True(pilot.TookOff, $"{gyro.Pose}");
        for (var t = 0f; t < roundFor; t += 0.03f)
            gyro.Update(pilot.Next(gyro), 0.03f);
        Assert.False(gyro.OnGround);
        pilot.Land();
        for (time = 0f; time < 150f && !gyro.Resting; time += 0.03f)
            gyro.Update(pilot.Next(gyro), 0.03f);
        var off = gyro.Position - strip.Value.Start;
        Assert.True(gyro.Resting, $"{pilot.Doing} {gyro.Pose}, off {off}, speed {gyro.Speed}");
        Assert.True(gyro.Health == 100f, $"health {gyro.Health}, {off}");
        Assert.InRange(Vector3.Dot(off, strip.Value.Ahead), -30f, GyroStrip.Length + 25f);
        Assert.InRange((off - strip.Value.Ahead * Vector3.Dot(off, strip.Value.Ahead)).Length(), 0f, 15f);
    }

    [Fact]
    public void Finds_no_strip_on_a_steep_slope_or_on_water()
    {
        Assert.Null(GyroStrip.Find(Vector3.Zero, 100f, p => p.X * 0.5f + p.Z * 0.5f, _ => true));
        Assert.Null(GyroStrip.Find(Vector3.Zero, 100f, _ => null, _ => true));
        Assert.Null(GyroStrip.Find(Vector3.Zero, 100f, _ => 5f, _ => false));
    }
}
