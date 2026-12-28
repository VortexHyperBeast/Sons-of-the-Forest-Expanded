using System.Reflection;
using Construction;
using HarmonyLib;
using Sons.Environment;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Damaged pieces of a base repair themselves by the game's clock, sleeping included. The host does it with the function of the game's repair tool,
/// so guests see it and the game saves the health itself. What was destroyed stays gone.
/// That function moves planks of a floor to the nearest place of its pattern, which is the neighbour's for one that was pushed far. So the places are
/// remembered before a hit bends a piece (<see cref="PieceShapes"/>) and set again once it is whole, also after a player's repair tool.
/// What counts as a base and when a piece is due is in <see cref="RepairPlan"/>.
/// </summary>
internal sealed class Repairs : IFeature
{
    private const string DataName = "repairs";
    private const string ShapesName = "repair shapes";
    private const float PassEvery = 10f;
    private const float StepEvery = 0.05f; // Every step goes to the guests.
    private const float Whole = 0.0005f;

    public static readonly Type[] GameTypes =
    {
        typeof(StructureDestructionManager), typeof(Structure), typeof(StructureInfo), typeof(TimeOfDayHolder), typeof(TimeOfDay), typeof(RuntimeStructureDatabase),
        typeof(Il2CppSystem.Collections.Generic.Dictionary<Structure, StructureInfo>), typeof(Il2CppSystem.Collections.Generic.Dictionary<Structure, StructureInfo>.Enumerator), typeof(Il2CppSystem.Collections.Generic.KeyValuePair<Structure, StructureInfo>),
    };

    private sealed class Piece
    {
        public long Key;
        public Structure Structure;
        public StructureInfo Info;
        public float Missing => Info.MaxHealth <= 0f ? 0f : Mathf.Clamp01(1f - Info.Health / Info.MaxHealth);
    }

    /// <summary>The game's own repair fails on these with an error, so they are mended here.</summary>
    private static readonly HashSet<long> Refused = new();
    private static readonly Dictionary<int, bool> BaseKinds = new();
    private static readonly Queue<Piece> Due = new();
    private static readonly List<Piece> Waiting = new();
    private static StructureDestructionManager _damage;
    private static RepairPlan _plan = new();
    private static PieceShapes _shapes = new();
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
    private static int _mended;
    private static int _straightened;

    public string Name => "repairs";
    public float Rest => Due.Count > 0 ? 0f : 0.1f;

    public string Doing { get; private set; } = "";

