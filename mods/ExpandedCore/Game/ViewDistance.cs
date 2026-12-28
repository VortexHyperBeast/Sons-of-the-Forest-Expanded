using System.Reflection;
using System.Runtime.CompilerServices;
using Construction;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Crafting.Structures;
using Sons.Inventory;
using Sons.Lodding;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// See what players built, and if wanted the island too, from further away. Only for this PC, nothing goes to the others.
/// The game hides a built piece for three reasons, and all three are moved out:
/// a grid switches off all pieces outside a circle around the player (<see cref="CullingGrid"/>), each piece disappears when it is small
/// on the screen (its LODGroup), and the camera leaves out whole layers beyond a distance (<see cref="CullDistanceManager"/>).
/// The things on shelves and in holders have a distance of their own (<see cref="StructureStorageLods"/>).
/// The grid never hears of a piece that hangs below another object, so all pieces are looked for in the game's own lists (<see cref="LookThrough"/>).
/// Trees, rocks and bushes go by the numbers of <see cref="LodManager"/>.
/// </summary>
internal sealed class ViewDistance : IFeature
{
    public const int Most = 4;
    private const float LookEvery = 0.5f;
    private const int StepsAtRest = 4;
    private const int StepsAfterChange = 60; // About 0.1 ms per frame, a base of 3000 pieces takes a second.
    private const int StructuresAfterChange = 5;
    private const int StructuresAtRest = 2; // At each turn, about 10 times a second.
    private const float MarkAround = 40f;

    public static readonly Type[] GameTypes =
    {
        typeof(CullingGrid), typeof(LODGroup), typeof(LOD), typeof(CullDistanceManager), typeof(CullDistanceSettings), typeof(LayerCullDistanceSetting), typeof(LodManager), typeof(StructureStorageLods),
        typeof(RuntimeStructureDatabase), typeof(Structure), typeof(Renderer), typeof(ScrewStructureManager), typeof(IScrewStructure),
    };

    /// <summary>One built piece, or the contents of one shelf.</summary>
    private sealed class Thing
    {
        public LODGroup Piece;
        public StructureStorageLods Storage;
        public float Usual; // The game's value.
        public float UsualActive;
        public int Times = 1;
        public bool LayerKnown;

        public bool Destroyed => Piece == null && Storage == null;

        public void Set(int times)
        {
            if (times == Times)
                return;
            if (Piece != null)
            {
                if (Times == 1)
                    Usual = Piece.size;
                Piece.size = Usual * times;
            }
            else if (Storage != null)
            {
                if (Times == 1)
                    (Usual, UsualActive) = (Storage._radius, Storage._activeRadius);
                Storage._radius = Usual * times;
                Storage._activeRadius = UsualActive * times;
            }

            Times = times;
        }
    }

    private static readonly SafeMode Safe = new();
    private static readonly Dictionary<IntPtr, Thing> Known = new();
    private static readonly List<Thing> All = new();
    private static readonly Dictionary<IntPtr, (LayerCullDistanceSetting Setting, float Usual)> Layers = new();
    private static readonly List<(Il2CppStructArray<float> Numbers, float[] Usual)> WorldNumbers = new();
    private static readonly List<LODGroup> Found = new();
    private static bool _patched;
    private static int _type; // Where the search through the game's lists is: the kind of piece (-1 = finished blueprints) and its place in the list.
    private static int _place;
    private static int _toLookThrough;
    private static int _built;
    private static int _told; // Pieces the grid was told about, and those only the search found.
    private static int _searched;
    private static int _buildings = 1; // As set right now.
    private static int _world = 1;
    private static int _layerMask; // Layers of built pieces.
    private static int _layersDone;
    private static CullingGrid _grid;
    private static float _usualRadius;
    private static bool? _gridKeepsInside;
    private static IntPtr _layerAsset;
    private static int _cursor;
    private static int _left;
    private static float _nextLook;

