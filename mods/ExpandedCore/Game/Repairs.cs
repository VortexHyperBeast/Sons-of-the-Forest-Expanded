using Construction;
using Sons.Environment;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Damaged pieces of a base repair themselves by the game's clock, sleeping included. The host does it with the function of the game's repair tool,
/// so guests see it, crooked logs get straight again and the game saves the health itself. What was destroyed stays gone.
/// What counts as a base and when a piece is due is in <see cref="RepairPlan"/>.
/// </summary>
internal sealed class Repairs : IFeature
{
    private const string DataName = "repairs";
    private const float PassEvery = 10f;
    private const float StepEvery = 0.05f; // Every step goes to the guests.

    public static readonly Type[] GameTypes = { typeof(StructureDestructionManager), typeof(Structure), typeof(StructureInfo), typeof(TimeOfDayHolder), typeof(TimeOfDay) };

    private sealed class Piece
    {
        public long Key;
        public Structure Structure;
        public StructureInfo Info;
        public float Missing => Info.MaxHealth <= 0f ? 0f : Mathf.Clamp01(1f - Info.Health / Info.MaxHealth);
    }

    private static readonly Dictionary<int, bool> BaseKinds = new();
    private static readonly Queue<Piece> Due = new();
    private static readonly List<Piece> Waiting = new();
    private static StructureDestructionManager _damage;
    private static RepairPlan _plan = new();
    private static WorldData _readFrom;
    private static double _lastHours;
    private static float _nextPass;
    private static float _nextStep;
    private static bool _wokeSomebody;
    private static bool _failedStepNoted;

    // For tests.
    private static int _steps;
    private static int _finished;
    private static int _blocked;

    public string Name => "repairs";

    public string Doing { get; private set; } = "";

    internal static double Hours
    {
        get
        {
            var time = TimeOfDayHolder.GetTimeOfDay();
            return time.Days * 24d + time.Hours + time.Minutes / 60d + time.Seconds / 3600d;
        }
    }

    public bool Prepare()
    {
        if (!LocalPlayer.IsInWorld)
            return false;
        FindDamage();
        return true;
    }

    private static void FindDamage() => _damage = StructureDestructionManager.TryGetInstance(out var damage) ? damage : null;

    public void Reset()
    {
        Due.Clear();
        Waiting.Clear();
        _plan = new RepairPlan();
        _readFrom = null;
        _damage = null;
        _nextPass = 0f;
        ForgetCounts();
    }

    public void Update(float now)
    {
        if (Due.Count == 0 && now < _nextPass || BoltNetwork.isClient || !LocalPlayer.IsInWorld)
            return;
        if (_readFrom != Worlds.Data)
        {
            Doing = "reading";
            _readFrom = Worlds.Data;
            _plan = RepairPlan.Load(_readFrom.Parts.GetValueOrDefault(DataName));
            _lastHours = Hours;
        }

        if (Due.Count > 0)
        {
            if (now < _nextStep)
                return;
            Doing = "a step";
            Step(Due.Dequeue(), now);
            if (Due.Count == 0)
                Again();
        }
        else
        {
            _nextPass = now + PassEvery;
            Doing = "looking for damage";
            Pass();
        }
    }

    private static void Pass()
    {
        var hours = Hours;
        var passed = (float)(hours - _lastHours);
        _lastHours = hours;
        Waiting.Clear();
        _wokeSomebody = false;
        if (_damage == null)
            FindDamage();
        // Most of the time nothing is damaged and this is all there is to do.
        var damaged = Settings.Repairs.Value && _damage != null && _damage._structureHealth.Count > 0 ? Damaged(true) : new List<Piece>();
        if (damaged.Count == 0 && _plan.Count == 0)
            return;
        _plan.Pass(damaged.ToDictionary(p => p.Key, p => p.Missing), passed, Settings.RepairHours.Value);
        foreach (var piece in damaged)
        {
            if (_plan.Due(piece.Key, piece.Missing))
                Due.Enqueue(piece);
        }

        Remember();
    }

    private static void Remember()
    {
        if (_plan.Count > 0)
            Worlds.Data.Parts[DataName] = _plan.Save();
        else
            Worlds.Data.Parts.Remove(DataName);
    }

    /// <summary>The game only keeps pieces that were hit, so this does not grow with the size of the base.</summary>
    private static List<Piece> Damaged(bool ofBase)
    {
        var found = new List<Piece>();
        foreach (var pair in _damage._structureHealth)
        {
            var structure = pair.Key;
            if (structure != null && IsBase(structure) == ofBase)
                found.Add(new Piece { Key = RepairPlan.Key(structure.TypeID, structure.InstanceID), Structure = structure, Info = pair.Value });
        }

        // Two with the same number would be a fault of the game; one of them is enough.
        return found.DistinctBy(p => p.Key).ToList();
    }

