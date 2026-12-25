using System.Diagnostics;
using Endnight.Utilities;
using RedLoader.Utils;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.StatSystem;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>
/// Follows chosen characters and writes what they really do to UserData/ExpandedTestConsole/track/. Only looks, never changes anything.
/// The judging is in <see cref="Trail"/>. Names are the host's on both PCs, so both logs can be compared.
/// </summary>
internal static class Tracker
{
    private const float LookEvery = 0.25f;
    private const float FindEvery = 1f;
    private const float WriteEvery = 2f;
    private const float Around = 120f;
    private const float WaitForHost = 30f;
    private const int Most = 12;
    private const int MostErrors = 5;
    private const string Unknown = "?";

    private sealed class Tracked
    {
        public Trail Trail;
        public int Id;
        public string Net;
        public VailActor Body;
        public Stat Fear;
        public Stat Anger;
        public float NextLook;
    }

    private static readonly List<Tracked> All = new();
    /// <summary>The game's names cost time to read, and there are only a few.</summary>
    private static readonly Dictionary<IntPtr, string> Actions = new(), Targets = new();
    private static readonly List<string> Lines = new();
    private static string _file;
    private static Task _writing = Task.CompletedTask;
    private static float _nextWrite;
    private static float _nextFind;
    private static float _nextPartner;
    private static Transform _partner;
    private static int _turn;
    private static int _errors;
    private static float? _before;
    private static Func<IntPtr, string> _orderOf;
    private static Action<long> _took;

    private static bool IsHost => !BoltNetwork.isClient;

    public static IEnumerable<Step> Run(string[] words)
    {
        var rest = words.Skip(1).ToArray();
        switch (words.FirstOrDefault()?.ToLowerInvariant())
        {
            case "nearest":
                World.RequireWorld();
                var count = rest.Length > 0 && int.TryParse(rest[0], out var n) && n is > 0 and <= Most ? n : throw new CommandFailed($"track nearest 3, up to {Most}, or track nearest 3 Andy");
                return Add(Bodies().Where(a => rest.Length > 1 ? a.TypeId.ToString().Equals(rest[1], StringComparison.OrdinalIgnoreCase) : a.ClassId == VailActorClassId.Cannibal).Take(count).ToList(), count);
            case "new":
                World.RequireHost();
                return New();
            case "kelvin":
                return Companion(VailActorTypeId.Robby);
            case "virginia":
                return Companion(VailActorTypeId.Virginia);
            case "host":
                return LikeHost();
            case "mark":
                Require();
                All.ForEach(t => t.Trail.Mark());
                return Say("the checks count from now on");
            case "status":
                Require();
                return Say(string.Join(" | ", All.Select(t => t.Trail.Last == null ? $"{t.Trail.Name}: never seen" : $"{t.Trail.Name}{(t.Trail.Died ? " (dead)" : t.Trail.Lost != null ? " (not here)" : "")}: {t.Trail.Describe(t.Trail.Last)}")));
            case "summary":
                Require();
                return Say(All.Select(t => t.Trail.Summary()).ToArray());
            case "check":
                return Check(rest);
            case "note":
                Require();
                RequireAction(rest);
                _before = PerMinute(string.Join(' ', rest), out var was);
                return Say($"noted: {was}");
            case "more":
                Require();
                RequireAction(rest);
                return More(string.Join(' ', rest));
            case "off":
                return Off();
            default:
                throw new CommandFailed($"track nearest 3, track new (of the last spawn), track kelvin, track virginia, track host (guest: the same as on the host), track mark, track status, track summary, track note attack and later track more attack, track off, {Expectation.Help}");
        }
    }

    // ---- who ----

    private static void Require()
    {
        World.RequireWorld();
        if (_errors >= MostErrors)
            throw new CommandFailed("tracking stopped after errors, see console.log");
        if (All.Count == 0)
            throw new CommandFailed("nobody is tracked");
    }

    private static List<VailActor> Bodies()
    {
        var me = LocalPlayer.Transform.position;
        return VailActorManager.GetActiveActors().Where(a => a != null && !a.IsDead() && Vector3.Distance(a.transform.position, me) < Around)
            .OrderBy(a => Vector3.Distance(a.transform.position, me)).ToList();
    }

