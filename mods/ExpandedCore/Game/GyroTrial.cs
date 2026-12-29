using System.Diagnostics;
using Endnight.Environment;
using Sons.Physics;
using TheForest.Utils;
using UnityEngine;
using Numerics = System.Numerics;

namespace ExpandedCore;

/// <summary>For tests on the host: a whole flight without hands, and a view of it that is worth a picture.</summary>
internal sealed partial class Gyros
{
    private const float StripKnownAfter = 3f;

    private static GyroPilot _pilot;
    private static GyroStrip? _strip;
    private static float _stripSince;
    private static readonly List<Vector3> BadStrips = new();
    private static (string At, float Until)? _look;

    private static void ForgetTrial()
    {
        (_pilot, _strip, _look) = (null, null, null);
        BadStrips.Clear();
    }

    private static float? TerrainAt(Numerics.Vector3 at)
    {
        if (at.X * at.X + at.Z * at.Z > 1800f * 1800f)
            return null;
        return TerrainUtilities.GetTerrainHeight(at.ToUnity());
    }

    /// <summary>A finished, whole and empty one stands next to the player, whatever happened before.</summary>
    private static string Ready()
    {
        if (!Host || _readFrom == null)
            return "FAIL only the host, in a world that is loaded";
        (_pilot, _test, _look) = (null, null, null);
        if (GyroRide.Riding && _ridden != null)
            GetOff(_ridden, tell: true);
        var me = LocalPlayer.Transform;
        var ground = GyroSolid.Ground(me.position + Vector3.up).Height;
        if (me.position.y > ground + 3f)
            PutPlayer(new Vector3(me.position.x, ground + 0.3f, me.position.z), me.rotation);
        var (at, yaw, problem) = FreePlace();
        if (Book.Gyros.Count == 0)
        {
            if (!Book.BlueprintFound)
            {
                Book.Do(HostName, GyroBook.AskSpot(me.position.ToPlain(), 0f));
                Book.Do(HostName, GyroBook.AskFound());
            }

            var refused = Book.Do(HostName, GyroBook.AskPlace(at.ToPlain(), yaw));
            if (refused != null)
                return $"FAIL {refused}";
        }

        var gyro = Book.Gyros.Values.First();
        for (var i = 0; i < gyro.Have.Length; i++)
            gyro.Have[i] = GyroBook.Materials[i].Count;
        gyro.Built = true;
        gyro.Health = GyroFlight.FullHealth;
        (gyro.Seats[0], gyro.Seats[1]) = (null, null);
        Put(gyro, at.ToPlain(), yaw);
        return $"PASS number {gyro.Id} stands here{(problem == null ? "" : $", but: {problem}")}";
    }

    private static (Vector3 At, float Yaw, string Problem) FreePlace()
    {
        var found = GyroPlacer.Place();
        // A tree or a slope ahead must not end the test of everything that follows.
        for (var aside = 30f; found.Problem != null && aside < 360f; aside += 30f)
            found = GyroPlacer.Place(aside);
        return found;
    }

    private static void Put(Gyro gyro, Numerics.Vector3 at, float yaw)
    {
        (gyro.Position, gyro.Yaw, gyro.Nose, gyro.Bank, gyro.Moving) = (at, yaw, 0f, 0f, false);
        Session.State.Set(SharedName + Text(gyro.Id), gyro.Write(withRiders: true));
        if (!Views.TryGetValue(gyro.Id, out var view))
            return;
        view.Buffer.Clear();
        (view.Mine, view.Falling, view.Pose, view.Velocity, view.Health) = (false, false, RestPose(gyro), default, gyro.Health);
        view.Flight = null;
        _changed = true;
    }

    private static void PutPlayer(Vector3 at, Quaternion facing)
    {
        LocalPlayer.SetPositionAndRotation(at, facing, false);
        LocalPlayer.Rigidbody.velocity = Vector3.zero;
    }

    /// <summary>Asked again and again: finds even ground, brings both there, and passes once the trees there are loaded and none is in the way.</summary>
    private static string Runway(View view)
    {
        if (!Host || !view.Data.Built || !view.Data.Empty || view.Moves || !Book.Gyros.TryGetValue(view.Data.Id, out var gyro))
            return "FAIL only the host, and only with an empty one that is parked";
        var now = Time.realtimeSinceStartup;
        if (_strip is { } strip)
        {
            if (now < _stripSince + StripKnownAfter)
                return "FAIL waits for the trees there";
            var there = (view.Pose.Position - strip.Start).Length() < 5f;
            if (IsFree(strip) && there)
                return FormattableString.Invariant($"PASS at {strip.Start.X:0} {strip.Start.Y:0} {strip.Start.Z:0}, towards {strip.Yaw:0}, how bad {strip.Cost:0.0}");
            if (there)
                BadStrips.Add(strip.Start.ToUnity());
            _strip = null;
        }

        var clock = Stopwatch.StartNew();
        var me = LocalPlayer.Transform.position.ToPlain();
        _strip = GyroStrip.Find(me, 300f, TerrainAt, IsFree) ?? GyroStrip.Find(me, 700f, TerrainAt, IsFree);
        if (_strip is not { } found)
            return $"FAIL no even ground near, looked for {clock.ElapsedMilliseconds} ms";
        _stripSince = now;
        Put(gyro, found.Start, found.Yaw);
        var turn = Quaternion.Euler(0f, found.Yaw, 0f);
        PutPlayer(OnGround(found.Start.ToUnity() + turn * Vector3.left * 4f), turn);
        return $"FAIL found one in {clock.ElapsedMilliseconds} ms, waits for the trees there";
    }

