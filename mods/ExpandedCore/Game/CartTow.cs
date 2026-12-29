using System.Diagnostics;
using RedLoader;
using Sons.Gameplay;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Cargo carts behind golf carts. Every PC works out by itself where a pulled cart is, from the cart in front of it, so it does not
/// lag behind on a guest. Also the power of golf carts.
/// </summary>
internal static class CartTow
{
    private const float FromAbove = 1.5f, Down = 4f;
    private const float TooFar = 8f;
    private const float TurnSpeed = 10f;

    private static readonly List<(CartObject Cart, CartObject Front)> Train = new();
    private static readonly List<(Collider A, Collider B)> Apart = new();
    private static readonly TowPace Pace = new();
    private static readonly Dictionary<IntPtr, (Vector3 At, Quaternion Turn)> Stood = new();
    private const float MovedBy = 0.01f, TurnedBy = 0.3f;
    private static double _pulledAt;
    private static string _trainBefore = "";
    private static long _took;
    private static bool _failed;

    /// <summary>All golf carts of the game share one.</summary>
    private static GolfCartControllerDefinition _power;
    private static float _torque;
    private static float _factor = 1f;

    public static int Pulled => Train.Count;
    public static float Factor => _factor;

    public static void Init() => GlobalEvents.OnLateUpdate.Subscribe(LateUpdate);

    public static long TakeTime()
    {
        var took = _took;
        _took = 0;
        return took;
    }

    /// <summary>Something is pulled and moves.</summary>
    public static bool IsBusy => (Train.Count > 0 && !Pace.Resting) || _driven != null;
    public static bool IsDriving => _driven != null;

    /// <summary>Twice a second: who pulls whom.</summary>
    public static void Look()
    {
        SetPower();
        Train.Clear();
        if (Settings.CartsOn && !_failed)
        {
            // From the front to the back, so that each one follows where the one before it already is.
            var waiting = Carts.All.Values.Where(c => c.PulledBy != 0).ToList();
            var known = new HashSet<int>(Carts.All.Values.Where(c => c.PulledBy == 0).Select(c => c.Id));
            for (var round = 0; round < CartBook.LongestTrain && waiting.Count > 0; round++)
            {
                foreach (var cart in waiting.Where(c => known.Contains(c.PulledBy)).ToList())
                {
                    waiting.Remove(cart);
                    known.Add(cart.Id);
                    if (Carts.ObjectOf(cart.Id) is { Sled: not null } mine && Carts.ObjectOf(cart.PulledBy) is { } front && mine.Layout != null && front.Layout != null)
                        Train.Add((mine, front));
                }
            }
        }

        var now = string.Join(',', Train.Select(t => $"{t.Cart.Pointer}-{t.Front.Pointer}"));
        if (now == _trainBefore)
            return;
        _trainBefore = now;
        Stood.Clear();
        Pace.Wake(Now);
        LetTouch();
        foreach (var thing in Carts.Here)
        {
            if (Train.Any(t => t.Cart == thing))
                Hitch(thing);
            else if (thing.Pulled != null)
                Free(thing);
        }

        KeepApart();
    }

    private static void Hitch(CartObject cart)
    {
        if (cart.Pulled != null)
            return;
        cart.Pulled = PoseOf(cart.Root);
        if (cart.Sled != null)
            cart.Sled.SetToKinematic(true);
    }

    private static void Free(CartObject cart)
    {
        cart.Pulled = null;
        if (cart.Alive && cart.Sled != null && !BoltNetwork.isClient)
            cart.Sled.SetToKinematic(false);
    }