    private static string NetOf(VailActor actor)
    {
        var entity = actor.GetComponent<BoltEntity>();
        return entity != null && entity.isAttached ? entity.networkId.PackedValue.ToString("x") : "";
    }

    private static IEnumerable<Step> New()
    {
        if (World.LastSpawned.Count == 0)
            throw new CommandFailed("nobody was spawned by the command spawn");
        List<VailActor> Found() => Bodies().Where(a => World.LastSpawned.Contains(a.UniqueId)).ToList();
        yield return Step.WaitUpTo(10f, () => Found().Count == World.LastSpawned.Count);
        foreach (var step in Add(Found(), World.LastSpawned.Count))
            yield return step;
    }

    private static IEnumerable<Step> Companion(VailActorTypeId type)
    {
        World.RequireWorld();
        yield return Step.Until($"{type} to have a body near a player", 10f, () => VailActorManager.FindActiveActor(type) != null);
        foreach (var step in Add(new List<VailActor> { VailActorManager.FindActiveActor(type) }, 1))
            yield return step;
    }

    private static IEnumerable<Step> Add(List<VailActor> actors, int wanted)
    {
        World.RequireWorld();
        if (actors.Count < wanted)
            throw new CommandFailed($"{actors.Count} of {wanted} found within {Around:0} m");
        foreach (var actor in actors)
        {
            var net = NetOf(actor);
            if (All.Any(t => t.Body != null && t.Body.Pointer == actor.Pointer || t.Net != "" && t.Net == net))
                continue;
            if (All.Count >= Most)
                throw new CommandFailed($"at most {Most} can be tracked, \"track off\" ends it");
            Begin(NameFor(actor), actor, net);
        }

        if (IsHost)
            Share();
        yield return Step.Wait(0.5f);
        ConsoleLog.Info($"tracked: {string.Join(", ", All.Select(t => $"{t.Trail.Name} ({t.Id})"))}, all of it in track/{Path.GetFileName(_file)}");
    }

    private static string NameFor(VailActor actor)
    {
        if (actor.TypeId is VailActorTypeId.Robby or VailActorTypeId.Virginia)
            return actor.TypeId == VailActorTypeId.Robby ? "Kelvin" : "Virginia";
        for (var number = 1;; number++)
        {
            var name = $"{actor.TypeId}{number}";
            if (All.All(t => t.Trail.Name != name))
                return name;
        }
    }

    private static void Begin(string name, VailActor body, string net)
    {
        if (All.Count == 0)
        {
            // With nobody tracked nothing is counted, so everything starts anew here.
            _errors = 0;
            _orderOf = CoreCommands.Bind<Func<IntPtr, string>>("OrderOf");
            _took = CoreCommands.Bind<Action<long>>("ConsoleTook");
            CoreCommands.Bind<Action<bool>>("FollowOrders")(true);
            var folder = Path.Combine(LoaderEnvironment.UserDataDirectory, "ExpandedTestConsole", "track");
            Directory.CreateDirectory(folder);
            _file = Path.Combine(folder, $"track-{DateTime.Now:yyyyMMdd-HHmmss}-{(IsHost ? "host" : "guest")}.log");
        }

        var tracked = new Tracked { Trail = new Trail(name, "host", "guest"), Net = net };
        Attach(tracked, body);
        All.Add(tracked);
        Write($"{name} is {(body == null ? "expected" : $"{body.TypeId} {body.UniqueId}")}, network id {net}");
    }

    private static void Attach(Tracked tracked, VailActor body)
    {
        tracked.Body = body;
        tracked.Fear = tracked.Anger = null;
        if (body == null)
            return;
        tracked.Id = body.UniqueId;
        // On a guest they stay at their start value for ever.
        var stats = IsHost ? body.GetStatsManager()?.GetStatsManager()?.Stats : null;
        if (stats == null)
            return;
        foreach (var stat in stats)
        {
            if (stat == null)
                continue;
            var name = string.IsNullOrEmpty(stat._statName) ? stat.GetName() : stat._statName;
            if (name == "FearStat")
                tracked.Fear = stat;
            else if (name == "AngerStat")
                tracked.Anger = stat;
        }
    }

