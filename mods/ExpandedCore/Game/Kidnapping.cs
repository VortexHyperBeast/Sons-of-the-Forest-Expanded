using Sons.Ai.Vail;
using Sons.Gameplay;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// A hostile tribe may pull Kelvin away when he is down and nobody helps him. Hurt the kidnapper or catch up with him, and he lets go.
/// Otherwise Kelvin sits in one of their camps, guarded, and is on the map until somebody helps him up there. The rules are in <see cref="KidnapRules"/>.
/// </summary>
internal sealed class Kidnapping : IFeature
{
    private const string DataName = "kidnapping", PlaceName = "kelvin-prisoner";
    private const string MapKey = "kelvin:prisoner";
    private const int MapColor = 2; // Orange, of MapArt.Colors.
    private const float LooksEvery = 0.25f;
    private const float KeepsEvery = 5f;
    private const float MapEvery = 1f;
    private const float PullSpeed = 2.4f;
    private const float Behind = 1.1f;
    private const float Strays = 30f;
    private const float NearEnough = 4.5f; // Kelvin lies where nobody can walk.
    private const float LongestApproach = 25f;

    private static readonly SafeMode Safe = new();
    private static Captive _captive = new();
    private static WorldData _readFrom;
    private static VailActor _kidnapper;
    private static int _kidnapperId;
    private static float _kidnapperHealth, _began, _orderedAt;
    private static bool _pulls;
    private static Vector3 _camp;
    private static bool _forced;
    private static bool _listens;
    private static string _failed = "-";

    private float _nextLook, _nextKeep, _nextMap;
    private float _aloneSince = -1f, _besideSince = -1f;
    private bool _rolled;
    private string _shown;

    public string Name => "kidnapping";
    public float Rest => 0.1f;
    public string Doing { get; private set; } = "";
    private static bool Usable => Settings.Kidnapping.Value && !Safe.Off && Kelvin.On && Tribes.Book != null;

    /// <summary>He is a prisoner or is just being pulled away: nobody else leads him.</summary>
    public static bool HasHim => _captive.State != Captivity.Free;
    public static bool Holds => _captive.State == Captivity.Held;

    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return false;
        if (!BoltNetwork.isClient && Tribes.Book != null)
        {
            // The first look costs compiling.
            var here = LocalPlayer.Transform.position;
            _ = (Taker(here).Actor, KidnapRules.Camp(CampsOf(Tribes.Book.TribeAt(here.x, here.z)).Select(c => Vector3.Distance(c, here)).ToList()));
        }