    /// <summary>The carts of one train must not push each other.</summary>
    private static void KeepApart()
    {
        foreach (var (cart, front) in Train)
        {
            // Only what is switched on can be told so.
            var theirs = front.Root.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToList();
            foreach (var mine in cart.Root.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger))
            {
                foreach (var other in theirs)
                {
                    Physics.IgnoreCollision(mine, other, true);
                    Apart.Add((mine, other));
                }
            }
        }
    }

    private static void LetTouch()
    {
        foreach (var (a, b) in Apart)
        {
            if (a != null && b != null)
                Physics.IgnoreCollision(a, b, false);
        }

        Apart.Clear();
    }

    private static void LateUpdate()
    {
        Carts.Stare();
        if (Train.Count == 0 || _failed)
            return;
        var now = Now;
        if (!Pace.Due(now))
            return;
        var start = Stopwatch.GetTimestamp();
        try
        {
            var rested = Pace.Resting;
            if (Pace.Pull(Moved(), IsNear(), now))
            {
                var passed = Mathf.Clamp((float)(now - _pulledAt), 0f, 0.5f);
                _pulledAt = now;
                foreach (var (cart, front) in Train)
                {
                    if (!cart.Alive || !front.Alive || cart.Pulled == null)
                        continue;
                    // While it stood, a guest saw it where the host has it: go on from there.
                    if (rested)
                        cart.Pulled = PoseOf(cart.Root);
                    Pull(cart, front, passed);
                }
            }
        }
        catch (Exception e)
        {
            _failed = true;
            Train.Clear();
            CoreLog.Fail($"carts: towing is off until the main menu: {e}");
        }

        _took += Stopwatch.GetTimestamp() - start;
    }

    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    private static Trailer.Pose PoseOf(Transform root) => root.position is var at ? new Trailer.Pose(at.x, at.z, root.eulerAngles.y) : default;

    /// <summary>Whether a cart at the front of a train is somewhere else than when it moved last.</summary>
    private static bool Moved()
    {
        var moved = false;
        foreach (var (_, front) in Train)
        {
            if (!front.Alive || front.Pulled != null)
                continue;
            var (at, turn) = (front.Root.position, front.Root.rotation);
            if (Stood.TryGetValue(front.Pointer, out var old) && (old.At - at).sqrMagnitude < MovedBy * MovedBy && Quaternion.Angle(old.Turn, turn) < TurnedBy)
                continue;
            Stood[front.Pointer] = (at, turn);
            moved = true;
        }

        return moved;
    }

    private static bool IsNear()
    {
        foreach (var (cart, front) in Train)
        {
            if (Carts.Around.Contains(cart) || Carts.Around.Contains(front))
                return true;
        }

        return false;
    }

    private static void Pull(CartObject cart, CartObject front, float passed)
    {
        var (mine, ahead) = (cart.Layout.Value, front.Layout.Value);
        var (root, puller) = (cart.Root, front.Root);
        var hitch = puller.TransformPoint(ahead.Rear);
        // Some golf cart models look along the other way.
        var forward = puller.position - hitch;
        var frontYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        var bar = mine.Front.z;
        var now = cart.Pulled.Value;
        var (dx, dz) = (hitch.x - now.X, hitch.z - now.Z);
        // Put somewhere else by the game, or just loaded: right behind it.
        if (dx * dx + dz * dz > TooFar * TooFar)
            now = new Trailer.Pose(hitch.x - Mathf.Sin(frontYaw * Mathf.Deg2Rad) * bar, hitch.z - Mathf.Cos(frontYaw * Mathf.Deg2Rad) * bar, frontYaw);
        var next = Trailer.Follow(now, hitch.x, hitch.z, bar, frontYaw);
        cart.Pulled = next;

        var way = Quaternion.Euler(0f, next.Yaw, 0f) * Vector3.forward;
        var middle = new Vector3(next.X, hitch.y, next.Z);
        var reach = Mathf.Max(0.1f, bar * 0.6f);
        var mask = cart.Sled != null ? cart.Sled._groundCollisionLayerMask : (LayerMask)~0;
        var (ahead1, up1) = Ground(middle + way * reach, mask);
        var (behind, up2) = Ground(middle - way * reach, mask);
        var turn = Quaternion.LookRotation(ahead1 - behind, up1 + up2);
        root.SetPositionAndRotation((ahead1 + behind) / 2f, Quaternion.Slerp(root.rotation, turn, Mathf.Clamp01(passed * TurnSpeed * 2f)));
    }

    private static (Vector3 Place, Vector3 Up) Ground(Vector3 at, LayerMask mask) =>
        Physics.Raycast(at + Vector3.up * FromAbove, Vector3.down, out var hit, FromAbove + Down, mask, QueryTriggerInteraction.Ignore) ? (hit.point, hit.normal) : (at, Vector3.up);

    /// <summary>The first hitching took 44 ms, most of it compiling and reading a DLL (round of test-run420): done with two things of ours instead, while the world loads.</summary>
    public static void Warm(CartObject cart, CartObject front)
    {
        Train.Add((cart, front));
        try
        {
            _ = string.Join(',', Train.Select(t => $"{t.Cart.Pointer}-{t.Front.Pointer}"));
            _ = Train.Any(t => t.Cart == front);
            Hitch(cart);
            KeepApart();
            _ = Moved();
            _ = IsNear();
            Pull(cart, front, 0f);
            Free(cart);
        }
        finally
        {
            LetTouch();
            Train.Clear();
            Stood.Clear();
            Pace.Reset();
        }
    }

    // ---- for the tests: a cart moves without a driver ----

    private const float TestSpeed = 4f, TestTurn = 12f;
    private static CartObject _driven;
    private static float _driveUntil;

    public static string Drive(CartObject cart, int seconds)
    {
        (_driven, _driveUntil) = (cart, Time.time + seconds);
        return "PASS on its way";
    }

    public static void KeepDriving()
    {
        if (_driven == null)
            return;
        if (Time.time > _driveUntil || !_driven.Alive || _driven.Layout is not { } place)
        {
            _driven = null;
            return;
        }

        var root = _driven.Root;
        var forward = root.position - root.TransformPoint(place.Rear);
        forward.y = 0f;
        var sled = Carts.Here.FirstOrDefault(o => o.Sled != null && o.Alive);
        var next = root.position + forward.normalized * (TestSpeed * Time.deltaTime);
        if (sled != null)
            next.y = Ground(next, sled.Sled._groundCollisionLayerMask).Place.y + 0.05f;
        root.SetPositionAndRotation(next, root.rotation * Quaternion.Euler(0f, TestTurn * Time.deltaTime, 0f));
    }

    private static void SetPower()
    {
        var factor = Settings.GolfCartTorque;
        var golf = Carts.Here.FirstOrDefault(o => o.Golf != null && o.Alive)?.Golf;
        if (_power == null)
        {
            if (golf == null || golf._definition == null)
                return;
            _power = golf._definition;
            _torque = _power.TorqueCurveMultiplier;
            _factor = 1f;
        }

        if (Mathf.Approximately(factor, _factor))
            return;
        _factor = factor;
        _power.TorqueCurveMultiplier = _torque * factor;
    }

    public static void Reset()
    {
        Train.Clear();
        Apart.Clear();
        Stood.Clear();
        Pace.Reset();
        _trainBefore = "";
        _failed = false;
        _driven = null;
        if (_power != null)
            _power.TorqueCurveMultiplier = _torque;
        _power = null;
        _factor = 1f;
    }

    public static string Describe() => _failed ? "towing FAILED" : string.Join(", ", Train.Select(t => FormattableString.Invariant($"{t.Cart.Id} behind {t.Front.Id}, {Vector3.Distance(t.Cart.Root.position, t.Front.Root.position):0.0} m")));
}
