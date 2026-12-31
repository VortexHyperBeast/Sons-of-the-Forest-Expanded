using System.Diagnostics;
using Sons.Ai.Vail;
using Sons.Gameplay;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Kelvin works through a list, looks after the base when nobody needs him, and spares trees that matter.
/// Every step is one of the game's own orders, given the way a player gives it. The host has the list, the others see a copy.
/// </summary>
internal static class KelvinJobs
{
    private const string ListName = "kelvin-list";
    private const string DataName = "kelvin-list";
    private const string SwitchedOff = "This is switched off.";
    private const float LooksEvery = 1f;
    private const float FirstLook = 4f; // An order needs a moment to begin.
    private const float LongestJob = 900f;
    private const float LongestRest = 150f;
    private const float BaseWithin = 25f;
    private const float RemembersTree = 60f;
    private const double MostTreesMs = 2;
    private const int FillHolder = (int)Robby.DropLocationType.FillHolder, GiveToMe = (int)Robby.DropLocationType.GiveToMe;

    public sealed record Choice(JobStep Step, string Name);

    private static readonly Dictionary<IntPtr, (bool Spared, float Until)> Trees = new();
    private static int _treesFrame;
    private static double _treesMs;
    private static bool _treesFree;
    private static JobList _list = new();
    private static string _owner; // Key of the player who started it.
    private static bool _ours, _repair, _skips;
    private static float _nextLook, _givenAt = -1f, _idleSince = -1f;

    public static void Init()
    {
        Session.OnRequest(ListName, (who, text) =>
        {
            // From another PC: only known words and known orders do anything.
            if (text is not { Length: < 40 })
                return;
            if ((Kelvin.On ? Do(text, Session.KeyOf(who)) : SwitchedOff) is { } problem)
                Session.Tell(who, ListName, problem);
        });
        Session.OnAnswer(ListName, KelvinScreen.Say);
    }

    public static void Reset()
    {
        _list = new JobList();
        Trees.Clear();
        (_owner, _ours, _repair, _skips) = (null, false, false, false);
        (_nextLook, _givenAt, _idleSince) = (0f, -1f, -1f);
    }

    public static void Read()
    {
        _list = JobList.Read(Worlds.Data.Parts.GetValueOrDefault(DataName));
        // He forgot what he was doing while the world was not running.
        _list.Stop();
        Publish();
    }

    private static void Publish()
    {
        var text = _list.ToString();
        Session.State.Set(ListName, text);
        Worlds.Data.Parts[DataName] = text;
    }

    /// <summary>What every PC knows of it.</summary>
    public static JobList Seen => JobList.Read(Session.State.Get(ListName));

    // ---- what there is to do ----

    /// <summary>The orders of the notepad that make sense in a list, read from the game.</summary>
    public static List<Choice> Choices(Robby robby)
    {
        var found = new List<Choice>();
        var data = robby == null ? null : robby._orderData;
        if (data == null)
            return found;
        for (var i = 0; i < Count(data._getItemOrders); i++)
        {
            if (data._getItemOrders[i] is not { _enabled: true } get)
                continue;
            found.Add(new Choice(new JobStep((int)Robby.OrderType.Get, i, FillHolder), $"{NameOf(get)}: fill storage"));
            found.Add(new Choice(new JobStep((int)Robby.OrderType.Get, i, GiveToMe), $"{NameOf(get)}: bring to me"));
        }

        for (var i = 0; i < Count(data._clearAreaOrders); i++)
        {
            if (data._clearAreaOrders[i] is { _enabled: true } clear)
                found.Add(new Choice(new JobStep((int)Robby.OrderType.ClearArea, i, 0), $"Clear: {NameOf(clear)}"));
        }

        for (var i = 0; i < Count(data._buildItemOrders); i++)
        {
            if (data._buildItemOrders[i] is { _enabled: true } build)
                found.Add(new Choice(new JobStep((int)Robby.OrderType.Build, i, 0), $"{build._buildType switch { Robby.RobbyBuildType.Repair or Robby.RobbyBuildType.RepairStructure => "Repair", Robby.RobbyBuildType.Dismantle => "Take down", _ => "Build" }}: {NameOf(build)}"));
        }

        for (var i = 0; i < Count(data._maintainOrders); i++)
        {
            if (data._maintainOrders[i] is { _enabled: true } maintain)
                found.Add(new Choice(new JobStep((int)Robby.OrderType.MaintainBase, i, 0), $"Look after: {NameOf(maintain)}"));
        }

        found.Add(new Choice(new JobStep((int)Robby.OrderType.TakeBreak, 0, 0), "Rest a while"));
        return found;
    }