    internal static double Hours
    {
        get
        {
            var time = TimeOfDayHolder.GetTimeOfDay();
            return time.Days * 24d + time.Hours + time.Minutes / 60d + time.Seconds / 3600d;
        }
    }

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        // The game calls it right before it bends a piece and right after a piece is whole. Not its TryRepair: that one throws, which must not go through a patch.
        harmony.Patch(AccessTools.Method(typeof(StructureDestructionManager), nameof(StructureDestructionManager.SyncDistortedStructure)) ?? throw new MissingMethodException("SyncDistortedStructure"),
            postfix: new HarmonyMethod(typeof(Repairs).GetMethod(nameof(AfterBentOrWhole), BindingFlags.NonPublic | BindingFlags.Static)));
        Worlds.Saving += SaveShapes;
    }

    public bool Prepare()
    {
        if (!LocalPlayer.IsInWorld)
            return false;
        FindDamage();
        Warm();
        return true;
    }

    private static void FindDamage() => _damage = StructureDestructionManager.TryGetInstance(out var damage) ? damage : null;

    public void Reset()
    {
        Due.Clear();
        Waiting.Clear();
        Refused.Clear();
        _plan = new RepairPlan();
        _shapes = new PieceShapes();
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
            Refused.Clear();
            _plan = RepairPlan.Load(_readFrom.Parts.GetValueOrDefault(DataName));
            _shapes.Load(_readFrom.Parts.GetValueOrDefault(ShapesName));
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

    /// <summary>What the first damage would need for the first time, with a made-up piece.</summary>
    private static void Warm()
    {
        _ = Hours;
        if (_damage != null)
        {
            _ = _damage.GetIl2CppType().Name;
            _ = _damage._structureHealth.Count;
            _ = Damaged(true).Count;
            try
            {
                _damage._distortedStructures.Remove(null);
                StructureDestructionManager.TryRepair(null, out _);
            }
            catch (Exception)
            {
                // The first error of the game costs 60 ms. Here nobody notices.
            }
        }

        var plan = new RepairPlan();
        var piece = new Dictionary<long, float> { [1] = 0.5f };
        plan.Pass(piece, 1f, RepairPlan.UsualHours);
        plan.Pass(piece, 1f, RepairPlan.UsualHours);
        _ = plan.Due(1, 0.5f);
        plan = RepairPlan.Load(plan.Save());
        plan.Repaired(1, 0.5f, 0.3f);
        plan.Pass(new Dictionary<long, float>(), 1f, RepairPlan.UsualHours);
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
        var missing = new Dictionary<long, float>();
        foreach (var piece in damaged)
            missing[piece.Key] = piece.Missing;
        _plan.Pass(missing, passed, Settings.RepairHours.Value);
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
        var keys = new HashSet<long>();
        foreach (var pair in _damage._structureHealth)
        {
            var structure = pair.Key;
            if (structure == null || IsBase(structure) != ofBase)
                continue;
            // Two with the same number would be a fault of the game; one of them is enough.
            var key = KeyOf(structure);
            if (keys.Add(key))
                found.Add(new Piece { Key = key, Structure = structure, Info = pair.Value });
        }

        return found;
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
        var whole = false;
        if (Refused.Contains(piece.Key))
        {
            whole = Mend(piece);
        }
        else
        {
            try
            {
                StructureDestructionManager.TryRepair(piece.Structure, out whole);
            }
            catch (Exception e)
            {
                Refused.Add(piece.Key);
                CoreLog.Info($"repairs: the game cannot repair {Describe(piece)}, it is mended here: {e.Message.Split('\n')[0].Trim()}");
                // The health goes up before the game fails.
                whole = piece.Missing < before - Whole ? piece.Missing <= Whole && Finish(piece) : Mend(piece);
            }
        }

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

    /// <summary>One step without the game's repair function.</summary>
    /// <returns>True when the piece is whole.</returns>
    private static bool Mend(Piece piece)
    {
        piece.Info.Health = Math.Min(piece.Info.MaxHealth, piece.Info.Health + piece.Info.MaxHealth * _plan.Step);
        return piece.Missing <= Whole && Finish(piece);
    }

    /// <summary>What the game does after the last step: the piece is off its lists, here and on the guests' PCs.</summary>
    private static bool Finish(Piece piece)
    {
        _mended++;
        _damage._structureHealth.Remove(piece.Structure);
        if (_damage._distortedStructures.Remove(piece.Structure))
            StructureDestructionManager.SyncDistortedStructure(piece.Structure, false);
        return true;
    }

    private static void AfterBentOrWhole(Structure s, bool isDamaged)
    {
        if (BoltNetwork.isClient || s == null)
            return;
        try
        {
            if (!IsBase(s))
                return;
            if (isDamaged)
            {
                // The game does the same next: far away several logs are drawn as one.
                CombinedLodUtils.ImmediateRollbackToRegularElements(s);
                _shapes.Remember(KeyOf(s), PartsOf(s));
            }
            else
            {
                Straighten(s);
            }
        }
        catch (Exception e)
        {
            CoreLog.Fail($"repairs: the shape of a piece: {e.Message.Split('\n')[0].Trim()}");
        }
    }

    private static void Straighten(Structure structure)
    {
        var now = PartsOf(structure);
        var before = _shapes.Take(KeyOf(structure), now);
        if (before == null)
            return;
        var moved = 0;
        for (var i = 0; i < now.Count; i++)
        {
            if (PieceShapes.Same(now[i], before[i]))
                continue;
            var (place, turn) = before[i];
            structure.ElementRoot.GetChild(i).SetPositionAndRotation(new Vector3(place.X, place.Y, place.Z), new Quaternion(turn.X, turn.Y, turn.Z, turn.W));
            moved++;
        }

        if (moved == 0)
            return;
        _straightened++;
        RuntimeStructureDatabase.EditedStructureElements(structure, false); // This also tells the guests.
        CoreLog.Info($"repairs: {structure.GetIl2CppType().Name} {structure.InstanceID}: {moved} of {now.Count} part(s) were not back at their old place, now they are");
    }

    private static List<PieceShapes.Part> PartsOf(Structure structure)
    {
        var root = structure.ElementRoot;
        var parts = new List<PieceShapes.Part>();
        for (var i = 0; i < root.childCount; i++)
        {
            var part = root.GetChild(i);
            var (place, turn) = (part.position, part.rotation);
            parts.Add(new PieceShapes.Part(new System.Numerics.Vector3(place.x, place.y, place.z), new System.Numerics.Quaternion(turn.x, turn.y, turn.z, turn.w)));
        }

        return parts;
    }

    private static void SaveShapes()
    {
        if (_readFrom != Worlds.Data || _damage == null)
            return; // What is in there has not been read yet.
        var bent = new HashSet<long>();
        foreach (var structure in _damage._distortedStructures)
        {
            if (structure != null)
                bent.Add(KeyOf(structure));
        }

        if (_shapes.Count > 0 && bent.Count > 0)
            Worlds.Data.Parts[ShapesName] = _shapes.Save(bent.Contains);
        else
            Worlds.Data.Parts.Remove(ShapesName);
    }

    private static long KeyOf(Structure structure) => RepairPlan.Key(structure.TypeID, structure.InstanceID);

    /// <summary>With what it is connected to, to find out why the game fails.</summary>
    private static string Describe(Piece piece)
    {
        var structure = piece.Structure;
        var name = $"{structure.GetIl2CppType().Name} {structure.InstanceID}";
        try
        {
            var linked = new List<string>();
            for (var i = 0; i < structure._structures.Length; i++)
            {
                if (structure._structures[i] != null)
                    linked.Add($"{structure.GetDirName(i)}={structure._structures[i].GetIl2CppType().Name}");
            }

            return $"{name} ({structure.CountElements()} part(s), {string.Join(" ", linked)})";
        }
        catch (Exception)
        {
            return name; // It is broken in some way, and this is only for the log.
        }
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

    private static void ForgetCounts() => (_steps, _finished, _blocked, _mended, _straightened, _failedStepNoted) = (0, 0, 0, 0, 0, false);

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
        var state = FormattableString.Invariant($"{own.Count} damaged piece(s) of a base, most missing {(own.Count == 0 ? 0f : own.Max(p => p.Missing)):0.00}, {others.Count} other damaged thing(s); repairs {_steps}, made whole {_finished}, had to wait {_blocked}, finished without the game's function {_mended}, put straight {_straightened}; clock {Hours:0.00} h, {(Settings.Repairs.Value ? $"on, {Settings.RepairHours.Value} h" : "off")}");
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