    private static void Share() =>
        CoreCommands.Bind<Action<string>>("set_Tracked")(string.Join(",", All.Where(t => t.Net != "").Select(t => $"{t.Trail.Name}={t.Net}")));

    private static List<(string Name, string Net)> HostNames() => CoreCommands.Bind<Func<string>>("get_Tracked")().Split(',')
        .Select(p => p.Split('=')).Where(p => p.Length == 2).Select(p => (p[0], p[1])).ToList();

    /// <summary>On the guest: whoever the host tracks now, under the same names.</summary>
    private static IEnumerable<Step> LikeHost()
    {
        World.RequireWorld();
        if (IsHost)
            throw new CommandFailed("only for the guest");
        yield return Step.Until("the host to track somebody", WaitForHost, () => HostNames().Count > 0);
        foreach (var (name, net) in HostNames().Where(p => All.All(t => t.Net != p.Net)).Take(Most - All.Count))
            Begin(name, Bodies().FirstOrDefault(a => NetOf(a) == net), net);
        yield return Step.WaitUpTo(10f, () => All.All(t => t.Trail.Last != null));
        var missing = All.Where(t => t.Trail.Last == null).Select(t => t.Trail.Name).ToList();
        if (missing.Count > 0)
            throw new CommandFailed($"this PC does not see {string.Join(", ", missing)}");
        ConsoleLog.Info($"tracked: {string.Join(", ", All.Select(t => t.Trail.Name))}, all of it in track/{Path.GetFileName(_file)}");
    }

    // ---- the checks ----

    private static IEnumerable<Step> Check(string[] words)
    {
        Require();
        var who = words.FirstOrDefault() ?? throw new CommandFailed(Expectation.Help);
        var want = Expectation.Parse(words.Skip(1).ToArray());
        var whom = want.Whom.ToLowerInvariant();
        if (want.Whom != "")
            want = want with { Whom = Player(whom) ?? (whom is Expectation.AnyPlayer or Expectation.Start ? whom : Named(want.Whom)[0].Trail.Name) };
        if (want.Kind == Expect.Goes)
            want = want with { Text = Player(want.Text.ToLowerInvariant()) ?? want.Text };
        var other = All.FirstOrDefault(t => t.Trail.Name == want.Whom)?.Trail;
        var every = who.Equals("all", StringComparison.OrdinalIgnoreCase);
        var chosen = every || who.Equals("any", StringComparison.OrdinalIgnoreCase) ? All.ToList() : Named(who);
        chosen.RemoveAll(t => t.Trail == other);
        if (chosen.Count == 0)
            throw new CommandFailed("nobody to compare with");
        bool Good() => every ? chosen.All(t => t.Trail.Check(want, other).Good) : chosen.Any(t => t.Trail.Check(want, other).Good);
        yield return Step.WaitUpTo(want.Wait, () => _errors >= MostErrors || Good());
        Require();
        var results = chosen.Select(t => (t.Trail.Name, Result: t.Trail.Check(want, other))).ToList();
        var good = every ? results.All(r => r.Result.Good) : results.Any(r => r.Result.Good);
        var text = string.Join("; ", results.OrderByDescending(r => r.Result.Good == good).Select(r => $"{r.Name} {(r.Result.Good ? "yes" : "no")}, {r.Result.Why}"));
        if (!good)
            throw new CommandFailed(text);
        ConsoleLog.Info(text);
    }

    /// <summary>"me" and "partner" are somebody else on each PC, in the logs the players are "host" and "guest".</summary>
    private static string Player(string word) => word switch
    {
        "me" => IsHost ? "host" : "guest",
        "partner" => IsHost ? "guest" : "host",
        "host" or "guest" => word,
        _ => null,
    };

