using Construction;
using Endnight.Utilities;
using Sons.Ai.Vail;
using Sons.Characters;
using Sons.Environment;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// A hostile tribe sends somebody who walks around the base and looks at its walls. If he gets away, the next raid of this tribe goes for the
/// weakest wall he saw. He only knows what he could see from where he stood. The rules are in <see cref="ScoutRules"/>.
/// </summary>
internal sealed class Scouts : IFeature
{
    private const string DataName = "scouts";
    private const float LooksEvery = 0.5f;
    private const float ChanceEvery = 15f;
    private const float WalkSpeed = 3f;
    private const float NearEnough = 15f; // The way ends there: he looks from there.
    private const float WallsWithin = 20f;
    private const int MostWalls = 24, MostThings = 6;
    private const float NoBodyFor = 60f;
    private const float GoneAfter = 8f; // Somebody who runs home and is no longer near enough for a body.
    private const float SentEvery = 5f;
    private const float Sight = 60f;
    private const float RaidLasts = 480f;
    private const float RaidReach = 70f;
    private const int Breakers = 4;
    private const float LeastPieces = 5;

    private static readonly SafeMode Safe = new();
    private static readonly Dictionary<int, (IntPtr Body, float OrderedAt)> Raiders = new();
    private static ScoutBook _book = new();
    private static WorldData _readFrom;

    private static Scouting _phase;
    private static int _id, _tribe, _stop;
    private static VailActor _body;
    private static Vector3 _base;
    private static List<(float X, float Z)> _round = new();
    private static (Vector3 Place, float Weakness)? _weakest;
    private static float _began, _givesUp, _walksSince, _toldAt, _thereSince, _bodySeen, _health, _raidUntil, _sentAt;
    private static bool _spotted, _now, _leaves;
    private static string _last = "nobody came yet";
    private static int _walls, _hits, _looks;
    private static readonly Dictionary<string, int> InTheWay = new(); // For tests: what hid the walls from him.

    private float _nextLook, _nextChance, _nextRaid;