    private static int Count<T>(Il2CppSystem.Collections.Generic.List<T> list) => list == null ? 0 : list.Count;

    private static string NameOf(Robby.RobbyOrder order)
    {
        var key = order._itemName ?? "";
        string name = null;
        try
        {
            name = Robby.Localized(key);
        }
        catch (Exception)
        {
            // Then its own name has to do.
        }

        name = string.IsNullOrWhiteSpace(name) ? key : name;
        name = name.Replace('_', ' ').Trim();
        return name.Length == 0 ? "?" : char.ToUpperInvariant(name[0]) + name[1..].ToLowerInvariant();
    }

    private static Robby.RobbyOrder OrderOf(Robby robby, JobStep step)
    {
        var data = robby._orderData;
        T At<T>(Il2CppSystem.Collections.Generic.List<T> list) where T : Robby.RobbyOrder => step.Sub < Count(list) ? list[step.Sub] : null;
        return data == null ? null : (Robby.OrderType)step.Type switch
        {
            Robby.OrderType.Get => At(data._getItemOrders),
            Robby.OrderType.Build => At(data._buildItemOrders),
            Robby.OrderType.ClearArea => At(data._clearAreaOrders),
            Robby.OrderType.MaintainBase => At(data._maintainOrders),
            _ => null,
        };
    }

    // ---- changing the list ----

    /// <summary>From the window of this PC.</summary>
    /// <returns>What to tell the player, null when it was done or sent.</returns>
    public static string Ask(string what)
    {
        if (BoltNetwork.isClient)
            return Session.Ask(ListName, what) ? null : "The host does not answer.";
        return Kelvin.On ? Do(what, Tribes.KeyOf(Endnight.Utilities.PlayerLocation.LocalPlayerLocation)) : SwitchedOff;
    }

    private static string Do(string what, string who)
    {
        var words = what.Split(' ', 2);
        var rest = words.Length > 1 ? words[1] : "";
        switch (words[0])
        {
            case "add":
                if (JobStep.Read(rest) is not { } step || Kelvin.Orders == null || (step.Type != (int)Robby.OrderType.TakeBreak && OrderOf(Kelvin.Orders, step) is not { _enabled: true }) || step.Sub2 is not (0 or GiveToMe or FillHolder))
                    return "He cannot do that.";
                if (!_list.Add(step))
                    return $"At most {JobList.Most} things.";
                break;
            case "remove" when int.TryParse(rest, out var index):
                if (!_list.Remove(index))
                    return null;
                break;
            case "start":
                if (!_list.Start())
                    return "The list is empty.";
                (_owner, _givenAt, _nextLook, _skips) = (who, -1f, 0f, false);
                break;
            case "stop":
                _list.Stop();
                break;
            case "repeat":
                _list.Repeats = !_list.Repeats;
                break;
            case "clear":
                _list.Clear();
                break;
            default:
                return "This is not known.";
        }

        Publish();
        return null;
    }

    /// <summary>He got an order. One of a player ends the list: the newest order counts.</summary>
    public static void Ordered(Robby.OrderType order)
    {
        if (_ours)
            return;
        (_idleSince, _repair) = (-1f, false);
        if (!_list.Runs)
            return;
        _list.Stop();
        Publish();
        Kelvin.Tell("Kelvin puts his list aside for this order.");
    }

    // ---- working ----

    public static void Update(VailActor actor, Robby robby, float now)
    {
        if (now < _nextLook)
            return;
        _nextLook = now + LooksEvery;
        if (robby._waitingForOrders)
            return;
        if (_list.Runs)
        {
            Work(actor, robby, now);
            return;
        }

        LookAfterBase(actor, robby, now);
    }

