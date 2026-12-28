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

    public static readonly Type[] GameTypes = { typeof(FloatController), typeof(Sons.Physics.WaterLevelSensor), typeof(PickUp), typeof(BoltEntity), typeof(Rigidbody), typeof(Sons.Items.Core.ItemData) };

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

        // For tests.
        public Vector3 From;
        public float Since;
        public float Highest;
    }

    private static readonly SafeMode Safe = new();
    private static readonly Dictionary<IntPtr, Floating> Known = new();
    private static readonly List<Floating> All = new();
    private static readonly List<Floating> Swimming = new();
    private static bool _patched;
    private static int _cursor;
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
            if (wanted <= 0f && !_watching || !Move(Swimming[i], wanted, now))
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
        floating.Highest = 0f;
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

    /// <returns>False when it is no longer a log of ours in a river.</returns>
    private static bool Move(Floating log, float wanted, float now)
    {
        if (log.Body == null || !log.Body.isActiveAndEnabled || log.Physics == null || log.Water == null || log.Water.InOcean || log.Physics.isKinematic)
            return false;
        if (!log.InRiver && log.PickUp.TryGetBoltEntity(out var entity) && entity != null && entity.isAttached && !entity.isOwner)
            return false;
        // For a moment out of the water: it is still the same trip.
        if (!log.Body._isInWater)
            return now - log.Last < 1f;
        var seconds = now - log.Last;
        log.Last = now;
        if (seconds <= 0f)
            return true;
        var flow = log.Water.CachedWaterSurfaceVelocity;
        var normal = log.Water.CachedWaterNormal;
        if (!log.Rules.Flow(flow.x, flow.z, normal.x, normal.z, seconds))
            return true;
        if (!log.InRiver)
        {
            log.InRiver = true;
            log.From = log.Physics.position;
            log.Since = now;
        }

        var speed = log.Physics.velocity;
        log.Highest = Math.Max(log.Highest, speed.y);
        if (log.Rules.Steer(speed.x, speed.y, speed.z, wanted, log.Physics.drag, seconds) is { } next)
            log.Physics.velocity = new Vector3(next.X, next.Y, next.Z);
        return true;
    }

    // ---- tests ----

    /// <summary>"off", "fast", "faster", "status", "moves 1.5".</summary>
    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = words.FirstOrDefault() ?? "";
        if (Enum.TryParse<RiverSpeed>(first, true, out var speed) && !int.TryParse(first, out _))
        {
            if (BoltNetwork.isClient)
                return "FAIL the host's setting counts";
            Settings.RiverLogs.Value = speed.ToString();
            return $"PASS logs in rivers: {speed}";
        }

        if (first == "watch")
        {
            _watching = true;
            return $"{(_patched && !Safe.Off ? "PASS" : "FAIL")} logs are followed also when the rivers are as in the game";
        }

        if (first == "status")
            return $"INFO patched {_patched}, {Settings.RiverSpeed}, {All.Count} things that can float, {All.Count(f => f.Body != null && f.Body._isInWater)} in water; {Describe()}";
        if (first != "moves" || words.Length < 2 || !float.TryParse(words[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var least))
            return "FAIL core river off, fast, faster, watch, status, moves 1.5";
        var good = Swimming.Any(l => l.InRiver && l.Physics != null && Flat(l.Physics.velocity) >= least);
        return $"{(good ? "PASS" : "FAIL")} {Describe()}";
    }

    private static string Describe()
    {
        var logs = Swimming.Where(l => l.InRiver && l.Physics != null).ToList();
        return logs.Count == 0 ? "no log of this PC in a river" : string.Join("; ", logs.Take(6).Select(l => FormattableString.Invariant(
            $"log at {Flat(l.Physics.velocity):0.0} m/s, {Flat(l.Physics.position - l.From):0} m from its start in {l.Last - l.Since:0} s, height {l.Physics.position.y - l.From.y:0.0} m, fastest up {l.Highest:0.0} m/s{(l.Rules.Jammed ? ", lies against something" : "")}")));
    }

    private static float Flat(Vector3 way) => MathF.Sqrt(way.x * way.x + way.z * way.z);
}
