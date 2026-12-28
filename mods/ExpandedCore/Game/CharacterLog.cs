using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Ai.Vail;
using Sons.Multiplayer;
using Sons.StatSystem;
using Sons.Wearable.Armour;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Read only. Writes what the characters near this PC's player feel and do to a table, a few characters per frame.
/// The network id is the same on every PC, so the tables of host and guest can be compared.
/// </summary>
internal sealed class CharacterLog : IFeature
{
    private const float PassEvery = 2f;
    private const float PassEveryAtRest = 8f; // Looking at everybody near is the dearest thing it does.
    private const float WorldEvery = 30f;
    private const float Range = 100f;
    private const string FearName = "FearStat";
    private const string AngerName = "AngerStat";
    private const int MostCharacters = 40;
    private const int PerFrame = 3;
    private const string Head = "time;role;kind;uid;net;type;class;family;state;health;max;fear;anger;scared;angry;likes_player;x;y;z;distance;armour;dead";

    /// <summary>The first use of a game type costs up to 80 ms. Done while the loading screen is up, nobody notices.</summary>
    private static readonly Type[] GameTypes =
    {
        typeof(VailActorManager), typeof(VailActor), typeof(WorldSimActor), typeof(State), typeof(VailStatsManager), typeof(StatsManager), typeof(Stat),
        typeof(VailWorldSimulation), typeof(BoltEntity), typeof(MultiplayerUtilities), typeof(IPlayerState), typeof(Bolt.NetworkArray_Integer), typeof(PlayerArmourSystem),
    };

    /// <summary>What does not change for a character, so that it is looked up only once.</summary>
    private sealed class Known
    {
        public string Type;
        public string Class;
        public bool Cannibal;
        public string Net = "";
        public Stat Fear;
        public Stat Anger;
    }

    /// <param name="Fear">0 to 100, or -1 when unknown, as always on a guest.</param>
    public readonly record struct Mood(bool Cannibal, int Family, float Fear, float Anger, Vector3 Position);

    private readonly string _folder;
    private readonly Dictionary<int, Known> _known = new();
    private readonly HashSet<string> _described = new();
    private readonly Queue<VailActor> _todo = new();
    private readonly StringBuilder _lines = new();
    private Dictionary<int, Mood> _building = new();
    private string _file;
    private float _nextPass;
    private float _nextWorld;
    private volatile bool _writing;
    private bool _playersFailed;
    private bool _playersNext;
    private PlayerArmourSystem _armour;

    public CharacterLog(string folder) => _folder = folder;

    public string Name => "character log";
    public float Rest => _todo.Count > 0 ? 0f : 0.1f;

    public string Doing { get; private set; } = "";

    /// <summary>Call while the world loads.</summary>
    public static void Warm()
    {
        foreach (var type in GameTypes.Concat(Rescue.GameTypes).Concat(Guns.GameTypes).Concat(LegShots.GameTypes).Concat(Virginia.GameTypes).Concat(Cannibals.GameTypes).Concat(Tribes.GameTypes).Concat(Kelvin.GameTypes).Concat(Homestead.GameTypes).Concat(Repairs.GameTypes).Concat(Traps.GameTypes).Concat(Carts.GameTypes).Concat(KnightV.GameTypes).Concat(Logs.GameTypes).Concat(Goggles.GameTypes).Concat(Torch.GameTypes).Concat(PlacedTorches.GameTypes).Concat(KnightBag.GameTypes).Concat(ViewDistance.GameTypes).Concat(RiverLogs.GameTypes).Concat(Mutants.GameTypes).Concat(Ziplines.GameTypes).Concat(Bears.GameTypes))
            RuntimeHelpers.RunClassConstructor(type.TypeHandle);
        KillWatch.Warm();
    }

    /// <summary>Everybody seen in the last finished pass, by unique id.</summary>
    public Dictionary<int, Mood> Moods { get; private set; } = new();

    public int Passes { get; private set; }

    public void Reset()
    {
        _file = null;
        _known.Clear();
        _described.Clear();
        _todo.Clear();
        _lines.Clear();
        _building.Clear();
        Moods.Clear();
        Passes = 0;
        _armour = null;
        _playersFailed = false;
        KillWatch.Reset();
    }

