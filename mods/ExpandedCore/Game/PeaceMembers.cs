using Sons.Ai.Vail;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Friends of the players who died are replaced: after a while somebody new lives in a camp of their tribe. Only the host does it, the
/// new one is a character of the game's own world, so he is saved with it and guests see him like everybody else.
/// Who died is kept in <see cref="PeaceBook"/>, how long it takes in <see cref="PeaceRules"/>.
/// </summary>
internal static class PeaceMembers
{
    private const float LookEvery = 5f;
    private const float TryAgain = 30f;

    private static float _nextLook;
    /// <summary>For tests: the last one who came.</summary>
    private static int? _last;
    private static int _lastTribe;

    public static void Reset()
    {
        _nextLook = 0f;
        _last = null;
    }

    public static void Update(float now)
    {
        if (now < _nextLook)
            return;
        _nextLook = now + LookEvery;
        if (Peace.Book is not { } book || book.Dead.Count == 0)
            return;
        var hours = Tribes.Hours;
        if (book.Due(hours) is not { } dead)
            return;
        // The villages are only looked through while somebody can come.
        _nextLook = now + TryAgain;
        var players = Tribes.PlayerPlaces;
        if (players.Count == 0)
            return;
        var from = new Vector3(dead.X, 0f, dead.Z);
        var homes = Tribes.HomesOf(dead.Tribe).Select(v => (Village: v, Place: v.GetCenterPosition())).ToList();
        var people = People();
        var chosen = PeaceRules.HomeForNew(homes.Select(h => (Tactics.Distance(h.Place.x, h.Place.z, from.x, from.z), people.GetValueOrDefault(h.Village.GetFamilyId()), players.Min(p => Tactics.Distance(p.x, p.z, h.Place.x, h.Place.z)))).ToList());
        if (chosen == null)
        {
            Peace.Note("nobody new comes: every camp is full");
            Done(book, dead, hours);
            return;
        }

        if (chosen < 0)
            return; // Not before somebody's eyes: later.
        var home = homes[chosen.Value];
        if (Place(home.Place) is not { } place)
            return;
        if (Wild.Spawn(Kind(dead.Type), place, home.Village.GetFamilyId()) is not { } data)
            return;
        (_last, _lastTribe) = (data.UniqueId, dead.Tribe);
        Done(book, dead, hours);
        Peace.Count.Joined++;
        Peace.Note(FormattableString.Invariant($"{data.TypeId} {data.UniqueId} is new in the camp at {home.Place.x:0} {home.Place.z:0}, {homes.Count} camps, now {people.GetValueOrDefault(home.Village.GetFamilyId()) + 1} people there"));
        if (dead.Tribe == book.Ally)
            Peace.Say("Somebody new has joined the tribe of your allies.");
    }

    /// <summary>The living of each family. The village's own number only has those whom its spawners made (probably, read in the calls), so ours might be missing.</summary>
    private static Dictionary<int, int> People()
    {
        var people = new Dictionary<int, int>();
        foreach (var actor in VailWorldSimulation.Instance().GetAllActors())
        {
            if (actor != null && actor.FamilyId is not 0 and var family && actor.IsLiving())
                people[family] = people.GetValueOrDefault(family) + 1;
        }

        return people;
    }

    private static void Done(PeaceBook book, Fallen dead, float hours)
    {
        book.Replaced(dead, hours);
        Peace.Changed();
    }

    private static Vector3? Place(Vector3 camp)
    {
        for (var i = 0; i < 8; i++)
        {
            if (Wild.OnRing(camp, 3f, 14f) is { } place)
                return place;
        }

        return Wild.Ground(camp, 25f);
    }

    /// <summary>The same as the one who died, a normal man when the game does not know that kind any more.</summary>
    private static VailActorTypeId Kind(int type) =>
        SonsSdk.ActorTools.GetPrefab((VailActorTypeId)type) != null ? (VailActorTypeId)type : Peace.GuardKinds[UnityEngine.Random.Range(0, Peace.GuardKinds.Length)];

    // ---- tests ----

    public static string Describe() => Peace.Book is not { } book ? "" :
        $"waiting for somebody new: {(book.Dead.Count == 0 ? "none" : string.Join(", ", book.Dead.Select(d => FormattableString.Invariant($"tribe {d.Tribe} since {d.At:0.0} h"))))}, now {Tribes.Hours:0.0} h; the last who came: {_last?.ToString() ?? "none"}";

    /// <returns>Null when it is no word of this class.</returns>
    public static string Test(string what)
    {
        if (what is not ("lose" or "member" or "visit"))
            return null;
        if (BoltNetwork.isClient || Peace.Book is null)
            return "FAIL only the host knows, and only while peace is on";
        if (what == "lose")
        {
            // Not by a player, as when an enemy kills him.
            var me = LocalPlayer.Transform.position;
            var friend = Peace.Allies.Where(a => Wild.HasBody(a.Actor, a.Id) && !a.Actor.IsDead()).MinBy(a => Vector3.Distance(a.Position, me));
            if (friend == null)
                return "FAIL no ally is near";
            friend.Actor._damageByPlayer = 0f;
            friend.Actor.DamageActor(friend.Actor.GetHealth() + 1f, false);
            return $"PASS {friend.Name} got a deadly blow";
        }

        if (_last is not { } id || VailWorldSimulation.Instance().FindWorldActor(id) is not { } data || !data.IsLiving())
            return $"FAIL nobody new is alive; {Describe()}";
        var body = VailActorManager.FindActiveActor(data);
        var place = body != null ? body.transform.position : data.Position();
        if (what == "visit")
            return Wild.PutPlayer(place, 30f);
        var tribe = Peace.FriendOf(id)?.Tribe ?? Tribes.TribeHere(place);
        return FormattableString.Invariant($"{(tribe == _lastTribe ? "PASS" : "FAIL")} {data.TypeId} {id} of family {data.FamilyId} at {place.x:0} {place.z:0} belongs to tribe {tribe}, wanted {_lastTribe}, {(body == null ? "no body" : "has a body")}");
    }
}