    private static Vector3 OnGround(Vector3 at) => at with { y = TerrainUtilities.GetTerrainHeight(at) + 0.3f };

    private static bool IsFree(GyroStrip strip)
    {
        var start = strip.Start.ToUnity();
        if (BadStrips.Any(b => (b - start).sqrMagnitude < 20f * 20f))
            return false;
        var ahead = strip.Ahead.ToUnity();
        for (var way = 0f; way <= GyroStrip.Length; way += 26f)
        {
            if (WaterUtilities.WorldPositionDepthInWater(OnGround(start + ahead * way), false) > 0f)
                return false;
        }

        // On the ground, up at its end, and down to its beginning.
        var last = start + Vector3.up * 2.2f;
        for (var way = 13f; way <= GyroStrip.Length + 60f; way += 13f)
        {
            var next = OnGround(start + ahead * way) + Vector3.up * (1.9f + Math.Max(0f, way - 70f) * 0.12f);
            if (GyroSolid.Hits(last, next))
                return false;
            last = next;
        }

        return !GyroSolid.Hits(start + Vector3.up * 4f, start - ahead * 60f + Vector3.up * (4f + 60f * GyroPilot.Slope));
    }

    private static string TakeOff()
    {
        if (!GyroRide.Riding || _seat != Gyro.Pilot || _strip is not { } strip)
            return "FAIL first \"runway\", then \"sit fly\"";
        _test = null;
        _pilot = new GyroPilot(strip, TerrainAt);
        return "PASS full power";
    }

    private static string Land()
    {
        if (_pilot == null)
            return "FAIL nobody flies by himself";
        _pilot.Land();
        return "PASS on the way back";
    }

    /// <summary>If it did not find back: right behind the strip and low, from there it only has to glide down.</summary>
    private static string Home(View view)
    {
        if (!view.Moves)
            return "PASS it is down already";
        if (!view.Mine || !GyroRide.Riding || _strip is not { } strip)
            return "FAIL not on the pilot's seat";
        _pilot = null;
        _test = (Time.realtimeSinceStartup + 60f, new GyroInput(-1f, 0f, 0f));
        view.Flight.Take(new GyroPose(strip.Start - strip.Ahead * 60f + Numerics.Vector3.UnitY * 16f, strip.Yaw, 0f, 0f, 0.2f, 1f), strip.Ahead * 18f);
        return "PASS put behind the strip, this was no landing from a whole flight";
    }

    /// <summary>To the side of it, so that a picture shows all of it.</summary>
    private static string Stand(View view, float away)
    {
        if (GyroRide.Riding)
            return "FAIL not from a seat";
        var middle = view.Position + Vector3.up * 1.3f;
        for (var i = 0; i < 12; i++)
        {
            var at = OnGround(view.Position + view.Pose.Turn() * Quaternion.Euler(0f, 40f + i * 30f, 0f) * Vector3.forward * away);
            if (Mathf.Abs(at.y - view.Position.y) > 2f || GyroSolid.Hits(at + Vector3.up * 1.7f, Vector3.MoveTowards(middle, at, 3.5f)))
                continue;
            PutPlayer(at, Quaternion.LookRotation((middle - at) with { y = 0f }));
            _look = ("gyro", Time.realtimeSinceStartup + 20f);
            return "PASS looks at it";
        }

        return "FAIL no place to stand";
    }

    private static string Look(string at, float seconds)
    {
        if (at is not ("gyro" or "ahead" or "down"))
            return $"FAIL {Usage}";
        _look = (at, Time.realtimeSinceStartup + seconds);
        return $"PASS looks {at}";
    }

    /// <summary>In every frame, after everything has moved.</summary>
    private static void KeepLooking(float now)
    {
        if (_look is not { } look)
            return;
        var view = _ridden ?? Views.Values.FirstOrDefault();
        if (now > look.Until || view == null)
        {
            _look = null;
            return;
        }

        var turn = view.Pose.Turn();
        PlayerView.Stare(look.At switch
        {
            "gyro" => view.Position + Vector3.up * 1.3f,
            "ahead" => LocalPlayer.MainCamTr.position + turn * new Vector3(0f, -5f, 20f),
            _ => LocalPlayer.MainCamTr.position + turn * new Vector3(2f, -12f, 14f),
        });
        PlayerView.Turn();
    }
}
