using Sons.Ai.Vail;
using Sons.Gameplay;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// The old mutants, Armsy and Creepy Virginia: from day 21 on one of them comes about every 5 days, at night, some way off a player.
/// The game has both, with their minds, but never sends them. Skinning one gives 3 mutant armours.
/// The host decides who comes. The amount of armour is set on every PC, because the game reads it where the player skins.
/// </summary>
internal sealed class Mutants : IFeature
{
    private const string DataName = "mutants";
    private const float LookEvery = 5f;
    private const float Nearest = 90f;
    private const float Furthest = 150f;
    private const float Unseen = 160f;
    private const int Tries = 6;

    private static readonly VailActorTypeId[] Kinds = { VailActorTypeId.Armsy, VailActorTypeId.CreepyVirginia };

    public static readonly Type[] GameTypes = { typeof(GatherablePickup), typeof(WorldSimActor), typeof(Sons.Utils.RandomRange) };

    private static MutantDiary _diary;
    private static WorldData _readFrom;
    private static bool _forced;
    private static int _set;
    private float _nextLook;

    public string Name => "old mutants";
    public float Rest => 0.1f;
    public string Doing { get; private set; } = "";
    private static bool Decides => Session.Ready && !BoltNetwork.isClient && LocalPlayer.IsInWorld && Settings.Mutants.Value;

    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return false;
        // The bodies the game makes later are copies of these.
        foreach (var kind in Kinds)
            SetArmour(SonsSdk.ActorTools.GetPrefab(kind));
        if (_set < Kinds.Length)
            CoreLog.Fail($"old mutants: only {_set} of {Kinds.Length} can be skinned for {MutantRules.Armour} armours");
        if (BoltNetwork.isClient)
            return true;
        Read();
        _ = Wild.Ground(LocalPlayer.Transform.position, 12f);
        _ = Wild.PlayersOutside();
        return true;
    }

    public void Reset()
    {
        _diary = null;
        _readFrom = null;
        _forced = false;
        _nextLook = 0f;
    }

    public void Update(float now)
    {
        if (now < _nextLook || !Session.Ready || !LocalPlayer.IsInWorld || Time.timeScale == 0f)
            return;
        _nextLook = now + LookEvery;
        Doing = "bodies";
        foreach (var kind in Kinds)
        {
            // Bodies that were there before the originals were changed.
            if (VailActorManager.GetActiveCountForType(kind) > 0)
                SetArmour(VailActorManager.FindActiveActor(kind));
        }

        if (!Decides)
            return;
        if (_diary == null || Worlds.Data != _readFrom)
            Read();
        var world = VailWorldSimulation.Instance();
        if (_diary.Id != 0)
        {
            Doing = "the one who is here";
            Follow(world);
            return;
        }

        if (_diary.Due < 0f)
        {
            _diary.Due = MutantRules.First(world.DaysPassed, world.TimeInHours, UnityEngine.Random.value);
            Write();
        }

        if (!world.ShouldSpawnEnemies || !MutantRules.Comes(world.DaysPassed, world.TimeInHours, _forced ? 23f : world.HourOfDay, _diary.Due))
            return;
        Doing = "one comes";
        Send(world);
    }

    private static void Read()
    {
        _readFrom = Worlds.Data;
        _diary = MutantDiary.Load(Worlds.Data.Parts.GetValueOrDefault(DataName));
    }

    private static void Write() => Worlds.Data.Parts[DataName] = _diary.Save();

    private static bool SetArmour(VailActor actor)
    {
        var pickup = actor == null || actor._skinningPickup == null ? null : actor._skinningPickup.GetComponentInChildren<GatherablePickup>(true);
        var amount = pickup == null ? null : pickup._amount;
        if (amount == null)
            return false;
        if (amount._min == MutantRules.Armour && amount._max == MutantRules.Armour)
            return true;
        amount._min = amount._max = MutantRules.Armour;
        _set++;
        return true;
    }

    private static void Send(VailWorldSimulation world)
    {
        var players = Wild.PlayersOutside();
        if (players.Count == 0)
            return;
        var player = players[UnityEngine.Random.Range(0, players.Count)];
        for (var i = 0; i < Tries; i++)
        {
            if (Wild.OnRing(player, Nearest, Furthest) is not { } place || players.Any(p => Vector3.Distance(p, place) < Nearest * 0.8f))
                continue;
            var kind = Kinds[UnityEngine.Random.Range(0, Kinds.Length)];
            var data = Wild.Spawn(kind, place);
            if (data == null)
                return;
            // They wander by themselves, the first way leads past the player.
            data.SetDestination(player, false);
            _diary.Id = data.UniqueId;
            _diary.Leaves = world.TimeInHours + MutantRules.StaysHours;
            _diary.Due = MutantRules.Next(world.TimeInHours, UnityEngine.Random.value);
            _diary.Came++;
            _forced = false;
            Write();
            CoreLog.Info(FormattableString.Invariant($"old mutants: {kind} {data.UniqueId} comes on day {world.DaysPassed}, {Vector3.Distance(player, place):0} m from a player; the next one in {(_diary.Due - world.TimeInHours) / 24f:0.0} days"));
            return;
        }
    }

    private static void Follow(VailWorldSimulation world)
    {
        var data = world.FindWorldActor(_diary.Id);
        if (data != null && !data.IsDead())
        {
            if (world.TimeInHours < _diary.Leaves)
                return;
            var place = data.Position();
            if (VailActorManager.FindActiveActor(data) != null || Wild.PlayersOutside().Any(p => Vector3.Distance(p, place) < Unseen))
                return;
            world.RemoveActor(data);
            CoreLog.Info("old mutants: nobody met this one, it is gone");
        }

        _diary.Id = 0;
        Write();
    }

    // ---- tests ----

    public static string Test(string text)
    {
        if (text.StartsWith("armour"))
        {
            var found = Kinds.Select(SonsSdk.ActorTools.GetPrefab).Concat(Kinds.Select(VailActorManager.FindActiveActor)).Where(a => a != null)
                .Select(a => a._skinningPickup == null ? null : a._skinningPickup.GetComponentInChildren<GatherablePickup>(true)).ToList();
            return $"{(found.Count >= Kinds.Length && found.All(p => p != null && p._amount._min == MutantRules.Armour && p._amount._max == MutantRules.Armour) ? "PASS" : "FAIL")} " +
                   $"{string.Join(", ", found.Select(p => p == null ? "no pickup" : $"{p._amount._min} to {p._amount._max} of item {p._itemId}"))}";
        }

        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        if (text is "on" or "off")
        {
            Settings.Mutants.Value = text == "on";
            return $"PASS old mutants: {text}";
        }

        if (_diary == null || !Decides)
            return $"FAIL off: setting {Settings.Mutants.Value}, connection {Session.Ready}";
        var world = VailWorldSimulation.Instance();
        var data = _diary.Id == 0 ? null : world.FindWorldActor(_diary.Id);
        var state = FormattableString.Invariant($"day {world.DaysPassed}, {_diary.Came} came, the next one is due in {(_diary.Due - world.TimeInHours) / 24f:0.0} days, ") +
                    (data == null ? "nobody is here" : FormattableString.Invariant($"{data.TypeId} {data.UniqueId} is {Vector3.Distance(data.Position(), LocalPlayer.Transform.position):0} m away, body {VailActorManager.FindActiveActor(data) != null}"));
        switch (text)
        {
            case "due":
                // Only the waiting is over. The day still counts.
                _forced = true;
                _diary.Due = world.TimeInHours;
                return $"PASS {state}";
            case "none":
                return $"{(_diary.Came == 0 && data == null ? "PASS" : "FAIL")} {state}";
            case "came":
                return $"{(_diary.Came > 0 && data != null ? "PASS" : "FAIL")} {state}";
            case "status":
                return $"INFO {state}";
            default:
                return "FAIL core mutants on, off, status, due, none, came, armour";
        }
    }
}