    // For tests.
    private static readonly List<Structure> Marked = new();
    private static readonly Dictionary<int, float> SeenUpTo = new();
    private static Vector3 _mark;
    private static float _frames;
    private static float _framesTime;
    private static float _longest;
    private static float _countUntil; // Frames are only counted for a while after a test asked for something.
    private static string _lastFrames = "not measured yet";

    public string Name => "view distance";
    public float Rest => _left > 0 || _toLookThrough > 0 || Time.realtimeSinceStartup < _countUntil ? 0f : 0.1f;

    public string Doing { get; private set; } = "";

    /// <summary>By hand and not with the others, so that a changed game only costs this feature.</summary>
    public static void Patch(HarmonyLib.Harmony harmony)
    {
        try
        {
            HarmonyMethod Mine(string name) => new(typeof(ViewDistance).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
            harmony.Patch(AccessTools.Method(typeof(CullingGrid), nameof(CullingGrid.Register)), postfix: Mine(nameof(AfterRegister)));
            harmony.Patch(AccessTools.Method(typeof(StructureStorageLods), nameof(StructureStorageLods.Activate)), postfix: Mine(nameof(AfterStorage)));
            _patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"view distance: buildings stay as in the game: {e}");
        }
    }

    // ---- what the game tells ----

    /// <summary>The game calls it for every piece that is built or loaded, and again after each change of a wall.</summary>
    private static void AfterRegister(LODGroup lg)
    {
        if (Safe.Off || lg is null)
            return;
        try
        {
            if (Add(lg.Pointer, new Thing { Piece = lg }))
                _told++;
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void AfterStorage(StructureStorageLods __instance)
    {
        if (Safe.Off || __instance is null)
            return;
        try
        {
            Add(__instance.Pointer, new Thing { Storage = __instance, LayerKnown = true });
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>True if it is new.</summary>
    private static bool Add(IntPtr key, Thing thing)
    {
        if (Known.ContainsKey(key))
            return false;
        thing.Set(_buildings);
        Known[key] = thing;
        All.Add(thing);
        return true;
    }

    // ---- what the game does not tell ----

    /// <summary>The next few pieces in the game's lists. It goes round and round, because a wall gets other pictures when it is finished or repaired.</summary>
    private static void LookThrough(int steps)
    {
        if (!RuntimeStructureDatabase.TryGetInstance(out var database) || database == null || database._structureLists == null)
            return;
        var lists = database._structureLists;
        var kinds = 0;
        while (steps > 0)
        {
            if (_type < 0)
            {
                var finished = ScrewStructureManager.TryGetInstance(out var manager) && manager != null ? manager._structures : null;
                if (finished == null || _place >= finished.Count)
                {
                    (_type, _place) = (0, 0);
                    continue;
                }

                Look(finished[_place++]);
                Step();
                continue;
            }

            if (_type >= lists.Length)
            {
                (_type, _place) = (-1, 0);
                if (kinds > 0)
                    return; // Once around is enough for one frame.
                kinds++;
                continue;
            }

            var list = lists[_type];
            if (list == null || _place >= list.Count)
            {
                (_type, _place) = (_type + 1, 0);
                if (list == null || list.Count == 0)
                    continue; // Asking for an empty list is cheap.
            }
            else
            {
                Look(list[_place++]);
            }

            Step();
        }

        void Step()
        {
            steps--;
            if (_toLookThrough > 0)
                _toLookThrough--;
        }
    }

    private static void Look(Structure structure)
    {
        if (structure == null)
            return; // The place of one that was destroyed.
        Found.Clear();
        foreach (var piece in structure.GetComponentsInChildren<LODGroup>(true))
            Found.Add(piece);
        AddFound();
        if (Found.Count == 0)
            NoteLayer(structure.GetComponentInChildren<Renderer>(true));
    }

    private static void Look(IScrewStructure finished)
    {
        var thing = finished?.TryCast<MonoBehaviour>();
        if (thing == null)
            return;
        Found.Clear();
        // Only its own picture: what lies on a shelf has a distance of its own.
        var piece = thing.GetComponentInChildren<LODGroup>(true);
        if (piece != null)
            Found.Add(piece);
        AddFound();
        if (Found.Count == 0)
            NoteLayer(thing.GetComponentInChildren<Renderer>(true));
    }

    private static void AddFound()
    {
        foreach (var piece in Found)
        {
            if (Add(piece.Pointer, new Thing { Piece = piece }))
                _searched++;
        }
    }

    private static void NoteLayer(Renderer picture)
    {
        if (picture != null)
            _layerMask |= 1 << picture.gameObject.layer;
    }

    /// <summary>How many places the game's lists have. New pieces make it go through all of them again, quickly.</summary>
    private static int CountBuilt()
    {
        var count = ScrewStructureManager.TryGetInstance(out var manager) && manager != null && manager._structures != null ? manager._structures.Count : 0;
        if (!RuntimeStructureDatabase.TryGetInstance(out var database) || database == null || database._structureLists == null)
            return count;
        foreach (var list in database._structureLists)
            count += list?.Count ?? 0;
        return count;
    }

    private static void Failed(Exception e)
    {
        CoreLog.Fail($"view distance: {e}");
        if (Safe.Error(Time.realtimeSinceStartup))
            CoreLog.Fail("view distance: too many errors, new buildings stay as in the game until the main menu");
    }

    // ---- every frame ----

    public void Update(float now)
    {
        if (!LocalPlayer.IsInWorld)
            return;
        if (now < _countUntil)
            CountFrame();
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Doing = "looking at the settings";
            Look();
        }

        Doing = "going through the pieces";
        for (var steps = _left > 0 ? StepsAfterChange : StepsAtRest; steps > 0 && All.Count > 0; steps--)
        {
            _cursor = _cursor >= All.Count ? 0 : _cursor;
            if (_left > 0)
                _left--;
            Visit(_cursor);
        }

        if (_buildings == 1 || Safe.Off)
            return; // As in the game: nothing to look for.
        Doing = "looking for pieces";
        try
        {
            LookThrough(_toLookThrough > 0 ? StructuresAfterChange : StructuresAtRest);
        }
        catch (Exception e)
        {
            _place++; // Not the same one again.
            Failed(e);
        }
    }

    private static void Visit(int index)
    {
        var thing = All[index];
        if (thing.Destroyed)
        {
            Forget(thing);
            All[index] = All[^1];
            All.RemoveAt(All.Count - 1);
            return;
        }

        _cursor++;
        thing.Set(_buildings);
        if (thing.LayerKnown)
            return;
        thing.LayerKnown = true;
        NoteLayer(thing.Piece.GetComponentInChildren<Renderer>(true));
    }

    private static void Forget(Thing thing)
    {
        foreach (var (key, value) in Known)
        {
            if (value != thing)
                continue;
            Known.Remove(key);
            return;
        }
    }

    private static void Look()
    {
        var buildings = _patched && !Safe.Off ? Math.Clamp(Settings.BuildingDistance.Value, 1, Most) : 1;
        var world = Math.Clamp(Settings.WorldDistance.Value, 1, Most);
        var changed = buildings != _buildings || world != _world;
        if (buildings != _buildings)
        {
            _buildings = buildings;
            _left = All.Count;
            _built = 0;
        }

        if (_buildings > 1)
        {
            var built = CountBuilt();
            if (built != _built)
                (_built, _toLookThrough) = (built, built + 100); // The kinds without a piece count a little.
        }

        if (world != _world && FindWorldNumbers())
        {
            _world = world;
            ScaleWorld();
        }

        ScaleGrid();
        ScaleLayers(changed);
    }

    /// <summary>The circle outside of which the game switches off everything built.</summary>
    private static void ScaleGrid()
    {
        if (_grid == null)
        {
            if (!CullingGrid.TryGetInstance(out var grid) || grid == null)
                return;
            _grid = grid;
            _usualRadius = grid._onRadius;
            _gridKeepsInside = null;
        }

        var wanted = _usualRadius * _buildings;
        if (_buildings > 1 && !KeepsInside(_grid))
            wanted = Math.Max(_usualRadius, Math.Min(wanted, ToEdge(_grid)));
        if (Math.Abs(_grid._onRadius - wanted) < 0.5f || !_grid.enabled || Time.frameCount < _grid._freezeUpdateUntilFrame)
            return;
        _grid._onRadius = wanted;
        // Goes through all cells once; otherwise the game only looks at the rim, when the player moves on.
        _grid.ToggleSuperStructureCulling(true);
    }

    /// <summary>A larger circle reaches over the rim of the grid. Asks the game's own calculation if it cuts it off there.</summary>
    private static bool KeepsInside(CullingGrid grid)
    {
        if (_gridKeepsInside is { } known)
            return known;
        var before = grid._onRadius;
        try
        {
            grid._onRadius = _usualRadius * Most;
            var (min, max) = Range(grid, new Vector2Int(0, 0));
            var (min2, max2) = Range(grid, new Vector2Int(grid._gridSize - 1, grid._gridSize - 1));
            var good = min.x >= 0 && min.y >= 0 && max2.x <= grid._gridSize && max2.y <= grid._gridSize;
            CoreLog.Info($"view distance: grid of {grid._gridSize} cells of {grid._gridCellWorldSize:0.#}, usual radius {_usualRadius:0.#}; four times as far in the corners: {Show(min)} to {Show(max)}, {Show(min2)} to {Show(max2)}, {(good ? "the game cuts it off" : "we cut it off")}");
            _gridKeepsInside = good;
        }
        catch (Exception e)
        {
            CoreLog.Info($"view distance: the game's calculation of the grid was not found, we cut it off: {e.Message}");
            _gridKeepsInside = false;
        }
        finally
        {
            grid._onRadius = before;
        }

        return _gridKeepsInside.Value;
    }

    private static string Show(Vector2Int cell) => $"{cell.x} {cell.y}";

    /// <summary>In a method of its own: the name was made by the tool that reads the game and could be missing on a PC.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (Vector2Int Min, Vector2Int Max) Range(CullingGrid grid, Vector2Int cell)
    {
        grid.Method_Private_Void_Vector2Int_byref_Vector2Int_byref_Vector2Int_PDM_0(cell, out var min, out var max);
        return (min, max);
    }

    /// <summary>From the player to the nearest rim of the grid, one cell less.</summary>
    private static float ToEdge(CullingGrid grid)
    {
        var me = LocalPlayer.Transform.position;
        var (x, y) = (grid.WorldToGridX(me.x), grid.WorldToGridY(me.z));
        var cells = Math.Min(Math.Min(x, y), Math.Min(grid._gridSize - 1 - x, grid._gridSize - 1 - y)) - 1;
        // In steps, so that walking does not change it all the time.
        return Math.Max(0, cells / 4 * 4) * grid._gridCellWorldSize;
    }

    /// <summary>The distance beyond which the camera leaves out a layer. 0 means never.</summary>
    private static void ScaleLayers(bool changed)
    {
        var manager = CullDistanceManager.Instance;
        var asset = manager == null ? null : manager._settingsAsset;
        if (asset == null || !changed && _layersDone == _layerMask && _layerAsset == asset.Pointer)
            return;
        (_layersDone, _layerAsset) = (_layerMask, asset.Pointer);
        foreach (var setting in asset._settings)
        {
            if (setting == null)
                continue;
            if (!Layers.TryGetValue(setting.Pointer, out var known))
                Layers[setting.Pointer] = known = (setting, setting.Renderer);
            var built = (_layerMask & 1 << setting.LayerIndex) != 0;
            setting.Renderer = known.Usual * Math.Max(_world, built ? _buildings : 1);
        }

        manager.UpdateCullDistances();
    }

    /// <summary>One number for each step of the game's own setting "draw distance", the game reads them all the time.</summary>
    private static bool FindWorldNumbers()
    {
        if (WorldNumbers.Count > 0)
            return true;
        var manager = LodManager.Instance;
        if (manager == null)
            return false;
        foreach (var numbers in new[] { manager.RangeMultiplierPerQuality, manager.RangeMultiplierPerQualitySmall, manager.StipplingRangeMultiplierPerQuality })
        {
            if (numbers != null)
                WorldNumbers.Add((numbers, numbers.ToArray()));
        }

        return WorldNumbers.Count > 0;
    }

    private static void ScaleWorld()
    {
        foreach (var (numbers, usual) in WorldNumbers)
        {
            for (var i = 0; i < usual.Length; i++)
                numbers[i] = usual[i] * _world;
        }
    }

    /// <summary>These numbers live as long as the game runs, so they are put back in the main menu.</summary>
    public void Reset()
    {
        (_buildings, _world, _layerMask, _layersDone, _cursor, _left, _nextLook) = (1, 1, 0, 0, 0, 0, 0f);
        (_type, _place, _toLookThrough, _built, _told, _searched) = (0, 0, 0, 0, 0, 0);
        ScaleWorld();
        foreach (var (setting, usual) in Layers.Values)
        {
            if (setting != null)
                setting.Renderer = usual;
        }

        WorldNumbers.Clear();
        Layers.Clear();
        Known.Clear();
        All.Clear();
        Found.Clear();
        Marked.Clear();
        SeenUpTo.Clear();
        Safe.Reset();
        _grid = null;
        _layerAsset = IntPtr.Zero;
    }

    // ---- tests ----

    private static void CountFrame()
    {
        var took = Time.unscaledDeltaTime;
        _frames++;
        _framesTime += took;
        _longest = Math.Max(_longest, took);
        if (_framesTime < 5f)
            return;
        _lastFrames = FormattableString.Invariant($"{_frames / _framesTime:0.0} frames per second in the last 5 s, longest frame {_longest * 1000f:0} ms");
        _frames = _framesTime = _longest = 0f;
    }

    /// <summary>"buildings 4", "world 2", "mark", "seen", "further", "limits", "fps".</summary>
    public static string Test(string text)
    {
        _countUntil = Time.realtimeSinceStartup + 60f;
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var times = words.Length > 1 && int.TryParse(words[1], out var number) && number is >= 1 and <= Most ? number : 0;
        switch (words.FirstOrDefault())
        {
            case "buildings" when times > 0:
                Settings.BuildingDistance.Value = times;
                return $"PASS buildings {times} times as far, {All.Count} pieces known";
            case "world" when times > 0:
                Settings.WorldDistance.Value = times;
                return $"PASS trees and rocks {times} times as far";
            case "mark":
                return Mark();
            case "seen":
                return Seen();
            case "further":
                return Further();
            case "limits":
                return Limits();
            case "fps":
                return $"INFO buildings {_buildings}x, world {_world}x: {_lastFrames}";
            default:
                return "FAIL core view buildings 1 to 4, world 1 to 4, mark, seen, further, limits, fps";
        }
    }

    /// <summary>Watches the pieces themselves and not their pictures: the game may swap those when nobody looks.</summary>
    private static string Mark()
    {
        var me = LocalPlayer.Transform.position;
        Marked.Clear();
        SeenUpTo.Clear();
        if (!RuntimeStructureDatabase.TryGetInstance(out var database) || database == null)
            return "FAIL the game's list of buildings was not found";
        foreach (var list in database._structureLists)
        {
            for (var i = 0; list != null && i < list.Count; i++)
            {
                var structure = list[i];
                if (structure != null && Vector3.Distance(structure.transform.position, me) < MarkAround)
                    Marked.Add(structure);
            }
        }

        if (Marked.Count == 0)
            return $"FAIL nothing built within {MarkAround:0} m, {CountBuilt()} in the game's lists, patched {_patched}";
        _mark = Marked.Aggregate(Vector3.zero, (sum, s) => sum + s.transform.position) / Marked.Count;
        var below = Marked.Where(s => s.transform.parent != null).ToList();
        var bare = Marked.Count(s => Pictures(s).Length == 0);
        return $"PASS {Marked.Count} pieces are watched, {below.Count} hang below another object{(below.Count == 0 ? "" : $" ({string.Join(", ", below.Select(s => s.transform.parent.name).Distinct().Take(3))})")}, {bare} have no steps of detail; {Counts()}";
    }

    private static string Counts() => $"{_told} told by the grid, {_searched} found by looking, {All.Count} known now, {All.Count(t => t.Times == _buildings)} of them at {_buildings}x";

    private static LODGroup[] Pictures(Structure structure) => structure.GetComponentsInChildren<LODGroup>(true).ToArray();

    /// <summary>What the camera really draws right now. The player has to look at it.</summary>
    private static string Seen()
    {
        var pieces = Marked.Where(s => s != null).ToList();
        if (pieces.Count == 0)
            return "FAIL core view mark first, next to a building";
        var drawn = pieces.Count(s => s.GetComponentsInChildren<Renderer>().Any(r => r.isVisible));
        var off = pieces.Count(s => CullingGrid.IsCellCulled(s.transform.position));
        var away = Vector3.Distance(LocalPlayer.Transform.position, _mark);
        if (drawn * 2 >= pieces.Count)
            SeenUpTo[_buildings] = Math.Max(SeenUpTo.GetValueOrDefault(_buildings), away);
        return FormattableString.Invariant($"INFO at {_buildings}x from {away:0} m: {drawn} of {pieces.Count} pieces are drawn, {off} are in cells the grid switches off; {Counts()}; {_lastFrames}");
    }

    private static string Further()
    {
        var text = string.Join(", ", SeenUpTo.OrderBy(s => s.Key).Select(s => FormattableString.Invariant($"{s.Key}x up to {s.Value:0} m")));
        var good = SeenUpTo.TryGetValue(1, out var usual) && SeenUpTo.Any(s => s.Key > 1 && s.Value > usual * 1.4f);
        return $"{(good ? "PASS" : "FAIL")} the building was drawn at {(text == "" ? "no distance" : text)}";
    }

    /// <summary>Which of the three reasons comes first, by the numbers. For finding out why something is still hidden.</summary>
    private static string Limits()
    {
        var camera = LocalPlayer.MainCam;
        var tangent = MathF.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        var distances = camera.layerCullDistances;
        var bias = QualitySettings.lodBias;
        var sizes = new List<float>();
        var layers = new List<string>();
        foreach (var piece in Marked.Where(s => s != null).SelectMany(Pictures).Take(60))
        {
            var steps = piece.GetLODs();
            if (steps.Length == 0)
                continue;
            var last = steps[steps.Length - 1].screenRelativeTransitionHeight;
            sizes.Add(last <= 0f ? float.MaxValue : piece.size * piece.transform.lossyScale.y * bias / (2f * tangent * last));
            var picture = piece.GetComponentInChildren<Renderer>(true);
            if (picture != null)
                layers.Add($"{LayerMask.LayerToName(picture.gameObject.layer)} {distances[picture.gameObject.layer]:0}");
        }

        if (sizes.Count == 0)
            return Marked.Count == 0 ? "FAIL core view mark first, next to a building" : "FAIL the marked pieces have no steps of detail";
        sizes.Sort();
        return FormattableString.Invariant($"INFO at {_buildings}x: circle of the grid {(_grid == null ? 0f : _grid._onRadius):0} (usual {_usualRadius:0}), pieces too small beyond {sizes[0]:0} to {sizes[^1]:0} m (half of them {sizes[sizes.Count / 2]:0}), layers {string.Join(", ", layers.Distinct())} (0 = no limit), {Counts()}, camera up to {camera.farClipPlane:0} m, detail factor {bias:0.##}, world numbers {string.Join(" ", LodManager.Instance.RangeMultiplierPerQuality.ToArray().Select(n => n.ToString("0.##")))}");
    }
}