    private static bool HasWork(Robby robby) => robby._activeOrder is { _receivedCompleted: false } order && order._order != null;

    private static void Work(VailActor actor, Robby robby, float now)
    {
        if (_list.Now is not { } step)
        {
            _list.Stop();
            Publish();
            return;
        }

        var rests = step.Type == (int)Robby.OrderType.TakeBreak;
        if (_givenAt >= 0f)
        {
            var time = now - _givenAt;
            if (!_skips && (time < FirstLook || (rests ? time < LongestRest : HasWork(robby) && time < LongestJob)))
                return;
            _skips = false;
            Kelvin.Note(FormattableString.Invariant($"done with {step} after {time:0} s"));
            if (_list.Next() is not { } next)
            {
                Publish();
                _givenAt = -1f;
                Kelvin.Tell("Kelvin is done with his list.");
                return;
            }

            Publish();
            step = next;
        }

        // Something he cannot do here and now is left out, but not all of them at once.
        if (!Give(actor, robby, step))
            Kelvin.Note($"cannot do {step} here");
        _givenAt = now;
    }

    private static bool Give(VailActor actor, Robby robby, JobStep step)
    {
        if (step.Type != (int)Robby.OrderType.TakeBreak)
        {
            var order = OrderOf(robby, step);
            if (order == null || !order._enabled)
                return false;
        }

        var from = Kelvin.People.FirstOrDefault(p => p.Key == _owner) ?? Kelvin.People.MinBy(p => Vector3.Distance(p.Position, actor.transform.position));
        if (from == null)
            return false;
        _ours = true;
        try
        {
            Orders.Told(actor, "kelvin", $"order {step}");
            robby.ServerGiveOrders((Robby.OrderType)step.Type, step.Sub, step.Sub2, from.Body);
        }
        finally
        {
            _ours = false;
        }

        return true;
    }

    /// <summary>Nothing to do for some minutes, and a base around him: the game's own order for that.</summary>
    private static void LookAfterBase(VailActor actor, Robby robby, float now)
    {
        if (!Settings.KelvinRoutine.Value || Kelvin.Enemies.Count > 0 || (!_repair && (HasWork(robby) || KelvinOrders.Follows(robby) != null || robby.Sons_Ai_Vail_IRobbyCallbacks_HasStayOrders())))
        {
            _idleSince = -1f;
            return;
        }

        if (_idleSince < 0f)
            _idleSince = now;
        if (now - _idleSince < (_repair ? 3f : KelvinRules.IdleFor))
            return;
        _idleSince = now;
        _repair = false;
        if (Count(robby._orderData?._maintainOrders) == 0 || !Homestead.IsNear(actor.transform.position, BaseWithin))
            return;
        _owner = null;
        if (!Give(actor, robby, new JobStep((int)Robby.OrderType.MaintainBase, 0, 0)))
            return;
        Routines++;
        Kelvin.Note("has nothing to do and looks after the base");
    }

    private static int Routines { get; set; }

    // ---- trees ----

    /// <summary>He does not cut trees at the walls, at a tree symbol on the map, or next to enemies.</summary>
    /// <param name="all">Look at every tree, however long it takes: for tests.</param>
    public static bool Spares(IntPtr tree, Vector3 place, bool all = false)
    {
        if (Kelvin.EnemyFrom(place) < KelvinRules.KeepsFromEnemies)
            return true;
        var now = Time.realtimeSinceStartup;
        if (Trees.TryGetValue(tree, out var known) && now < known.Until)
            return known.Spared;
        if (_treesFrame != Time.frameCount)
            (_treesFrame, _treesMs, _treesFree) = (Time.frameCount, 0, false);
        // The game asks for every tree around him in one frame. Once he has one to cut, the rest can wait for his next search.
        if (!all && _treesFree && _treesMs > MostTreesMs)
            return true;
        var clock = Stopwatch.GetTimestamp();
        if (Trees.Count > 400)
            Trees.Clear();
        var spared = IsMarked(place) || Homestead.IsNear(place + Vector3.up, KelvinRules.KeepsFromBase);
        Trees[tree] = (spared, now + RemembersTree);
        _treesMs += (Stopwatch.GetTimestamp() - clock) * 1000.0 / Stopwatch.Frequency;
        _treesFree |= !spared;
        if (spared)
            Kelvin.Count.Spared++;
        return spared;
    }

