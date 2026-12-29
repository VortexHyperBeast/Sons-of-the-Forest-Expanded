using Endnight.Utilities;
using Pathfinding;
using Sons.Ai;
using Sons.Ai.Vail;
using Sons.Gameplay.ZipLines;
using Sons.Physics;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Cannibals use the ziplines players put up: in a fight when the rope brings them to a player sooner, and now and then for themselves.
/// The game has the animations for it, but no cannibal uses them any more. The host moves the rider, the game shows him to the guests.
/// What a rope is good for is decided in <see cref="ZipRules"/>.
/// </summary>
internal sealed class Ziplines : IFeature
{
    private const float RopesEvery = 3f;
    private const float LookEvery = 1.5f;
    private const float ReadAgain = 60f; // Somebody may have built under the rope.
    private const float Seen = 90f;
    private const float NearRope = 25f;
    private const float ForFun = 0.02f; // Chance at each look.
    private const float LongestWay = 20f;
    private const float WaitsAtRope = 6f;
    private const float RestAfter = 25f;
    private const float WalkAgain = 2f;
    private const int MostRopes = 40;

    private static readonly int JumpOn = Animator.StringToHash("Base Layer.CustomInteractions.Ziplines.JumpOntoZipline");
    private static readonly int Hangs = Animator.StringToHash("Base Layer.CustomInteractions.Ziplines.ZiplineIdle");
    private static readonly int JumpOff = Animator.StringToHash("Base Layer.CustomInteractions.Ziplines.JumpOffZipline");
    private static readonly int UseRope = Animator.StringToHash("UseZipLine");

    public static readonly Type[] GameTypes = { typeof(ZipLineManager), typeof(ZipLineController), typeof(ZipLineAnchor), typeof(PlayerZipLineAction), typeof(Animator) };

    private enum Phase
    {
        Goes,
        Jumps,
        Rides,
        Lands,
    }

    private sealed class Rope
    {
        public ZipLineController Controller;
        public Vector3 A, B;
        public Ride Ride;
        public string Heights = "not read yet";
        public float Seconds;
        public float ReadAt;
        public float LastStart = float.NegativeInfinity;
    }

    private sealed class Rider
    {
        public VailActor Actor;
        public int Id;
        public string Name;
        public Rope Rope;
        public Phase Phase;
        public float Since;
        public float ToldAt;
        public float Way;
        public float Speed;
        public float Health;
        public Vector3 From;
        public Quaternion Faces;
    }

    /// <summary>For tests.</summary>
    private sealed class Counts
    {
        public int Sent, Rode, Landed, Fell, GaveUp;
        public override string ToString() => $"sent {Sent}, jumped on {Rode}, arrived {Landed}, fell off {Fell}, gave up {GaveUp}";
    }

    private static readonly Dictionary<IntPtr, Rope> Ropes = new();
    private static readonly List<Rider> Riders = new();
    private static readonly Dictionary<int, float> Rested = new();
    private static readonly Dictionary<IntPtr, bool> CanRide = new(); // For each kind of animator.
    private static readonly Queue<Rope> ToRead = new();
    private static Counts _count = new();
    private static float _hang = ZipRules.Hang;
    private static bool _certain;
    private static string _last = "nothing yet";
    private float _nextRopes;
    private float _nextLook;

    public string Name => "ziplines";
    public float Rest => ToRead.Count > 0 || Riders.Count > 0 ? 0f : 0.1f;
    public string Doing { get; private set; } = "";
    private static bool Usable => Creatures.Patched && Settings.Ziplines.Value && Session.Ready && !BoltNetwork.isClient && LocalPlayer.IsInWorld;

    public long TakeHooked() => Creatures.TakeHooked();
    public double HookWaited => Creatures.Waited;