    private static bool IsBase(Structure structure)
    {
        var type = structure.TypeID;
        if (!BaseKinds.TryGetValue(type, out var isBase))
        {
            var kind = structure.GetIl2CppType().Name;
            BaseKinds[type] = isBase = RepairPlan.IsBase(kind);
            CoreLog.Info($"repairs: {kind} ({type}) {(isBase ? "is part of a base" : "is not part of a base and is left alone")}");
        }

        return isBase;
    }

    private static void Step(Piece piece, float now)
    {
        if (piece.Structure == null)
            return;
        var before = piece.Missing;
        StructureDestructionManager.TryRepair(piece.Structure, out var whole);
        var after = whole ? 0f : piece.Missing;
        if (whole)
        {
            _finished++;
            _wokeSomebody = true;
        }

        if (!_plan.Repaired(piece.Key, before, after) && !whole)
        {
            // Something below it has to be repaired first, as with the repair tool.
            _blocked++;
            Waiting.Add(piece);
            return;
        }

        _steps++;
        _nextStep = now + StepEvery;
        if (!whole && _plan.Due(piece.Key, after))
            Due.Enqueue(piece);
    }

    /// <summary>Something is whole now, so what rests on it can go on.</summary>
    private static void Again()
    {
        if (_wokeSomebody)
        {
            foreach (var piece in Waiting)
                Due.Enqueue(piece);
        }
        else if (Waiting.Count > 0 && !_failedStepNoted)
        {
            _failedStepNoted = true;
            CoreLog.Info($"repairs: {Waiting.Count} piece(s) wait for something below them");
        }

        Waiting.Clear();
        _wokeSomebody = false;
        if (Due.Count == 0)
            Remember();
    }

    // ---- tests ----

    private static void ForgetCounts() => (_steps, _finished, _blocked, _failedStepNoted) = (0, 0, 0, false);

    internal static string Test(string text)
    {
        if (!LocalPlayer.IsInWorld || BoltNetwork.isClient)
            return "FAIL only the host can do this, in a world";
        if (_damage == null)
            return "FAIL the game's list of damaged buildings was not found";
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : 1;
        var own = Damaged(true).Where(p => p.Missing > 0.001f).ToList();
        var others = Damaged(false).Where(p => p.Missing > 0.001f).ToList();
        var state = FormattableString.Invariant($"{own.Count} damaged piece(s) of a base, most missing {(own.Count == 0 ? 0f : own.Max(p => p.Missing)):0.00}, {others.Count} other damaged thing(s); repairs {_steps}, made whole {_finished}, had to wait {_blocked}; clock {Hours:0.00} h, {(Settings.Repairs.Value ? $"on, {Settings.RepairHours.Value} h" : "off")}");
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO {state}";
            case "on":
            case "off":
                Settings.Repairs.Value = words[0] == "on";
                return $"PASS repairs {words[0]}";
            case "hours":
                Settings.RepairHours.Value = number;
                return $"{(Settings.RepairHours.Value == number ? "PASS" : "FAIL")} {Settings.RepairHours.Value} hours";
            case "count":
                ForgetCounts();
                return "PASS counting from now on";
            case "damaged":
                return $"{(own.Count >= number ? "PASS" : "FAIL")} {state}";
            case "begun":
                return $"{(_steps > 0 && own.Count > 0 ? "PASS" : "FAIL")} {state}";
            case "whole":
                return $"{(own.Count == 0 && _finished >= number ? "PASS" : "FAIL")} {state}";
            case "untouched":
                return $"{(own.Count > 0 && _steps == 0 ? "PASS" : "FAIL")} {state}";
            case "others":
                return $"{(others.Count >= number ? "PASS" : "FAIL")} {state}";
            case "saved":
                Remember();
                var again = RepairPlan.Load(Worlds.Data.Parts.GetValueOrDefault(DataName));
                var kept = own.Count(p => Math.Abs(again.CreditOf(p.Key) - _plan.CreditOf(p.Key)) < 0.002f);
                return $"{(own.Count > 0 && kept == own.Count && own.Any(p => again.CreditOf(p.Key) > 0f) ? "PASS" : "FAIL")} the waiting time of {kept} of {own.Count} piece(s) can be saved and read again";
            default:
                return "FAIL core repair status, on, off, hours 8, count, damaged 3, begun, whole, untouched, others, saved";
        }
    }
}