    private static bool IsMarked(Vector3 place)
    {
        var symbol = Symbols.Find("tree");
        foreach (var mark in MapLayer.Marks.Values)
        {
            if (mark.Shape == symbol && mark.Kind == MarkKind.Symbol && Tactics.Distance(mark.X, mark.Z, place.x, place.z) < KelvinRules.KeepsAroundMark)
                return true;
        }

        return false;
    }

    // ---- tests ----

    public static string Describe()
    {
        var list = Seen;
        return $"list {(list.Runs ? $"runs, at {list.At + 1} of {list.Steps.Count}" : $"stopped, {list.Steps.Count} things")}{(list.Repeats ? ", again and again" : "")}, looked after the base {Routines} times";
    }

    public static string Test(string[] words)
    {
        var robby = Kelvin.Orders;
        var active = robby._activeOrder;
        var doing = active == null || active._order == null ? "nothing" : $"{NameOf(active._order)}{(active._receivedCompleted ? " (done)" : "")}";
        switch (words.FirstOrDefault())
        {
            case "options":
                var choices = Choices(robby);
                foreach (var choice in choices)
                    CoreLog.Info($"kelvin can: {choice.Step} = {choice.Name}");
                return $"{(choices.Count > 3 ? "PASS" : "FAIL")} {choices.Count} things for the list, all in core.log: {string.Join(", ", choices.Take(6).Select(c => $"{c.Step} {c.Name}"))}";
            case "add" when words.Length == 2:
                // By name, because the numbers are the game's.
                if (Choices(robby).FirstOrDefault(c => c.Name.Replace(" ", "").Contains(words[1], StringComparison.OrdinalIgnoreCase)) is not { } found)
                    return $"FAIL nothing is called {words[1]}";
                return Ask($"add {found.Step}") is { } problem ? $"FAIL {problem}" : $"PASS {found.Name}";
            case "start" or "stop" or "repeat" or "clear":
                return Ask(words[0]) is { } wrong ? $"FAIL {wrong}" : $"PASS {Describe()}";
            case "runs":
                return $"{(_list.Runs && HasWork(robby) ? "PASS" : "FAIL")} {Describe()}, does {doing}";
            case "at" when words.Length == 2 && int.TryParse(words[1], out var at):
                return $"{(_list.Runs && _list.At + 1 >= at ? "PASS" : "FAIL")} {Describe()}, does {doing}";
            case "over":
                return $"{(!_list.Runs ? "PASS" : "FAIL")} {Describe()}, does {doing}";
            case "skip":
                _skips = true;
                return "PASS goes on with the next";
            case "idle":
                _repair = true;
                return $"PASS he is taken for having nothing to do since long, does {doing}";
            case "routine":
                return $"{(Routines > 0 ? "PASS" : "FAIL")} {Describe()}, does {doing}";
            default:
                return "FAIL core kelvin jobs options, add storage, start, stop, repeat, clear, runs, at 2, over, skip, idle, routine";
        }
    }

    /// <summary>The nearest trees, and what he thinks of them.</summary>
    public static string TestTrees()
    {
        var place = Kelvin.Body.transform.position;
        if (!Sons.TerrainDetail.TreeManager.TryGetInstance(out var trees) || trees == null)
            return "FAIL the game's trees were not found";
        var near = new Il2CppSystem.Collections.Generic.List<Sons.TerrainDetail.WorldObjectLocator>();
        trees.GetTreesInSphere(near, place, 40f);
        var (can, spared) = (0, 0);
        for (var i = 0; i < near.Count; i++)
        {
            if (near[i] == null)
                continue;
            if (Spares(near[i].Pointer, near[i]._position, true))
                spared++;
            else
                can++;
        }

        return $"INFO of {near.Count} trees within 40 m he may cut {can} and spares {spared}";
    }
}