        _ = (new Captive().ToString(), Captive.PlaceOf("1,2"), KidnapRules.Camp(new[] { 1f, 200f }));
        return true;
    }

    public void Reset()
    {
        Safe.Reset();
        LetGo();
        _captive = new Captive();
        _readFrom = null;
        _forced = false;
        (_nextLook, _nextKeep, _nextMap) = (0f, 0f, 0f);
        (_aloneSince, _besideSince, _rolled) = (-1f, -1f, false);
        if (_shown != null)
            MapLayer.Hide(MapKey);
        _shown = null;
    }

    public void Update(float now)
    {
        if (now < _nextLook || !Session.Ready || !PlayerView.IsThere)
            return;
        _nextLook = now + LooksEvery;
        if (now >= _nextMap)
        {
            _nextMap = now + MapEvery;
            Doing = "map";
            ShowOnMap();
        }

        if (BoltNetwork.isClient || Time.timeScale == 0f || Tribes.Book == null || !Kelvin.On)
            return;
        if (_readFrom != Worlds.Data)
        {
            _readFrom = Worlds.Data;
            _captive = Captive.Read(Worlds.Data.Parts.GetValueOrDefault(DataName));
            Publish();
        }

        switch (_captive.State)
        {
            case Captivity.Dragged:
                Doing = "pulls him away";
                Drag(now);
                break;
            case Captivity.Held when now >= _nextKeep || _besideSince >= 0f:
                _nextKeep = now + (_captive.Guarded ? 1f : KeepsEvery);
                Doing = "keeps him";
                Keep(now);
                break;
            case Captivity.Free when Usable:
                Doing = "looks for a chance";
                Look(now);
                break;
        }
    }

    private static void Save() => Worlds.Data.Parts[DataName] = _captive.ToString();

    private static void Publish()
    {
        if ((Session.State.Get(PlaceName) ?? "") != _captive.Place)
            Session.State.Set(PlaceName, _captive.Place);
    }

    /// <summary>On every PC, also for somebody who joins later.</summary>
    private void ShowOnMap()
    {
        var text = Session.State.Get(PlaceName) ?? "";
        if (text == (_shown ?? ""))
            return;
        _shown = text;
        if (Captive.PlaceOf(text) is { } place)
            MapLayer.Show(MapKey, Mark.Symbol((int)place.X, (int)place.Z, Symbols.Find("help"), MapColor, "Kelvin"));
        else
            MapLayer.Hide(MapKey);
    }

    // ---- taking him ----

    private static float PlayerFrom(Vector3 place) => Kelvin.People.Where(p => !p.Dying).Select(p => Vector3.Distance(p.Position, place)).DefaultIfEmpty(999f).Min();

    private void Look(float now)
    {
        if (Kelvin.Body is not { } him || him == null || !Kelvin.Falls.Down)
        {
            (_aloneSince, _rolled) = (-1f, false);
            return;
        }

        var place = him.transform.position;
        if (PlayerFrom(place) < KidnapRules.PlayerKeepsAway && !_forced)
        {
            _aloneSince = -1f;
            return;
        }

        if (_aloneSince < 0f)
            _aloneSince = now;
        if (!_forced && (_rolled || now - _aloneSince < KidnapRules.LeftAloneFor || Tribes.Hours < _captive.NextAt))
            return;
        var taker = Taker(place);
        if (taker.Actor == null)
            return;
        var camps = CampsOf(taker.Tribe);
        var camp = KidnapRules.Camp(camps.Select(c => Vector3.Distance(c, place)).ToList());
        _rolled = true;
        if (camp < 0 || (!_forced && !Tribes.ByChance(KidnapRules.Chance(Tribes.HatredOf(taker.Tribe)))))
        {
            Kelvin.Note("nobody takes him this time");
            return;
        }

        _forced = false;
        Begin(taker.Actor, taker.Id, taker.Tribe, camps[camp], now);
    }

    private static (VailActor Actor, int Id, int Tribe, float Distance) Taker(Vector3 place) =>
        Tribes.NearPeople.Where(p => p.Tribe >= 0 && !p.Actor.IsDead() && !Peace.IsAtPeace(p.Tribe) && !Peace.IsCalm(p.Actor) && !Tribes.RunsHome(p.Actor) && !Creatures.Holds(p.Actor) && !Cannibals.Busy(p.Actor))
            .Select(p => (p.Actor, p.Id, p.Tribe, Distance: Vector3.Distance(p.Actor.transform.position, place)))
            .Where(p => p.Distance < KidnapRules.KidnapperWithin * (_forced ? 2.5f : 1f)).OrderBy(p => KidnapRules.Prefers(p.Distance, PlayerFrom(p.Actor.transform.position))).FirstOrDefault();

    private static List<Vector3> CampsOf(int tribe) => Tribes.Camps.Where(c => c.Tribe == tribe).Select(c => c.Place).ToList();

    private static void Begin(VailActor taker, int id, int tribe, Vector3 camp, float now)
    {
        (_kidnapper, _kidnapperId, _kidnapperHealth, _camp) = (taker, id, taker.GetHealth(), camp);
        (_began, _orderedAt, _pulls) = (now, 0f, false);
        _captive.Drag(tribe, Tribes.Hours);
        Cannibals.LetGo(taker);
        Creatures.Hold(taker, (actor, group, _) => Creatures.IsUrgent(group) || Creatures.Refuse(actor, group, 1.5f));
        Kelvin.Note(FormattableString.Invariant($"{taker.TypeId} {id} comes to take him to {camp.x:0} {camp.z:0}"));
    }

    private static void Drag(float now)
    {
        if (Kelvin.Body is not { } him || him == null || !Kelvin.Falls.Down)
        {
            Escapes(null, "he is not down any more");
            return;
        }

        if (!Wild.HasBody(_kidnapper, _kidnapperId) || _kidnapper.IsDead() || _kidnapper.IsDying())
        {
            Escapes(_pulls ? "The one who pulled Kelvin away is dead. Help Kelvin up." : null, "the kidnapper is dead or gone");
            return;
        }

        var place = _kidnapper.transform.position;
        var (player, beside) = (PlayerFrom(place), PlayerFrom(him.transform.position));
        var lost = (_kidnapperHealth - _kidnapper.GetHealth()) / Math.Max(1f, _kidnapper.GetMaxHealth());
        if (KidnapRules.LetsGo(_pulls, lost, player, beside))
        {
            Escapes(_pulls ? "Kelvin was dropped. Help him up." : null, FormattableString.Invariant($"the kidnapper lost {lost * 100f:0} % of his health, nearest player {player:0} m from him, {beside:0} m from Kelvin"));
            return;
        }

        if (!_pulls)
        {
            var body = him.transform.position;
            var left = Vector3.Distance(place, body);
            if (left < 2f || (left < NearEnough && Creatures.EndsShort(_kidnapper) != null))
            {
                (_pulls, _began, _orderedAt) = (true, now, 0f);
                Listen(true);
                Kelvin.Tell("Kelvin is being pulled away! Stop them before they are gone.");
            }
            else if (now - _began > LongestApproach)
            {
                Escapes(null, FormattableString.Invariant($"the kidnapper did not get to him in time, {left:0} m left, {Creatures.WhyNot(_kidnapper)}"));
            }
            else if (!Cannibals.Busy(_kidnapper) && (now - _orderedAt > 3f || Creatures.Stands(_kidnapper) && now - _orderedAt > 1f))
            {
                _orderedAt = now;
                Creatures.Walk(_kidnapper, body, 5f, 1.4f, "kidnapping");
            }

            return;
        }

        if (KidnapRules.IsAway(player, now - _began))
        {
            TakeAway();
            return;
        }

        if (Cannibals.Busy(_kidnapper) || (now - _orderedAt < 4f && !Creatures.Stands(_kidnapper)) || now - _orderedAt < 1f)
            return;
        _orderedAt = now;
        Creatures.Walk(_kidnapper, WayFrom(place), PullSpeed, 1.5f, "kidnapping");
    }

    /// <summary>Towards the camp, but not towards a player.</summary>
    private static Vector3 WayFrom(Vector3 place)
    {
        var home = (_camp - place).normalized;
        var away = Vector3.zero;
        foreach (var person in Kelvin.People.Where(p => !p.Dying))
            away += (place - person.Position).normalized / Math.Max(5f, Vector3.Distance(place, person.Position)) * 20f;
        var way = home + away;
        way.y = 0f;
        way = way.magnitude < 0.1f ? home : way.normalized;
        foreach (var angle in new[] { 0f, 35f, -35f, 75f, -75f, 130f })
        {
            if (Wild.Ground(place + Quaternion.Euler(0f, angle, 0f) * way * 25f, 6f) is { } ground && Wild.AreaAt(ground) == Wild.AreaAt(place))
                return ground;
        }

        return _camp;
    }

    /// <summary>His body lies behind the one who pulls, after everybody has moved.</summary>
    private static void Pull()
    {
        if (!_pulls || _captive.State != Captivity.Dragged || Kelvin.Body is not { } him || him == null || _kidnapper == null)
            return;
        var by = _kidnapper.transform;
        him.SetPositionAndRotation(by.position - by.forward * Behind, Quaternion.LookRotation(by.forward), true);
    }

    private static void Listen(bool on)
    {
        if (on == _listens)
            return;
        _listens = on;
        if (on)
            Creatures.Moved += Pull;
        else
            Creatures.Moved -= Pull;
    }

    private static void LetGo()
    {
        Listen(false);
        if (_kidnapper is { } taker)
            Creatures.Free(taker.Pointer);
        (_kidnapper, _pulls) = (null, false);
    }

    /// <summary>He was dropped, or nobody got him at all.</summary>
    private static void Escapes(string news, string why)
    {
        Kelvin.Note($"not kidnapped: {why}");
        _failed = why;
        LetGo();
        var before = _captive.NextAt;
        _captive.Free(Tribes.Hours);
        if (news == null)
            _captive.NextAt = before;
        else
            Kelvin.Tell(news);
        Save();
        Publish();
    }

    private static void TakeAway()
    {
        var (him, tribe, hours) = (Kelvin.Body, _captive.Tribe, Tribes.Hours);
        var place = Wild.Ground(_camp + new Vector3(3f, 0f, 3f), 15f) ?? _camp;
        if (_kidnapper.GetWorldSimActor() is { } taker)
            taker.SetDestination(place, false);
        LetGo();
        Kelvin.Falls.Leave();
        _captive.Hold(tribe, place.x, place.y, place.z, hours);
        SitDown(him, Kelvin.Orders);
        Orders.Told(him, "kidnapping", "is taken to the camp");
        him.SetPositionAndRotation(place, him.transform.rotation, true);
        Kelvin.Book.Encourage(-6f);
        Save();
        Publish();
        Kelvin.Tell($"Kelvin is gone. {Peace.NameOf(tribe)} holds him in a camp, see the map.");
    }

    // ---- keeping him ----

    /// <summary>The game's own state of the time after the crash: he sits, takes no damage, and can be helped up.</summary>
    private static void SitDown(VailActor him, Robby orders)
    {
        if (orders._injuredState == Robby.InjuredState.Injured)
            return;
        if (Wild.StatOf(him, "HealthStat") is { } health && health._currentValue < 0.5f * health._max)
            health.SetCurrentValue(0.5f * health._max);
        orders.SetInjuredState(Robby.InjuredState.Injured);
    }

    private void Keep(float now)
    {
        var camp = new Vector3(_captive.X, _captive.Y, _captive.Z);
        var hours = Tribes.Hours;
        if (!Settings.Kidnapping.Value || Peace.IsAtPeace(_captive.Tribe))
        {
            GoesHome(Settings.Kidnapping.Value ? $"{Peace.NameOf(_captive.Tribe)} let Kelvin go." : "Kelvin is back.");
            return;
        }

        if (hours - _captive.Since > KidnapRules.EscapesAfter)
        {
            GoesHome("Kelvin got away from the camp by himself. He is weak.");
            return;
        }

        var players = Tribes.PlayerPlaces;
        var nearest = players.Count == 0 ? 999f : players.Min(p => Vector3.Distance(p, camp));
        if (!_captive.Guarded && nearest < KidnapRules.GuardsComeAt)
            Guard(camp, hours, KidnapRules.Guards(players.Count(p => Vector3.Distance(p, camp) < KidnapRules.GuardsComeAt + 70f)));
        var him = VailActorManager.FindActiveActor(VailActorTypeId.Robby);
        if (him == null)
        {
            if (Wild.Find(VailActorTypeId.Robby) is { } data && Vector3.Distance(data.Position(), camp) > Strays)
                data.Teleport(camp, data.NavGraphMask, data.AreaMask, null);
            return;
        }

        if (Kelvin.Orders is not { } orders || orders == null)
            return;
        if (orders._injuredState == Robby.InjuredState.GettingUp)
            return; // A player is helping him up with the game's own prompt.
        SitDown(him, orders);
        var place = him.transform.position;
        if (Vector3.Distance(place, camp) > Strays)
        {
            Orders.Told(him, "kidnapping", "back to the camp");
            him.SetPositionAndRotation(camp, him.transform.rotation, true);
            return;
        }

        var beside = Kelvin.People.Where(p => !p.Dying).OrderBy(p => Vector3.Distance(p.Position, place)).FirstOrDefault();
        if (beside == null || Vector3.Distance(beside.Position, place) > KidnapRules.FreesWithin)
        {
            _besideSince = -1f;
            return;
        }

        if (_besideSince < 0f)
        {
            _besideSince = now;
            Kelvin.Tell("Freeing Kelvin...");
        }

        if (now - _besideSince < KidnapRules.FreesSeconds)
            return;
        _besideSince = -1f;
        orders.SetInjuredState(Robby.InjuredState.None);
        orders.EnableActorCollisionAndLook(true);
        HelpedUp(beside);
    }

    /// <summary>With the game's own prompt or by standing next to him.</summary>
    public static void HelpedUp(Kelvin.Person who)
    {
        if (!Holds)
            return;
        _captive.Free(Tribes.Hours);
        Save();
        Publish();
        Kelvin.Book.Like(who.Key, 15f);
        Kelvin.Tell("Kelvin is free again!");
        if (Kelvin.Body is { } him && him != null && him.GetState()?._name == "Injured" && Kelvin.Orders._injuredState == Robby.InjuredState.None)
            him.SetCurrentState(State.World, false);
        Kelvin.Orders?.ServerGiveOrders(Robby.OrderType.Follow, 0, 0, who.Body);
    }

    /// <summary>Back to a player, not before anybody's eyes.</summary>
    private static void GoesHome(string news)
    {
        var players = Wild.PlayersOutside();
        if (players.Count == 0)
            return; // Later.
        Vector3? place = null;
        for (var i = 0; i < 8 && place == null; i++)
            place = Wild.OnRing(players[0], 30f, 45f);
        if (place is not { } to)
            return;
        _captive.Free(Tribes.Hours);
        Save();
        Publish();
        var him = VailActorManager.FindActiveActor(VailActorTypeId.Robby);
        if (him != null)
        {
            if (Kelvin.Orders is { } orders && orders != null)
            {
                orders.SetInjuredState(Robby.InjuredState.None);
                orders.EnableActorCollisionAndLook(true);
            }

            him.SetPositionAndRotation(to, him.transform.rotation, true);
        }
        else if (Wild.Find(VailActorTypeId.Robby) is { } data)
        {
            data.SetState(State.World);
            data.Teleport(to, data.NavGraphMask, data.AreaMask, null);
        }

        Kelvin.Tell(news);
    }

    private static void Guard(Vector3 camp, float hours, int guards)
    {
        var came = 0;
        for (var i = 0; i < 12 && came < guards; i++)
        {
            if (Wild.OnRing(camp, 8f, 18f) is not { } place || Wild.Spawn(Peace.GuardKinds[came % Peace.GuardKinds.Length], place) is not { } data)
                continue;
            if (Peace.Book != null)
                Peace.Joins(data.UniqueId, _captive.Tribe, hours + 24f);
            came++;
        }

        _captive.Guarded = true;
        Save();
        Kelvin.Note($"{came} guards in the camp");
    }

    // ---- tests ----

    public static string Test(string text)
    {
        if (BoltNetwork.isClient)
            return $"INFO {(Captive.PlaceOf(Session.State.Get(PlaceName)) is { } seen ? $"held at {seen.X:0} {seen.Z:0}" : "free")}, on the map {MapLayer.Shown.ContainsKey(MapKey)}";
        var state = FormattableString.Invariant($"{_captive.State}{(_captive.State == Captivity.Dragged ? _pulls ? $", pulled, player {PlayerFrom(_kidnapper == null ? Vector3.zero : _kidnapper.transform.position):0} m" : ", somebody comes" : "")}, tribe {_captive.Tribe}, camp {_captive.X:0} {_captive.Z:0}, since {(Tribes.Book == null ? 0f : Tribes.Hours - _captive.Since):0.0} h, guarded {_captive.Guarded}, on the map {MapLayer.Shown.ContainsKey(MapKey)}, his state {(Kelvin.Body is { } him && him != null ? him.GetState()?._name : "no body")}, last failed because: {_failed}");
        switch (text)
        {
            case "":
            case "status":
                return $"INFO {state}";
            case "on" or "off":
                Settings.Kidnapping.Value = text == "on";
                return $"PASS kidnapping {text}";
            case "now":
                if (!Usable || Kelvin.Body == null)
                    return $"FAIL setting {Settings.Kidnapping.Value}, Kelvin {Kelvin.On}, his body {Kelvin.Body != null}, tribes {Tribes.Book != null}";
                (_forced, _failed) = (true, "-");
                return "PASS the next hostile one within 50 m takes him when he is down";
            case "pulled":
                return $"{(_captive.State == Captivity.Dragged && _pulls && Kelvin.Body is { } body && _kidnapper != null && Vector3.Distance(body.transform.position, _kidnapper.transform.position) < 2.5f ? "PASS" : "FAIL")} {state}";
            case "gone":
                if (_captive.State != Captivity.Dragged || !_pulls)
                    return $"FAIL {state}";
                TakeAway();
                return "PASS taken to the camp";
            case "held":
                return $"{(Holds && MapLayer.Shown.ContainsKey(MapKey) ? "PASS" : "FAIL")} {state}";
            case "sits":
                return $"{(Holds && Kelvin.Body is { } sitting && sitting != null && sitting.GetState()?._name == "Injured" && Vector3.Distance(sitting.transform.position, new Vector3(_captive.X, _captive.Y, _captive.Z)) < Strays ? "PASS" : "FAIL")} {state}";
            case "guarded":
                return $"{(_captive.Guarded ? "PASS" : "FAIL")} {state}";
            case "free":
                return $"{(_captive.State == Captivity.Free && !MapLayer.Shown.ContainsKey(MapKey) ? "PASS" : "FAIL")} {state}";
            case "saved":
                return $"{(Captive.Read(Worlds.Data.Parts.GetValueOrDefault(DataName)).State == (Holds ? Captivity.Held : Captivity.Free) ? "PASS" : "FAIL")} {Worlds.Data.Parts.GetValueOrDefault(DataName)}";
            case "old":
                _captive.Hold(_captive.Tribe, _captive.X, _captive.Y, _captive.Z, Tribes.Hours - KidnapRules.EscapesAfter - 1f);
                return "PASS he has been there for days";
            case "goto":
                if (!Holds)
                    return $"FAIL {state}";
                LocalPlayer.Transform.position = (Wild.Ground(new Vector3(_captive.X + 1f, 0f, _captive.Z + 1f), 15f) ?? new Vector3(_captive.X, _captive.Y, _captive.Z)) + Vector3.up;
                return "PASS the player is in the camp";
            case "bring":
                // Away from the player, who would only draw him into a fight.
                if (Kelvin.Body is not { } lies || lies == null || (_kidnapper ?? Taker(lies.transform.position).Actor) is not { } comes || comes == null)
                    return $"FAIL nobody hostile is near who could take him, {state}";
                var from = lies.transform.position - LocalPlayer.Transform.position;
                from.y = 0f;
                if (Wild.Ground(lies.transform.position + from.normalized * 9f, 5f) is not { } start)
                    return "FAIL no ground behind him";
                comes.SetPositionAndRotation(start, Quaternion.LookRotation(-from.normalized), true);
                return FormattableString.Invariant($"PASS {comes.TypeId} stands {Vector3.Distance(start, lies.transform.position):0} m from him, the player {PlayerFrom(start):0} m");
            case "stepaway":
                return Kelvin.Body is { } left && left != null ? Wild.PutPlayer(left.transform.position, 26f) : $"FAIL {state}";
            case "beside":
                if (Kelvin.Body is not { } there || there == null)
                    return $"FAIL {state}";
                LocalPlayer.Transform.position = there.transform.position + there.transform.forward * 1.2f + Vector3.up * 0.5f;
                return "PASS the player stands next to him";
            default:
                return "FAIL core kidnap status, on, off, now, pulled, gone, held, sits, guarded, free, saved, old, bring, stepaway, goto, beside";
        }
    }
}