    /// <summary>One whole pass in one frame, right after loading: the first look at a character and at the players takes up to 50 ms each.</summary>
    public bool Prepare()
    {
        if (!Active)
            return false;
        Start();
        Collect();
        if (_todo.Count == 0)
        {
            // Nobody is near, then somebody far away will do.
            foreach (var actor in VailActorManager.GetActiveActors())
            {
                if (actor == null)
                    continue;
                _todo.Enqueue(actor);
                break;
            }
        }

        while (_todo.Count > 0)
            Add(_todo.Dequeue());
        AddWorld();
        TryAddPlayers();
        // The first look at another player would come when somebody joins. The own state is of the same kind.
        var me = LocalPlayer.Entity;
        if (BoltNetwork.isRunning && me != null && me.isAttached && me.GetState<IPlayerState>().PlayerArmourIds is { Length: > 0 } armour)
            _ = armour[0];
        Finish();
        return true;
    }

    private static bool Active => Settings.CharacterLogOn && Session.Ready && LocalPlayer.IsInWorld;

    public void Update(float now)
    {
        if (!Active)
            return;
        Doing = "kill watch";
        KillWatch.Update(now, Moods);

        if (_todo.Count > 0)
        {
            Doing = "characters";
            var met = _known.Count;
            // A new character takes longer, so it is the last one in this frame.
            for (var i = 0; i < PerFrame && _todo.Count > 0 && met == _known.Count; i++)
                Add(_todo.Dequeue());
            if (_todo.Count == 0)
                Finish();
        }
        else if (now >= _nextPass)
        {
            _nextPass = now + (KillWatch.IsWatching ? PassEvery : PassEveryAtRest);
            Doing = "who is near";
            Collect();
        }
        else if (now >= _nextWorld)
        {
            _nextWorld = now + WorldEvery;
            _playersNext = !_playersFailed;
            Doing = "island anger";
            AddWorld();
        }
        else if (_playersNext)
        {
            _playersNext = false;
            Doing = "players";
            TryAddPlayers();
        }
    }

    private void Start()
    {
        Directory.CreateDirectory(_folder);
        _file = Path.Combine(_folder, $"characters-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        File.WriteAllText(_file, Head + Environment.NewLine);
        CoreLog.Info($"character log: writing {Path.GetFileName(_file)}");
    }

    private void Collect()
    {
        var center = LocalPlayer.Transform.position;
        var near = new List<(float Distance, VailActor Actor)>();
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null)
                continue;
            var distance = Vector3.Distance(actor.transform.position, center);
            if (distance <= Range)
                near.Add((distance, actor));
        }

