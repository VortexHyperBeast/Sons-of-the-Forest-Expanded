using System.Reflection;
using HarmonyLib;
using Sons.Gameplay;
using Sons.Gameplay.Swimming;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Rivers carry logs faster, and logs do not jump out of them. The speed and the way are decided by <see cref="RiverRules"/>.
/// Each log is moved only by the PC that owns it (in a multiplayer game mostly the host), the others get its place from the game as always.
/// The sea and lakes stay as they are: there the water has no direction.
/// </summary>
internal sealed class RiverLogs : IFeature
{
    private const int LogId = 78;
    private const int ChecksPerFrame = 12;
    private const int MostAtOnce = 24;
    private const float LookEvery = 0.3f;
    private const float LookAhead = 3f;
    private const float LookAside = 2.5f;

    public static readonly Type[] GameTypes = { typeof(FloatController), typeof(Sons.Physics.WaterLevelSensor), typeof(PickUp), typeof(BoltEntity), typeof(Rigidbody), typeof(Sons.Items.Core.ItemData), typeof(Endnight.Environment.TerrainUtilities) };

    private sealed class Floating
    {
        public FloatController Body;
        public PickUp PickUp;
        public Rigidbody Physics;
        public Sons.Physics.WaterLevelSensor Water;
        public bool Looked;
        public bool IsLog;
        public bool InRiver;
        public float Last;
        public RiverRules Rules = new();
        public IntPtr StreamOf; // The water it was in at the last look.
        public Vector3 Stream; // Down that river, zero in a lake.

        // For tests.
        public Vector3 From;
        public float Since;
        public float Highest;
        public float Pace; // Speed over about a second, so that a bump does not count.
        public float Best;
        public float NextLook;
    }

    private static readonly SafeMode Safe = new();
    private static readonly Dictionary<IntPtr, Floating> Known = new();
    private static readonly List<Floating> All = new();
    private static readonly List<Floating> Swimming = new();
    private static bool _patched;
    private static int _cursor;
    private static readonly List<string> Ended = new(); // Only tests: trips that are over, and why.
    private static float _bestEnded;
    private static float _furthestEnded;
    private static bool _watching; // Only tests: logs are followed also when the rivers are as in the game.

    public string Name => "river logs";
    public float Rest => Swimming.Count > 0 || _watching ? 0f : 0.1f;

    public string Doing => $"{Swimming.Count} logs in the water";