    /// <summary>One by the whole name, or everybody whose name begins like this ("Andy").</summary>
    private static List<Tracked> Named(string name)
    {
        var exact = All.Where(t => t.Trail.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 0)
            exact = All.Where(t => t.Trail.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase)).ToList();
        return exact.Count > 0 ? exact : throw new CommandFailed($"\"{name}\" is not tracked, only {string.Join(", ", All.Select(t => t.Trail.Name))}");
    }

    private static IEnumerable<Step> Say(params string[] lines)
    {
        foreach (var line in lines)
        {
            ConsoleLog.Info(line);
            Write(line);
        }

        yield break;
    }

    private static void RequireAction(string[] words)
    {
        if (!IsHost)
            throw new CommandFailed("only the host knows the actions");
        if (words.Length == 0)
            throw new CommandFailed("track note attack, then track mark, and later track more attack");
    }

    /// <summary>All of them together, as a player feels it.</summary>
    private static float PerMinute(string action, out string text)
    {
        var began = All.Select(t => t.Trail.Began(action)).ToList();
        var seconds = began.Max(b => b.Seconds);
        if (seconds < 20f)
            throw new CommandFailed($"only {seconds:0} s since the mark, too short to compare");
        var perMinute = began.Sum(b => b.Times) * 60f / seconds;
        text = FormattableString.Invariant($"\"{action}\" began {began.Sum(b => b.Times)} times in {seconds:0} s, {perMinute:0.0} per minute by {All.Count} together");
        return perMinute;
    }

    private static IEnumerable<Step> More(string action)
    {
        if (_before is not { } before)
            throw new CommandFailed("nothing noted to compare with, use track note first");
        var now = PerMinute(action, out var text);
        text += FormattableString.Invariant($", before {before:0.0}");
        if (now <= before)
            throw new CommandFailed(text);
        return Say(text);
    }

    private static IEnumerable<Step> Off()
    {
        if (All.Count > 0)
        {
            foreach (var step in Say(All.Select(t => t.Trail.Summary()).ToArray()))
                yield return step;
        }

        Stop();
    }

    private static void Stop()
    {
        if (All.Count == 0)
            return;
        All.Clear();
        Actions.Clear();
        Targets.Clear();
        _partner = null;
        CoreCommands.Bind<Action<bool>>("FollowOrders")(false);
        if (IsHost)
            Share();
        Flush();
    }

    // ---- looking ----

    /// <summary>Every frame. Looks at one character at most.</summary>
    public static void Update()
    {
        if (All.Count == 0 || _errors >= MostErrors)
            return;
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (!LocalPlayer.IsInWorld)
            {
                Write("the world was left");
                Stop();
                return;
            }

            LookAtNext(Time.realtimeSinceStartup);
        }
        catch (Exception e)
        {
            _errors++;
            ConsoleLog.Info($"track: {e}");
        }

        _took(Stopwatch.GetTimestamp() - start);
    }

    private static void LookAtNext(float now)
    {
        if (now >= _nextWrite)
        {
            _nextWrite = now + WriteEvery;
            Flush();
        }

        if (now >= _nextFind && All.Any(t => !HasBody(t) && !t.Trail.Died))
        {
            _nextFind = now + FindEvery;
            FindBodies();
            return;
        }

        for (var i = 0; i < All.Count; i++)
        {
            _turn = (_turn + 1) % All.Count;
            var tracked = All[_turn];
            if (now < tracked.NextLook || tracked.Trail.Died)
                continue;
            tracked.NextLook = now + LookEvery;
            Look(tracked, now);
            return;
        }
    }

    private static bool HasBody(Tracked tracked) => tracked.Body != null && tracked.Body.isActiveAndEnabled;

    /// <summary>Whoever gets far away loses his body, and gets another one when he is near again.</summary>
    private static void FindBodies()
    {
        // A new body has a new network id. The numbers of the characters are different on each PC.
        if (!IsHost)
        {
            foreach (var (name, net) in HostNames())
            {
                foreach (var tracked in All.Where(t => t.Trail.Name == name))
                    tracked.Net = net;
            }
        }

        var found = false;
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || !actor.isActiveAndEnabled)
                continue;
            var id = IsHost ? actor.UniqueId : 0;
            foreach (var tracked in All)
            {
                if (HasBody(tracked) || tracked.Trail.Died || (IsHost ? tracked.Id != id : tracked.Net != NetOf(actor)))
                    continue;
                Attach(tracked, actor);
                tracked.Net = NetOf(actor);
                found = true;
            }
        }

        if (found && IsHost)
            Share();
    }

    private static void Look(Tracked tracked, float now)
    {
        if (!HasBody(tracked))
        {
            WithoutBody(tracked, now);
            return;
        }

        var body = tracked.Body;
        if (body.IsDead())
        {
            Write(tracked.Trail.Gone(now, true));
            return;
        }

        var place = body.transform.position;
        var pose = body.GetAnimatorStateStringLayer(0, true) ?? Unknown;
        // Only the host has the mind of a character, a guest only sees what it looks like.
        Write(tracked.Trail.Add(new Sight(now, place.x, place.y, place.z, Distances(place, now), body.GetState()?._name ?? Unknown,
            IsHost ? ActionOf(body) : pose, IsHost ? TargetOf(body) : Unknown,
            tracked.Fear?._currentValue ?? -1f, tracked.Anger?._currentValue ?? -1f, body.GetHealth(), IsHost ? _orderOf(body.Pointer) : Unknown, pose)));
    }

    /// <summary>The host still knows where he is.</summary>
    private static void WithoutBody(Tracked tracked, float now)
    {
        if (tracked.Trail.Last == null)
            return;
        var data = IsHost ? VailWorldSimulation.Instance().FindWorldActor(tracked.Id) : null;
        if (data == null || !data.IsLiving())
        {
            Write(tracked.Trail.Gone(now, data != null));
            return;
        }

        var place = data.Position();
        Write(tracked.Trail.Add(new Sight(now, place.x, place.y, place.z, Distances(place, now), "no body", "far away", Unknown, -1f, -1f, -1f, tracked.Trail.Last.Order)));
    }

    /// <summary>To the host and to the guest.</summary>
    private static float[] Distances(Vector3 place, float now)
    {
        if (now >= _nextPartner || _partner == null)
        {
            if (now >= _nextPartner)
            {
                _nextPartner = now + FindEvery;
                _partner = FindPartner();
            }
        }

        var me = Vector3.Distance(place, LocalPlayer.Transform.position);
        var partner = _partner == null ? -1f : Vector3.Distance(place, _partner.position);
        return IsHost ? new[] { me, partner } : new[] { partner, me };
    }

    private static Transform FindPartner()
    {
        if (!BoltNetwork.isRunning)
            return null;
        foreach (var entity in Sons.Multiplayer.MultiplayerUtilities._playerEntities)
        {
            if (entity != null && entity.isAttached && !entity.isOwner)
                return entity.transform;
        }

        return null;
    }

    private static string ActionOf(VailActor body)
    {
        var thought = body._activeThought;
        if (thought == null)
            return "none";
        if (Actions.TryGetValue(thought.Pointer, out var name))
            return name;
        var sequence = thought.GetSequence();
        return Actions[thought.Pointer] = $"{body.GetActiveGroup()?._name}: {(sequence == null ? "no animation" : sequence.name)}";
    }

    private static string TargetOf(VailActor body)
    {
        var stimuli = body._activeStimuli?.MonoStimuli;
        if (stimuli == null)
            return "none";
        if (Targets.TryGetValue(stimuli.Pointer, out var name))
            return name;
        var root = stimuli.transform.root;
        if (root.Pointer == LocalPlayer.Transform.root.Pointer)
            name = Player("me");
        else if (_partner != null && root.Pointer == _partner.root.Pointer)
            name = Player("partner");
        else if (stimuli.GetComponentInParent<VailActor>() is { } actor && actor != null)
            name = All.FirstOrDefault(t => t.Body != null && t.Body.Pointer == actor.Pointer)?.Trail.Name ?? $"{actor.TypeId} {actor.UniqueId}";
        else
            name = stimuli.gameObject.name;
        return Targets[stimuli.Pointer] = name;
    }

    // ---- the file ----

    private static void Write(string line)
    {
        if (line != null)
            Lines.Add($"{DateTime.Now:HH:mm:ss.f} {line}");
    }

    /// <summary>The disk is slow, so another thread writes, one block after the other.</summary>
    private static void Flush()
    {
        if (Lines.Count == 0)
            return;
        var file = _file;
        var text = Lines.ToList();
        Lines.Clear();
        _writing = _writing.ContinueWith(_ =>
        {
            try
            {
                File.AppendAllLines(file, text);
            }
            catch (IOException)
            {
                // Somebody is reading it: a few lines are missing, the checks do not need the file.
            }
        });
    }
}