        foreach (var (_, actor) in near.OrderBy(n => n.Distance).Take(MostCharacters))
            _todo.Enqueue(actor);
        if (_todo.Count == 0)
            Finish();
    }

    private void Add(VailActor actor)
    {
        if (actor == null) // Went away since the pass began.
            return;
        var data = actor.GetWorldSimActor();
        var uid = data is { UniqueId: not 0 } ? data.UniqueId : -Math.Abs(actor.GetInstanceID()); // Guests may not know the real one.
        if (!_known.TryGetValue(uid, out var known))
            _known[uid] = known = Meet(actor);

        var position = actor.transform.position;
        var family = actor.FamilyId;
        var fear = known.Fear?._currentValue ?? -1f;
        var anger = known.Anger?._currentValue ?? -1f;
        var dead = actor.IsDead();
        if (!dead)
            _building[uid] = new Mood(known.Cannibal, family, fear, anger, position);
        Line("npc", uid, known.Net, known.Type, known.Class, family, actor.GetState()?._name, Number(actor.GetHealth()), Number(actor.GetMaxHealth()),
            Number(fear), Number(anger), Flag(actor.IsScared()), Flag(actor.IsAngry()), data?.GetPlayerSentimentLevel(),
            Number(position.x), Number(position.y), Number(position.z), Number(Vector3.Distance(position, LocalPlayer.Transform.position)), "", Flag(dead));
    }

    private Known Meet(VailActor actor)
    {
        var known = new Known { Type = actor.TypeId.ToString(), Class = actor.ClassId.ToString(), Cannibal = actor.ClassId == VailActorClassId.Cannibal };
        var entity = actor.GetComponent<BoltEntity>();
        if (entity != null && entity.isAttached)
            known.Net = entity.networkId.PackedValue.ToString("x");

        var stats = actor.GetStatsManager()?.GetStatsManager()?.Stats;
        if (stats == null)
            return known;
        // Once per type: how fast fear and anger go away by themselves is what the later features build on.
        var describe = _described.Add(known.Type);
        var all = new List<string>();
        foreach (var stat in stats)
        {
            if (stat == null)
                continue;
            var name = stat._statName ?? "";
            if (string.IsNullOrEmpty(name))
                name = stat.GetName() ?? "?";
            // On a guest they stay at their start value for ever: no number is better than a wrong one.
            if (name == FearName && !BoltNetwork.isClient)
                known.Fear = stat;
            else if (name == AngerName && !BoltNetwork.isClient)
                known.Anger = stat;
            if (describe)
                all.Add(FormattableString.Invariant($"{name} {stat._currentValue:0.#} (base {stat.GetBase():0.#}, fades {stat.GetFadeRate():0.###}, grows {stat.GetRegenRate():0.###}, {stat._min:0.#} to {stat._max:0.#})"));
        }

        if (!describe)
            return known;
        Append(Path.Combine(_folder, "stats.txt"), $"{Role} {known.Type}: {string.Join(", ", all)}{Environment.NewLine}");
        if (!BoltNetwork.isClient && (known.Fear == null || known.Anger == null))
            CoreLog.Fail($"character log: {known.Type} has no {FearName} or {AngerName}");

        return known;
    }

    private void Finish()
    {
        (Moods, _building) = (_building, Moods);
        _building.Clear();
        Passes++;
        if (_lines.Length == 0 || _writing)
            return;
        var (file, text) = (_file, _lines.ToString());
        _lines.Clear();
        _writing = true;
        Append(file, text, () => _writing = false);
    }

    /// <summary>Writes from another thread: the disk may take its time.</summary>
    private static void Append(string file, string text, Action done = null) => Task.Run(() =>
    {
        try
        {
            File.AppendAllText(file, text);
        }
        catch (IOException e)
        {
            CoreLog.Info($"character log: lines lost, {e.Message}");
        }
        finally
        {
            done?.Invoke();
        }
    });

    /// <summary>The anger of the whole island. Only the host knows it.</summary>
    private void AddWorld()
    {
        if (BoltNetwork.isClient || !VailWorldSimulation.TryGetInstance(out var world))
            return;
        Line("world", "", "", "anger level", $"day {world.DaysPassed}", "", $"killed {Number(world.GetCannibalsKilledByPlayerCount())}", "", "", "", Number(world.GetCannibalAngerLevel()));
    }

    /// <summary>The armour of other players is the least certain part: without it the rest goes on.</summary>
    private void TryAddPlayers()
    {
        try
        {
            AddPlayers();
        }
        catch (Exception e)
        {
            _playersFailed = true;
            CoreLog.Fail($"character log: armour of the players: {e}");
        }
    }

    private void AddPlayers()
    {
        var me = LocalPlayer.Transform.position;
        // Searching the whole player is slow, once is enough.
        if (_armour == null)
            _armour = LocalPlayer.GameObject.GetComponentInChildren<PlayerArmourSystem>(true);
        AddPlayer("me", LocalPlayer.Entity, me, _armour == null ? null : _armour.GetCurrentArmourIds(), 0f);
        if (!BoltNetwork.isRunning)
            return;
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || !entity.isAttached || entity.isOwner)
                continue;
            var ids = entity.GetState<IPlayerState>().PlayerArmourIds;
            var pieces = new int[ids.Length];
            for (var i = 0; i < pieces.Length; i++)
                pieces[i] = ids[i];
            var position = entity.transform.position;
            AddPlayer("other", entity, position, pieces, Vector3.Distance(position, me));
        }
    }

    private void AddPlayer(string who, BoltEntity entity, Vector3 position, Il2CppStructArray<int> armour, float distance)
    {
        var net = entity != null && entity.isAttached ? entity.networkId.PackedValue.ToString("x") : "";
        var worn = armour == null ? "?" : string.Join("+", armour.Where(id => id > 0));
        Line("player", "", net, who, "", "", "", "", "", "", "", "", "", "", Number(position.x), Number(position.y), Number(position.z), Number(distance), worn);
    }

    private static string Role => !BoltNetwork.isRunning ? "alone" : BoltNetwork.isServer ? "host" : "guest";

    private void Line(string kind, params object[] cells) =>
        _lines.Append(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)).Append(';').Append(Role).Append(';').Append(kind)
            .Append(';').AppendJoin(';', cells).AppendLine();

    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Flag(bool value) => value ? "1" : "0";
}