    public string Name => "scouts";
    public float Rest => 0.1f;
    public string Doing { get; private set; } = "";
    private static bool Usable => !Safe.Off && Settings.Scouts.Value && Cannibals.Level != Cunning.Off && Session.Ready && !BoltNetwork.isClient && Tribes.Book != null;

    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return false;
        if (BoltNetwork.isClient)
            return true;
        _ = (ScoutBook.Read(new ScoutBook().ToString()), ScoutRules.Round(0f, 0f, 1f, 1f, true).Count, BaseNear(LocalPlayer.Transform.position), LookAt(LocalPlayer.Transform.position + Vector3.up * 1.6f, LocalPlayer.Transform.position + Vector3.forward * 5f));
        return true;
    }

    public void Reset()
    {
        Safe.Reset();
        Leave();
        EndRaid();
        _book = new ScoutBook();
        _readFrom = null;
        _now = _leaves = false;
        _last = "nobody came yet";
        (_walls, _hits, _looks) = (0, 0, 0);
        InTheWay.Clear();
        (_nextLook, _nextChance, _nextRaid) = (0f, 0f, 0f);
    }

    public void Update(float now)
    {
        if (now < _nextLook)
            return;
        _nextLook = now + LooksEvery;
        if (!Usable || !PlayerView.IsThere || Time.timeScale == 0f)
        {
            if (_phase != Scouting.None)
                Leave();
            if (Raiders.Count > 0)
                EndRaid();
            return;
        }

        if (_readFrom != Worlds.Data)
        {
            _readFrom = Worlds.Data;
            _book = ScoutBook.Read(Worlds.Data.Parts.GetValueOrDefault(DataName));
        }

        if (_phase != Scouting.None)
        {
            Doing = "a scout";
            Lead(now);
        }
        else if (now >= _nextChance || _now)
        {
            _nextChance = now + ChanceEvery;
            Doing = "looks for a base";
            MayCome(now);
        }

        if (Raiders.Count == 0 || now < _nextRaid)
            return;
        _nextRaid = now + 2f;
        Doing = "a raid";
        LeadRaid(now);
    }

    private static void Save() => Worlds.Data.Parts[DataName] = _book.ToString();

    // ---- coming ----

    /// <summary>The middle of what is built around a place, null when that is no base.</summary>
    private static Vector3? BaseNear(Vector3 place, float within = 15f)
    {
        var pieces = Homestead.Pieces(place, within);
        if (pieces.Count < LeastPieces)
            return null;
        return pieces.Aggregate(Vector3.zero, (sum, p) => sum + p.transform.position) / pieces.Count;
    }

    private static void MayCome(float now)
    {
        var hours = Tribes.Hours;
        if (!_now && (hours < _book.NextAt || TimeOfDayHolder.GetTimeOfDay().Hours is < (int)ScoutRules.FirstHour or > (int)ScoutRules.LastHour))
            return;
        foreach (var player in Wild.PlayersOutside())
        {
            if (BaseNear(player, _now ? 30f : 15f) is not { } middle)
                continue;
            if (_book.NextAt <= 0f && !_now)
            {
                // A new base has a day of peace.
                _book.NextAt = hours + 24f;
                Save();
                return;
            }

            var tribe = Tribes.Book.TribeAt(middle.x, middle.z);
            if (tribe < 0 || Peace.IsAtPeace(tribe))
                return;
            for (var i = 0; i < 8; i++)
            {
                if (Wild.OnRing(middle, 58f, 75f) is not { } place || PlayerLocation.IsInPlayerView(place, 120f, 35f))
                    continue;
                if (Wild.Spawn(Peace.GuardKinds[UnityEngine.Random.Range(0, Peace.GuardKinds.Length)], place) is not { } data)
                    return;
                if (Peace.Book != null)
                    Peace.Joins(data.UniqueId, tribe, hours + 12f);
                _now = false;
                _book.NextAt = hours + ScoutRules.Wait(Hunters.Expects(tribe));
                Save();
                Begin(data.UniqueId, tribe, middle, place, now);
                return;
            }
        }
    }

    private static void Begin(int id, int tribe, Vector3 middle, Vector3 from, float now)
    {
        (_phase, _id, _tribe, _base, _stop) = (Scouting.Looks, id, tribe, middle, -1);
        _round = ScoutRules.Round(middle.x, middle.z, from.x, from.z, UnityEngine.Random.value < 0.5f);
        (_body, _weakest, _spotted, _leaves) = (null, null, false, false);
        (_began, _bodySeen, _thereSince, _walksSince, _health, _sentAt) = (now, now, -1f, 0f, 0f, 0f);
        Say($"{Peace.NameOf(tribe)} sent {id}, he starts {Vector3.Distance(middle, from):0} m away");
    }

    private static void Say(string text)
    {
        _last = text;
        CoreLog.Info($"scouts: {text}");
    }

    // ---- looking ----

    private static bool Stand(float now)
    {
        var data = VailWorldSimulation.Instance().FindWorldActor(_id);
        if (data == null || !data.IsLiving())
        {
            Say("he is dead");
            if (_spotted)
                Tribes.Tell("The scout is dead. His tribe learns nothing about your base.");
            Leave();
            return false;
        }

        if (_body != null && Wild.HasBody(_body, _id))
        {
            _bodySeen = now;
            return true;
        }

        _body = VailActorManager.FindActiveActor(data);
        if (_body != null)
        {
            _health = _body.GetHealth();
            Creatures.Hold(_body, (actor, group, _) => Creatures.IsUrgent(group) || Creatures.Refuse(actor, group, 1.5f));
            Cannibals.LetGo(_body);
            return true;
        }

        // Far from every player he is only a number in the game's world, and stands still until he is sent.
        // This far away the game gives a body only to somebody who counts everywhere.
        if (_phase == Scouting.Looks && now - _sentAt > SentEvery)
        {
            _sentAt = now;
            data._alwaysRelevant = true;
            data.SetDestination(_base, false);
            VailWorldSimulation.Instance().TryConvertToRealActor(data, Time.time, now - _bodySeen < 10f);
        }

        if (now - _bodySeen > (_phase == Scouting.Leaves ? GoneAfter : NoBodyFor))
        {
            // Everybody went away: there is nobody to watch.
            Say(_body == null ? "he never got a body near the players" : "nobody is near any more");
            var gone = _phase == Scouting.Leaves;
            if (gone)
                GotAway();
            VailWorldSimulation.Instance().RemoveActor(data);
            Leave();
        }

        return false;
    }

    private static void Lead(float now)
    {
        if (!Stand(now))
            return;
        var place = _body.transform.position;
        var players = Tribes.PlayerPlaces;
        var nearest = players.Count == 0 ? 999f : players.Min(p => Vector3.Distance(p, place));
        if (_phase == Scouting.Looks && (_leaves || nearest < ScoutRules.SeenAt || _body.GetHealth() < _health - 1f || now - _began > ScoutRules.Longest || _stop >= _round.Count))
        {
            if (_thereSince < 0f)
                Look(place); // What he sees before he turns away.
            var early = _stop < _round.Count && !_leaves;
            (_phase, _walksSince, _leaves) = (Scouting.Leaves, 0f, false);
            Say($"he leaves{(early ? " because a player is near" : "")}, he saw {(_weakest is { } seen ? $"a weak place ({seen.Weakness:0.00})" : "no wall")}");
            if (early && nearest < 2f * ScoutRules.SeenAt)
            {
                _spotted = true;
                Tribes.Tell("Somebody was looking at your base and runs home. Stop him, or his tribe learns where it is weak.");
            }
        }

        if (_phase == Scouting.Leaves)
        {
            if (nearest > ScoutRules.HomeAt)
            {
                GotAway();
                Leave();
                return;
            }

            if (Cannibals.Busy(_body) || (_walksSince > 0f && now - _walksSince < 5f && !Creatures.Stands(_body)))
                return;
            _walksSince = now;
            Creatures.Walk(_body, WayOut(place, players), 5.5f, 2f, "scouts");
            return;
        }

        if (Cannibals.Busy(_body))
            return;
        if (_stop < 0 || (_thereSince >= 0f && now - _thereSince > ScoutRules.StopsFor))
        {
            NextStop(now);
            return;
        }

        if (_thereSince >= 0f || _stop >= _round.Count)
            return;
        var (x, z) = _round[_stop];
        var left = Tactics.Distance(place.x, place.z, x, z);
        if (left < 6f || (left < NearEnough && Creatures.EndsShort(_body) != null))
        {
            _thereSince = now;
            Look(place);
        }
        else if (now > _givesUp)
        {
            Say(FormattableString.Invariant($"he does not get to stop {_stop + 1}, {left:0} m left, {Creatures.WhyNot(_body)}, and looks from there"));
            Look(place);
            NextStop(now);
        }
        else if (now - _toldAt > 2f && Creatures.Stands(_body) && Wild.Ground(new Vector3(x, 0f, z), 8f) is { } still)
        {
            // The second and third time his way is looked for differently.
            _toldAt = now;
            Creatures.Walk(_body, still, WalkSpeed, 1.5f, "scouts");
        }
    }

    private static void NextStop(float now)
    {
        (_thereSince, _walksSince, _toldAt) = (-1f, now, now);
        while (++_stop < _round.Count)
        {
            var (x, z) = _round[_stop];
            if (Wild.Ground(new Vector3(x, 0f, z), 8f) is not { } place)
                continue;
            _round[_stop] = (place.x, place.z);
            var from = _body.transform.position;
            _givesUp = now + HunterRules.TimeFor(Tactics.Distance(from.x, from.z, place.x, place.z), WalkSpeed);
            Creatures.Walk(_body, place, WalkSpeed, 1.5f, "scouts");
            return;
        }
    }

    private static Vector3 WayOut(Vector3 place, IReadOnlyList<Vector3> players)
    {
        var away = place - (players.Count == 0 ? _base : players.MinBy(p => Vector3.Distance(p, place)));
        away.y = 0f;
        away = away.magnitude < 0.5f ? Vector3.forward : away.normalized;
        foreach (var angle in new[] { 0f, 40f, -40f, 80f, -80f })
        {
            if (Wild.Ground(place + Quaternion.Euler(0f, angle, 0f) * away * 40f, 10f) is { } ground && Wild.AreaAt(ground) == Wild.AreaAt(place))
                return ground;
        }

        return place + away * 20f;
    }

    /// <summary>From his eyes to the walls of the base. Whatever is in the way hides what is behind it.</summary>
    private static void Look(Vector3 place)
    {
        _looks++;
        var eyes = place + Vector3.up * 1.6f;
        var walls = Homestead.Pieces(_base, WallsWithin).Where(p => ScoutRules.Weakness(Homestead.KindOf(p), 1f) > 0f).Select(Middle).OrderBy(p => Vector3.Distance(p, eyes)).Take(MostWalls).ToList();
        if (walls.Count == 0)
            Hides("no walls at the base");
        foreach (var wall in walls)
        {
            if (LookAt(eyes, wall) is not { } seen)
                continue;
            _walls++;
            if (_weakest == null || seen.Weakness > _weakest.Value.Weakness)
                _weakest = seen;
        }
    }

    private static Vector3 Middle(Structure piece)
    {
        var collider = piece.GetComponentInChildren<Collider>();
        return collider == null ? piece.transform.position + Vector3.up : collider.bounds.center;
    }

    private static void Hides(string what) => InTheWay[what] = InTheWay.GetValueOrDefault(what) + 1;

    /// <summary>The first wall in this direction. He sees past people and between beams and posts, not through anything else.</summary>
    private static (Vector3 Place, float Weakness)? LookAt(Vector3 from, Vector3 to)
    {
        var way = (to - from).normalized;
        var left = Math.Min(Sight, Vector3.Distance(from, to) + 1f);
        for (var i = 0; i < MostThings && left > 0f; i++)
        {
            if (!Physics.Raycast(from, way, out var hit, left, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.collider == null)
            {
                Hides("nothing hit");
                return null;
            }

            var piece = hit.collider.GetComponentInParent<Structure>();
            if (piece != null)
            {
                var weakness = ScoutRules.Weakness(Homestead.KindOf(piece), Homestead.HealthOf(piece));
                if (weakness > 0f)
                    return (hit.point, weakness);
            }
            else if (hit.collider.GetComponentInParent<VailActor>() == null)
            {
                Hides(LayerMask.LayerToName(hit.collider.gameObject.layer));
                return null;
            }

            from = hit.point + way * 0.1f;
            left -= hit.distance + 0.1f;
        }

        Hides("posts and people");
        return null;
    }

    private static void GotAway()
    {
        if (_weakest is not { } weak)
        {
            Say("he got away, but saw no wall");
            return;
        }

        _book.Learn(_tribe, weak.Place.x, weak.Place.y, weak.Place.z, Tribes.Hours);
        Save();
        Say(FormattableString.Invariant($"he got away and knows a weak place at {weak.Place.x:0} {weak.Place.z:0}"));
        if (_spotted)
            Tribes.Tell("The scout got away. His tribe knows the weak side of your base.");
    }

    private static void Leave()
    {
        if (_body is { } body)
            Creatures.Free(body.Pointer);
        if (_id != 0 && VailWorldSimulation.Instance() is { } world && world != null && world.FindWorldActor(_id) is { } data)
            data._alwaysRelevant = false;
        (_phase, _body, _id) = (Scouting.None, null, 0);
    }

    // ---- the raid ----

    /// <summary>A raid of this tribe has just begun.</summary>
    internal static void RaidComes(int tribe, VailWorldEvents.RunningEvent evt)
    {
        if (!Usable || !_book.Knows(tribe, Tribes.Hours))
            return;
        EndRaid();
        var weak = new Vector3(_book.X, _book.Y, _book.Z);
        foreach (var actor in evt._actors)
        {
            if (actor == null)
                continue;
            Raiders[actor.UniqueId] = (IntPtr.Zero, 0f);
            actor.SetDestination(weak, false);
        }

        _raidUntil = Time.realtimeSinceStartup + RaidLasts;
        Say(FormattableString.Invariant($"{Raiders.Count} raiders go for the weak place at {weak.x:0} {weak.z:0}"));
    }

    /// <summary>Attackers of a siege go for this wall, whether a scout saw it or not. Those of the wave before go on.</summary>
    internal static void Storm(IEnumerable<int> attackers, Vector3 wall)
    {
        if (!Usable)
            return;
        if (_storm == null)
            EndRaid();
        _storm = wall;
        foreach (var id in attackers)
            Raiders.TryAdd(id, (IntPtr.Zero, 0f));
        _raidUntil = Time.realtimeSinceStartup + RaidLasts;
        Say(FormattableString.Invariant($"{Raiders.Count} attackers go for the wall at {wall.x:0} {wall.z:0}"));
    }

    internal static void StormEnds()
    {
        if (_storm != null)
            EndRaid();
    }

    private static Vector3? _storm;

    private static void LeadRaid(float now)
    {
        var weak = _storm ?? new Vector3(_book.X, _book.Y, _book.Z);
        var players = Tribes.PlayerPlaces;
        if (now > _raidUntil)
        {
            EndRaid();
            return;
        }

        var world = VailWorldSimulation.Instance();
        var near = new List<(int Id, VailActor Actor, float Distance)>();
        foreach (var id in Raiders.Keys.ToList())
        {
            var data = world.FindWorldActor(id);
            if (data == null || !data.IsLiving())
            {
                Creatures.Free(Raiders[id].Body);
                Raiders.Remove(id);
                continue;
            }

            if (VailActorManager.FindActiveActor(data) is { } actor && actor != null && Vector3.Distance(actor.transform.position, weak) is var distance and < RaidReach)
                near.Add((id, actor, distance));
        }

        if (near.Count == 0)
            return;
        var wall = Homestead.WeakestWall(weak, 4f);
        if (wall == null)
        {
            // It is broken through, or was taken down: from here on they fight as always.
            Say("the weak place is open or gone");
            var storm = _storm != null;
            EndRaid();
            if (storm)
                return;
            _book.Forget();
            Save();
            return;
        }

        foreach (var (id, actor, distance) in near.OrderBy(r => r.Distance).Take(Breakers))
        {
            var (body, orderedAt) = Raiders[id];
            // A player close by is more important than a wall.
            if (players.Any(p => Vector3.Distance(p, actor.transform.position) < 9f) || Tribes.RunsHome(actor) || Peace.IsCalm(actor))
            {
                if (body != IntPtr.Zero)
                    Creatures.Free(body);
                Raiders[id] = (IntPtr.Zero, orderedAt);
                continue;
            }

            if (Cannibals.Busy(actor) || now - orderedAt < (distance > 5f ? 4f : 7f))
                continue;
            if (Wild.StatOf(actor, "AngerStat") is { } anger && anger._currentValue < 70f)
                anger._currentValue = 70f;
            if (distance > 5f && !(distance < 10f && Creatures.EndsShort(actor) != null))
            {
                if (body == IntPtr.Zero && Creatures.Holds(actor))
                    continue;
                Creatures.Hold(actor, (who, group, _) => Creatures.IsUrgent(group) || Creatures.Refuse(who, group, 1f));
                Raiders[id] = (actor.Pointer, now);
                Creatures.Walk(actor, weak, 5f, 1.8f, "scouts");
                continue;
            }

            if (body != IntPtr.Zero)
                Creatures.Free(body);
            Raiders[id] = (IntPtr.Zero, now);
            if (Hunters.AttackWall(actor, wall.Value.Piece))
                _hits++;
        }
    }

    private static void EndRaid()
    {
        foreach (var (body, _) in Raiders.Values)
        {
            if (body != IntPtr.Zero)
                Creatures.Free(body);
        }

        Raiders.Clear();
        _storm = null;
    }

    // ---- tests ----

    public static string Test(string text)
    {
        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        var hours = Tribes.Book == null ? 0f : Tribes.Hours;
        var state = FormattableString.Invariant($"{_phase}, {(_phase == Scouting.None ? "" : _body != null ? "near, " : "too far for a body, ")}stop {Math.Min(_stop + 1, _round.Count)} of {_round.Count}, looked {_looks} times, in the way {(InTheWay.Count == 0 ? "nothing" : string.Join(", ", InTheWay.OrderByDescending(t => t.Value).Take(5).Select(t => $"{t.Key} {t.Value}")))}, walls seen {_walls}, weakest {_weakest?.Weakness ?? 0f:0.00}, tribe {_book.Tribe} knows a place until {_book.Until - hours:0} h, next in {_book.NextAt - hours:0} h, raiders {Raiders.Count}, sent to walls {_hits}; last: {_last}");
        switch (text)
        {
            case "" or "status":
                return $"INFO {state}";
            case "on" or "off":
                Settings.Scouts.Value = text == "on";
                return $"PASS scouts {text}";
            case "now":
                if (!Usable)
                    return $"FAIL setting {Settings.Scouts.Value}, cannibals {Cannibals.Level}, tribes {Tribes.Book != null}";
                if (BaseNear(LocalPlayer.Transform.position, 30f) == null)
                    return $"FAIL no base here: {Homestead.Pieces(LocalPlayer.Transform.position, 30f).Count} pieces within 30 m";
                _now = true;
                return "PASS somebody comes";
            case "looks":
                return $"{(_phase == Scouting.Looks && _body != null ? "PASS" : "FAIL")} {state}";
            case "walls":
                return $"{(_walls > 0 && _weakest != null ? "PASS" : "FAIL")} {state}";
            case "leave":
                _leaves = true;
                return "PASS he has seen enough";
            case "home":
                if (_phase == Scouting.None)
                    return $"FAIL {state}";
                GotAway();
                Leave();
                return "PASS he is taken for being at home";
            case "knows":
                return $"{(_book.Tribe >= 0 && _book.Knows(_book.Tribe, hours) ? "PASS" : "FAIL")} {state}";
            case "raids":
                return $"{(Raiders.Count > 0 ? "PASS" : "FAIL")} {state}";
            case "closer":
                // From their village they would walk for many minutes.
                var moved = 0;
                foreach (var id in Raiders.Keys.ToList())
                {
                    if (VailWorldSimulation.Instance().FindWorldActor(id) is not { } raider || Wild.OnRing(new Vector3(_book.X, _book.Y, _book.Z), 40f, 55f) is not { } start)
                        continue;
                    raider.Teleport(start, raider.NavGraphMask, raider.AreaMask, null);
                    raider.SetDestination(new Vector3(_book.X, _book.Y, _book.Z), false);
                    moved++;
                }

                return $"{(moved > 0 ? "PASS" : "FAIL")} {moved} raiders are 40 to 55 m from the weak place now";
            case "hits":
                return $"{(_hits > 0 ? "PASS" : "FAIL")} {state}";
            default:
                return "FAIL core scouts status, on, off, now, looks, walls, leave, home, knows, raids, closer, hits";
        }
    }
}