    /// <summary>By hand and not with the others, so that a changed game only costs this feature.</summary>
    public static void Patch(HarmonyLib.Harmony harmony)
    {
        try
        {
            harmony.Patch(AccessTools.Method(typeof(FloatController), nameof(FloatController.OnEnable)),
                postfix: new HarmonyMethod(typeof(RiverLogs).GetMethod(nameof(AfterEnable), BindingFlags.NonPublic | BindingFlags.Static)));
            _patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"river logs: stay as in the game: {e}");
        }
    }

    /// <summary>Everything that can float says so here. What it is, is only looked up once it is in the water.</summary>
    private static void AfterEnable(FloatController __instance)
    {
        if (Safe.Off || __instance is null)
            return;
        try
        {
            if (Known.TryGetValue(__instance.Pointer, out var known))
            {
                known.Looked = false; // The game uses the same object again for something else.
                return;
            }

            var floating = new Floating { Body = __instance };
            Known[__instance.Pointer] = floating;
            All.Add(floating);
        }
        catch (Exception e)
        {
            CoreLog.Fail($"river logs: {e}");
            Safe.Error(Time.realtimeSinceStartup);
        }
    }

    public void Reset()
    {
        Known.Clear();
        All.Clear();
        Swimming.Clear();
        Safe.Reset();
        _cursor = 0;
        _watching = false;
        ForgetTrips();
    }

    public void Update(float now)
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return;
        var wanted = RiverRules.Wanted(Settings.RiverSpeed);
        for (var checks = Math.Min(ChecksPerFrame, All.Count); checks > 0 && All.Count > 0; checks--)
            Check(wanted > 0f || _watching, now);
        for (var i = Swimming.Count - 1; i >= 0; i--)
        {
            if (wanted > 0f || _watching)
            {
                if (Move(Swimming[i], wanted, now) is not { } why)
                    continue;
                Over(Swimming[i], why);
            }

            Swimming.RemoveAt(i);
        }
    }

    /// <summary>One of all things that can float: gone, or a log in the water?</summary>
    private static void Check(bool on, float now)
    {
        _cursor = _cursor >= All.Count ? 0 : _cursor;
        var floating = All[_cursor];
        if (floating.Body == null)
        {
            foreach (var (key, value) in Known)
            {
                if (value != floating)
                    continue;
                Known.Remove(key);
                break;
            }

            All[_cursor] = All[^1];
            All.RemoveAt(All.Count - 1);
            return;
        }

        _cursor++;
        if (!on || Swimming.Count >= MostAtOnce || !floating.Body._isInWater || Swimming.Contains(floating))
            return;
        if (!floating.Looked)
            LookAt(floating);
        if (!floating.IsLog)
            return;
        floating.Rules = new RiverRules();
        floating.Last = floating.Since = now;
        floating.InRiver = false;
        floating.Highest = floating.Pace = floating.Best = floating.NextLook = 0f;
        Swimming.Add(floating);
    }

    private static void LookAt(Floating floating)
    {
        floating.Looked = true;
        floating.Physics = floating.Body._rigidbody;
        floating.Water = floating.Body._waterLevelSensor;
        var pickUp = floating.Body.GetComponentInParent<PickUp>();
        if (pickUp == null)
            pickUp = floating.Body.GetComponentInChildren<PickUp>();
        floating.PickUp = pickUp;
        floating.IsLog = pickUp != null && floating.Physics != null && floating.Water != null && IsLog(pickUp);
    }

    /// <summary>Also the cut ones: halves, quarters, planks.</summary>
    private static bool IsLog(PickUp pickUp)
    {
        if (pickUp._itemId == LogId)
            return true;
        var name = pickUp.GetItemData()?.Name;
        return name != null && name.StartsWith("Log", StringComparison.OrdinalIgnoreCase) && !name.Contains("sled", StringComparison.OrdinalIgnoreCase);
    }

    /// <returns>Null while it is on its way, else why it is no longer a log of ours in a river.</returns>
    private static string Move(Floating log, float wanted, float now)
    {
        if (log.Body == null || !log.Body.isActiveAndEnabled || log.Physics == null || log.Water == null)
            return "taken away";
        if (log.Water.InOcean)
            return "in the sea";
        if (log.Physics.isKinematic)
            return "held still by the game";
        if (!log.InRiver && log.PickUp.TryGetBoltEntity(out var entity) && entity != null && entity.isAttached && !entity.isOwner)
            return "moved by another PC";
        // For a moment out of the water: it is still the same trip.
        if (!log.Body._isInWater)
            return now - log.Last < 1f ? null : "out of the water";
        var seconds = now - log.Last;
        log.Last = now;
        if (seconds <= 0f)
            return null;
        var flow = log.Water.CachedWaterSurfaceVelocity;
        var normal = log.Water.CachedWaterNormal;
        if (RiverRules.IsFlat(normal.x, normal.z) && Flat(flow) < 0.05f)
            flow = DownTheRiver(log);
        if (!log.Rules.Flow(flow.x, flow.z, normal.x, normal.z, seconds))
            return null;
        if (!log.InRiver)
        {
            log.InRiver = true;
            log.From = log.Physics.position;
            log.Since = now;
        }

        var speed = log.Physics.velocity;
        log.Highest = Math.Max(log.Highest, speed.y);
        log.Pace += (Flat(speed) - log.Pace) * Math.Min(1f, seconds);
        log.Best = Math.Max(log.Best, log.Pace);
        if (wanted <= 0f)
            return null;
        var place = log.Physics.position;
        var surface = log.Water.CachedWaterHeight;
        if (now >= log.NextLook)
        {
            log.NextLook = now + LookEvery;
            var way = new Vector3(log.Rules.DirectionX, 0f, log.Rules.DirectionZ);
            var right = new Vector3(way.z, 0f, -way.x) * LookAside;
            var ahead = place + way * LookAhead;
            log.Rules.Look(Depth(ahead - right, surface), Depth(ahead, surface), Depth(ahead + right, surface), LookEvery);
        }

        if (log.Rules.Steer(speed.x, speed.y, speed.z, wanted, log.Physics.drag, seconds, surface - place.y) is { } next)
            log.Physics.velocity = new Vector3(next.X, next.Y, next.Z);
        return null;
    }

    /// <summary>Some pieces of a river are flat, also several in a row. There its box still looks down the river.</summary>
    private static Vector3 DownTheRiver(Floating log)
    {
        var water = log.Water.LastWaterCollider;
        if (water == null)
            return Vector3.zero;
        if (water.Pointer != log.StreamOf)
        {
            log.StreamOf = water.Pointer;
            var way = RiverRules.IsRiver(water.name) ? water.transform.forward : Vector3.zero;
            way.y = 0f;
            log.Stream = way.normalized;
        }

        // It may still name the river when the log already is in the lake behind it.
        if (log.Stream == Vector3.zero || water.bounds.SqrDistance(log.Physics.position) > 1f)
            return Vector3.zero;
        return log.Stream;
    }

    private static float Depth(Vector3 place, float surface) => surface - Endnight.Environment.TerrainUtilities.GetTerrainHeight(place);

    private static void Over(Floating log, string why)
    {
        if (!log.InRiver || !_watching)
            return;
        var far = log.Physics == null ? 0f : Flat(log.Physics.position - log.From);
        _bestEnded = Math.Max(_bestEnded, log.Best);
        _furthestEnded = Math.Max(_furthestEnded, far);
        if (Ended.Count < 6)
            Ended.Add(FormattableString.Invariant($"one trip over after {log.Last - log.Since:0} s and {far:0} m, best {log.Best:0.0} m/s: {why}"));
    }

    private static void ForgetTrips()
    {
        Ended.Clear();
        _bestEnded = _furthestEnded = 0f;
        Swimming.Clear(); // Those still in the water are found again and begin anew.
    }

    // ---- tests ----

    /// <summary>"off", "fast", "faster", "status", "moves 1.5" (one log was that fast for about a second), "went 12" (one came that far).</summary>
    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = words.FirstOrDefault() ?? "";
        if (Enum.TryParse<RiverSpeed>(first, true, out var speed) && !int.TryParse(first, out _))
        {
            if (BoltNetwork.isClient)
                return "FAIL the host's setting counts";
            Settings.RiverLogs.Value = speed.ToString();
            ForgetTrips();
            return $"PASS logs in rivers: {speed}";
        }

        if (first == "watch")
        {
            _watching = true;
            return $"{(_patched && !Safe.Off ? "PASS" : "FAIL")} logs are followed also when the rivers are as in the game";
        }

        if (first == "status")
            return $"INFO patched {_patched}, {Settings.RiverSpeed}, {All.Count} things that can float, {All.Count(f => f.Body != null && f.Body._isInWater)} in water; {Describe()}";
        if (first is not ("moves" or "went") || words.Length < 2 || !float.TryParse(words[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var least))
            return "FAIL core river off, fast, faster, watch, status, moves 1.5, went 12";
        var logs = Swimming.Where(l => l.InRiver && l.Physics != null).ToList();
        var good = first == "moves"
            ? _bestEnded >= least || logs.Any(l => l.Best >= least)
            : _furthestEnded >= least || logs.Any(l => Flat(l.Physics.position - l.From) >= least);
        return $"{(good ? "PASS" : "FAIL")} {Describe()}";
    }

    private static string Describe()
    {
        var logs = Swimming.Where(l => l.InRiver && l.Physics != null).ToList();
        var now = logs.Count == 0 ? new[] { "no log of this PC in a river" } : logs.Take(6).Select(l => FormattableString.Invariant(
            $"log at {Flat(l.Physics.velocity):0.0} m/s, best {l.Best:0.0}, {Flat(l.Physics.position - l.From):0} m from its start in {l.Last - l.Since:0} s, height {l.Physics.position.y - l.From.y:0.0} m, {l.Water.CachedWaterHeight - l.Physics.position.y:0.0} m under the surface, in {WaterName(l)}, water {Depth(l.Physics.position, l.Water.CachedWaterHeight):0.0} m deep, fastest up {l.Highest:0.0} m/s{(l.Rules.Jammed ? ", lies against something" : "")}"));
        return string.Join("; ", now.Concat(Ended));
    }

    private static string WaterName(Floating log)
    {
        var water = log.Water.LastWaterCollider;
        return water == null ? "unknown water" : water.name;
    }

    private static float Flat(Vector3 way) => MathF.Sqrt(way.x * way.x + way.z * way.z);
}