    public Ziplines() => Creatures.Moved += Move;

    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return false;
        if (BoltNetwork.isClient)
            return true;
        FindRopes(0f);
        _ = Ground(LocalPlayer.Transform.position + Vector3.up * 3f);
        var points = ZipRules.Points(new RopeSpot(0f, 33f, 0f), new RopeSpot(90f, 3f, 0f));
        _ = ZipRules.Find(points, points.Select(p => (float?)(p.Y - 3f)).ToList()) is { } ride ? ZipRules.Seconds(ride) : 0f;
        _ = ZipRules.Free(new[] { 1f }, 1f, false);
        // Compiled now, with nobody and nothing to choose from: this took 15 ms when the first cannibal looked at a rope.
        _ = Worth(Vector3.zero, Vector3.forward * 30f, true, out _);
        _ = Nearest(new List<Vector3> { Vector3.zero, Vector3.one }, Vector3.up);
        _ = VailActorManager.GetActiveActors().ToArray().Any(a => a != null && Knows(a));
        return true;
    }

    public void Reset()
    {
        Ropes.Clear();
        Riders.Clear();
        Rested.Clear();
        CanRide.Clear();
        ToRead.Clear();
        _count = new Counts();
        _certain = false;
        _hang = ZipRules.Hang;
        _nextRopes = _nextLook = 0f;
    }

    public void Update(float now)
    {
        if (!Usable)
        {
            foreach (var rider in Riders.ToList())
                Release(rider, "switched off");
            return;
        }

        if (Time.timeScale == 0f)
            return;
        if (ToRead.Count > 0)
        {
            Doing = "reads a rope";
            Read(ToRead.Dequeue(), now);
        }
        else if (now >= _nextRopes)
        {
            _nextRopes = now + RopesEvery;
            Doing = "which ropes";
            FindRopes(now);
        }
        else if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Doing = "who takes one";
            if (Ropes.Values.Any(r => r.Ride != null))
                Look(now);
        }
    }

    // ---- the ropes ----

    private static void FindRopes(float now)
    {
        var manager = ZipLineManager._instance;
        var all = manager == null ? null : manager._ziplines;
        if (all == null || all.Count == 0)
        {
            Ropes.Clear();
            return;
        }

        var there = new HashSet<IntPtr>();
        foreach (var controller in all)
        {
            if (controller == null || there.Count >= MostRopes)
                continue;
            // Where the game itself looks. What it calls their positions may be empty.
            var (first, second) = (controller._anchorA, controller._anchorB);
            if (first == null || second == null)
                continue;
            var (a, b) = (first.transform.position, second.transform.position);
            there.Add(controller.Pointer);
            if (Ropes.TryGetValue(controller.Pointer, out var known) && known.A == a && known.B == b)
            {
                if (now - known.ReadAt > ReadAgain && !ToRead.Contains(known))
                    ToRead.Enqueue(known);
                continue;
            }

            var rope = new Rope { Controller = controller, A = a, B = b, ReadAt = now };
            Ropes[controller.Pointer] = rope;
            ToRead.Enqueue(rope);
        }

        foreach (var gone in Ropes.Keys.Where(k => !there.Contains(k)).ToList())
            Ropes.Remove(gone);
    }

    private static RopeSpot Of(Vector3 v) => new(v.x, v.y, v.z);
    private static Vector3 Of(RopeSpot s) => new(s.X, s.Y, s.Z);

    private static void Read(Rope rope, float now)
    {
        rope.ReadAt = now;
        var points = ZipRules.Points(Of(rope.A), Of(rope.B));
        var ground = points.Select(p => Ground(Of(p), rope.Controller)).ToList();
        rope.Ride = ZipRules.Find(points, ground);
        var heights = ZipRules.Heights(points, ground);
        if (rope.Ride == null && heights != rope.Heights)
            CoreLog.Info($"ziplines: nobody can ride the rope at {rope.A.x:0} {rope.A.z:0}, {heights}");
        rope.Heights = heights;
        rope.Seconds = rope.Ride == null ? 0f : ZipRules.Seconds(rope.Ride);
    }

    /// <summary>Null when nobody can stand under this point of the rope.</summary>
    private static float? Ground(Vector3 rope, ZipLineController of = null)
    {
        var from = rope + Vector3.down * 0.4f;
        RaycastHit hit;
        var tries = 0;
        while (true)
        {
            if (!UnityEngine.Physics.Raycast(from, Vector3.down, out hit, 200f, ProjectSettings.StandableLayerMask(), QueryTriggerInteraction.Ignore))
                return null;
            // The hooks and the rope itself are no ground.
            if (of == null || ++tries > 4 || hit.collider == null || !hit.collider.transform.IsChildOf(of.transform))
                break;
            from = hit.point + Vector3.down * 0.05f;
        }

        var place = hit.point;
        // Only where somebody could jump up or let go the rest matters.
        if (rope.y - place.y > 6f)
            return place.y;
        AiUtilities.GetClosestNavMeshPoint(place, (GraphMask)AiUtilities.TerrainNavGraphMask, 3f, out var walkable, false);
        return walkable && WaterUtilities.WorldPositionDepthInWater(place, false) < 1f ? place.y : null;
    }

    // ---- who takes one ----

    private static void Look(float now)
    {
        var players = new List<Vector3>();
        foreach (var location in PlayerLocation._players)
        {
            if (location != null && location.IsActive && location.AreaMask == 0)
                players.Add(location.transform.position);
        }

        if (players.Count == 0)
            return;
        foreach (var old in Rested.Where(r => now > r.Value).Select(r => r.Key).ToList())
            Rested.Remove(old);
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.ClassId != VailActorClassId.Cannibal || actor.IsDead() || (int)actor.AreaMask != 0)
                continue;
            var place = actor.transform.position;
            var player = Nearest(players, place);
            if (Vector3.Distance(player, place) > Seen || Rested.ContainsKey(actor.UniqueId) || Creatures.Holds(actor) || !Knows(actor) || Tribes.RunsHome(actor) || Cannibals.FetchesHelp(actor) || LegShots.IsFalling(actor))
                continue;
            var fights = actor.IsInCombatAwareState();
            if (!fights && actor.GetState()?._name != "World")
                continue;
            // In a test everybody who is near takes it, worth it or not.
            fights &= !_certain;
            var gain = Worth(place, player, fights, out var best);
            if (best == null || !(fights ? ZipRules.Takes(gain) : gain > 0f && (_certain || UnityEngine.Random.value < ForFun)) || !IsFree(best, now) || (!fights && Wounded(actor)))
                continue;
            Send(actor, best, now);
            return; // One at each look.
        }
    }

    private static Vector3 Nearest(List<Vector3> players, Vector3 place)
    {
        var nearest = players[0];
        foreach (var player in players)
        {
            if (Vector3.Distance(player, place) < Vector3.Distance(nearest, place))
                nearest = player;
        }

        return nearest;
    }

    private static float Worth(Vector3 place, Vector3 player, bool fights, out Rope best)
    {
        best = null;
        var gain = float.MinValue;
        foreach (var rope in Ropes.Values)
        {
            if (rope.Ride == null)
                continue;
            var better = fights ? ZipRules.Gain(Of(place), Of(player), rope.Ride, rope.Seconds) : NearRope - Vector3.Distance(place, Of(rope.Ride.StartGround));
            if (better > gain)
                (best, gain) = (rope, better);
        }

        return gain;
    }

    private static bool Wounded(VailActor actor) => actor.GetHealth() < actor.GetMaxHealth() * 0.5f;

    /// <summary>Only some kinds of cannibals have the animations.</summary>
    private static bool Knows(VailActor actor)
    {
        var animator = actor._animator;
        var kind = animator == null ? null : animator.runtimeAnimatorController;
        if (kind == null)
            return false;
        if (!CanRide.TryGetValue(kind.Pointer, out var can))
            CanRide[kind.Pointer] = can = animator.HasState(0, JumpOn) && animator.HasState(0, Hangs);
        return can;
    }

    private static bool IsFree(Rope rope, float now) =>
        ZipRules.Free(Riders.Where(r => r.Rope == rope).Select(r => r.Phase == Phase.Goes ? float.MaxValue : r.Way).ToList(), now - rope.LastStart, InUse(rope));

    private static bool InUse(Rope rope) => rope.Controller != null && rope.Controller._hooks is { Count: > 0 };

    private static void Send(VailActor actor, Rope rope, float now)
    {
        var rider = new Rider { Actor = actor, Id = actor.UniqueId, Name = $"{actor.TypeId} {actor.UniqueId}", Rope = rope, Since = now, Health = actor.GetHealth() };
        Riders.Add(rider);
        // He is on his way: only being hit stops him.
        Creatures.Hold(actor, (who, group, _) => Creatures.IsUrgent(group) || Creatures.Refuse(who, group, 1f));
        _count.Sent++;
        Note(rider, FormattableString.Invariant($"goes to a zipline of {rope.Ride.Length:0} m, {Vector3.Distance(actor.transform.position, Of(rope.Ride.StartGround)):0} m away"));
    }

    // ---- the ride, every frame ----

    private static void Move()
    {
        if (Riders.Count == 0 || Time.timeScale == 0f)
            return;
        var now = Time.realtimeSinceStartup;
        var passed = Math.Min(Time.deltaTime, 0.1f);
        for (var i = Riders.Count - 1; i >= 0; i--)
        {
            var rider = Riders[i];
            try
            {
                if (!Wild.HasBody(rider.Actor, rider.Id) || rider.Actor.IsDead())
                    Release(rider, "is gone");
                else
                    Step(rider, now, passed);
            }
            catch (Exception)
            {
                Release(rider, "something went wrong");
                throw;
            }
        }
    }

    private static void Step(Rider rider, float now, float passed)
    {
        var actor = rider.Actor;
        var ride = rider.Rope.Ride;
        var health = actor.GetHealth();
        var time = now - rider.Since;
        if (ride == null || rider.Rope.Controller == null || !Ropes.ContainsKey(rider.Rope.Controller.Pointer))
        {
            Release(rider, "the rope is gone");
            return;
        }

        if (ZipRules.Falls(rider.Health, health))
        {
            _count.Fell += rider.Phase == Phase.Rides ? 1 : 0;
            Release(rider, "was hit and lets go");
            return;
        }

        rider.Health = health;
        switch (rider.Phase)
        {
            case Phase.Goes:
                Goes(rider, ride, now, time);
                break;
            case Phase.Jumps:
                var up = Mathf.SmoothStep(0f, 1f, time / ZipRules.JumpSeconds);
                Put(rider, Vector3.Lerp(rider.From, Of(ride.Start) + Vector3.down * _hang, up));
                if (time < ZipRules.JumpSeconds)
                    break;
                (rider.Phase, rider.Since) = (Phase.Rides, now);
                break;
            case Phase.Rides:
                rider.Speed = ZipRules.Faster(rider.Speed, ride.Slope, passed);
                rider.Way += rider.Speed * passed;
                Put(rider, Of(ride.At(rider.Way)) + Vector3.down * _hang);
                if (rider.Way < ride.Length)
                {
                    if (time > 0.8f)
                        KeepsHanging(actor);
                    break;
                }

                (rider.Phase, rider.Since, rider.From) = (Phase.Lands, now, actor.transform.position);
                actor._animator.SetBool(UseRope, false);
                if (actor._animator.HasState(0, JumpOff))
                    actor._animator.CrossFadeInFixedTime(JumpOff, 0.1f, 0);
                break;
            case Phase.Lands:
                var down = Mathf.Clamp01(time / ZipRules.LandSeconds);
                Put(rider, Vector3.Lerp(rider.From, Of(ride.EndGround), down * down));
                if (down < 1f)
                    break;
                _count.Landed++;
                Release(rider, "arrived");
                break;
        }
    }

    private static void Goes(Rider rider, Ride ride, float now, float time)
    {
        var actor = rider.Actor;
        var start = Of(ride.StartGround);
        var away = Vector3.Distance(actor.transform.position, start);
        if (Tribes.RunsHome(actor) || Cannibals.FetchesHelp(actor) || LegShots.IsFalling(actor))
        {
            Release(rider, "has something else to do");
        }
        else if (away <= ZipRules.Arrived)
        {
            var before = Riders.Where(r => r != rider && r.Rope == rider.Rope && r.Phase != Phase.Goes).Select(r => r.Way).ToList();
            if (ZipRules.Free(before, now - rider.Rope.LastStart, InUse(rider.Rope)))
                Jumps(rider, ride, now);
            else if (time > LongestWay + WaitsAtRope)
                GivesUp(rider, "waited too long");
        }
        else if (time > LongestWay)
        {
            GivesUp(rider, FormattableString.Invariant($"did not reach the rope, {away:0} m left, {Creatures.WhyNot(actor)}"));
        }
        else if (now - rider.ToldAt > WalkAgain)
        {
            rider.ToldAt = now;
            if (Creatures.GoalOf(actor) is not { } goal || Creatures.Stands(actor) || Vector3.Distance(goal, start) > 3f)
                Creatures.Walk(actor, start, 5f, 1f, "ziplines");
        }
    }

    private static void Jumps(Rider rider, Ride ride, float now)
    {
        var actor = rider.Actor;
        actor.InterruptCurrentAction(InterruptReason.Unknown);
        var ahead = Of(ride.End) - Of(ride.Start);
        ahead.y = 0f;
        rider.Faces = ahead.sqrMagnitude < 0.01f ? actor.transform.rotation : Quaternion.LookRotation(ahead);
        (rider.Phase, rider.Since, rider.From, rider.Speed) = (Phase.Jumps, now, actor.transform.position, 1.5f);
        rider.Rope.LastStart = now;
        actor._animator.SetBool(UseRope, true);
        actor._animator.CrossFadeInFixedTime(JumpOn, 0.1f, 0);
        Orders.Told(actor, "ziplines", "ride");
        _count.Rode++;
        Note(rider, "jumps on");
    }

    /// <summary>The walking animation may come back by itself.</summary>
    private static void KeepsHanging(VailActor actor)
    {
        var animator = actor._animator;
        if (animator.IsInTransition(0))
            return;
        var state = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
        if (state != Hangs && state != JumpOn)
            animator.CrossFadeInFixedTime(Hangs, 0.15f, 0);
    }

    private static void Put(Rider rider, Vector3 place)
    {
        rider.Actor.SetPositionAndRotation(place, rider.Faces, true);
        rider.Actor._moveState?.ClearFalling();
    }

    private static void GivesUp(Rider rider, string why)
    {
        _count.GaveUp++;
        Release(rider, why);
    }

    private static void Release(Rider rider, string why)
    {
        Riders.Remove(rider);
        Rested[rider.Id] = Time.realtimeSinceStartup + (_certain ? 4f : RestAfter);
        Note(rider, why);
        if (rider.Actor == null)
            return;
        Creatures.Free(rider.Actor.Pointer);
        if (!Wild.HasBody(rider.Actor, rider.Id))
            return;
        rider.Actor._animator.SetBool(UseRope, false);
        if (rider.Phase == Phase.Goes && !rider.Actor.IsDead())
            rider.Actor.InterruptCurrentAction(InterruptReason.Unknown);
    }

    private static void Note(Rider rider, string what)
    {
        _last = $"{rider.Name} {what}";
        CoreLog.Info($"ziplines: {_last}");
    }

    // ---- tests ----

    public static string Test(string text)
    {
        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var usable = Ropes.Values.Where(r => r.Ride != null).ToList();
        var state = $"{Ropes.Count} ropes, {usable.Count} can be ridden ({string.Join(", ", usable.Select(r => FormattableString.Invariant($"{r.Ride.Length:0} m in {r.Seconds:0.0} s")))}), now {string.Join(", ", Riders.Select(r => FormattableString.Invariant($"{r.Name} {r.Phase} {r.Way:0} m")).DefaultIfEmpty("nobody"))}; {_count}; last: {_last}{string.Concat(Ropes.Values.Where(r => r.Ride == null).Take(3).Select(r => $"; cannot be ridden: {r.Heights}"))}";
        string Check(bool good) => $"{(good ? "PASS" : "FAIL")} {state}";
        switch (words.FirstOrDefault())
        {
            case "on" or "off":
                Settings.Ziplines.Value = words[0] == "on";
                return $"PASS ziplines for cannibals: {words[0]}";
            case "watch":
                _certain = true;
                _count = new Counts();
                return Check(Usable);
            case "unwatch":
                _certain = false;
                return "PASS as in a normal game again";
            case "ropes":
                return Check(usable.Count > 0);
            case "rode":
                return Check(_count.Rode > 0);
            case "arrived":
                return Check(_count.Landed > 0);
            case "fell":
                return Check(_count.Fell > 0);
            case "hit":
                // The first who hangs on a rope.
                var rider = Riders.FirstOrDefault(r => r.Phase == Phase.Rides);
                rider?.Actor.DamageActor(10f, false);
                return rider == null ? "FAIL nobody rides" : $"PASS {rider.Name} is hit";
            case "riding":
                return Check(Riders.Any(r => r.Phase == Phase.Rides));
            case "hang" when words.Length == 2 && float.TryParse(words[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hang) && hang is > 0f and < 5f:
                _hang = hang;
                return FormattableString.Invariant($"PASS feet {hang:0.00} m under the rope");
            case "status":
                return $"INFO {state}";
            default:
                return "FAIL core ziplines on, off, watch, unwatch, status, ropes, riding, rode, arrived, hit, fell, hang 2.2";
        }
    }
}
