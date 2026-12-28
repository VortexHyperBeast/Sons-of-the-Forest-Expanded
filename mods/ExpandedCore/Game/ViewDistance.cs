using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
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
/// Trees, rocks and bushes go by the numbers of <see cref="LodManager"/>.
/// </summary>
internal sealed class ViewDistance : IFeature
{
    public const int Most = 4;
    private const float LookEvery = 0.5f;
    private const int StepsAtRest = 4;
    private const int StepsAfterChange = 60; // About 0.1 ms per frame, a base of 3000 pieces takes a second.
    private const float MarkAround = 40f;

    public static readonly Type[] GameTypes =
    {
        typeof(CullingGrid), typeof(LODGroup), typeof(LOD), typeof(CullDistanceManager), typeof(CullDistanceSettings), typeof(LayerCullDistanceSetting), typeof(LodManager), typeof(StructureStorageLods),
    };

    /// <summary>One built piece, or the contents of one shelf.</summary>
    private sealed class Thing
    {
        public LODGroup Piece;
        public StructureStorageLods Storage;
        public float Usual; // The game's value.
        public float UsualActive;
        public int Times = 1;
        public bool Gone;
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
    private static bool _patched;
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
    private static readonly List<Thing> Marked = new();
    private static readonly Dictionary<int, float> SeenUpTo = new();
    private static Vector3 _mark;
    private static float _frames;
    private static float _framesTime;
    private static float _longest;
    private static string _lastFrames = "not measured yet";

    public string Name => "view distance";

    public string Doing { get; private set; } = "";

    /// <summary>By hand and not with the others, so that a changed game only costs this feature.</summary>
    public static void Patch(HarmonyLib.Harmony harmony)
    {
        try
        {
            HarmonyMethod Mine(string name) => new(typeof(ViewDistance).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
            harmony.Patch(AccessTools.Method(typeof(CullingGrid), nameof(CullingGrid.Register)), postfix: Mine(nameof(AfterRegister)));
            harmony.Patch(AccessTools.Method(typeof(CullingGrid), nameof(CullingGrid.Unregister)), prefix: Mine(nameof(BeforeUnregister)));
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
            Add(lg.Pointer, new Thing { Piece = lg });
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void BeforeUnregister(LODGroup lg)
    {
        if (lg is null || !Known.Remove(lg.Pointer, out var thing))
            return;
        thing.Gone = true; // The list lets go of it on its next round.
        try
        {
            thing.Set(1);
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

    private static void Add(IntPtr key, Thing thing)
    {
        if (Known.ContainsKey(key))
            return;
        thing.Set(_buildings);
        Known[key] = thing;
        All.Add(thing);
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
    }

    private static void Visit(int index)
    {
        var thing = All[index];
        if (thing.Gone || thing.Destroyed)
        {
            if (!thing.Gone)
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
        var picture = thing.Piece.GetComponentInChildren<Renderer>(true);
        if (picture != null)
            _layerMask |= 1 << picture.gameObject.layer;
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

    private static string Mark()
    {
        var me = LocalPlayer.Transform.position;
        Marked.Clear();
        SeenUpTo.Clear();
        Marked.AddRange(All.Where(t => !t.Gone && t.Piece != null && Vector3.Distance(t.Piece.transform.position, me) < MarkAround));
        if (Marked.Count == 0)
            return $"FAIL nothing built within {MarkAround:0} m, {All.Count} pieces known, patched {_patched}";
        _mark = Marked.Aggregate(Vector3.zero, (sum, t) => sum + t.Piece.transform.position) / Marked.Count;
        return $"PASS {Marked.Count} pieces are watched, {All.Count(t => t.Storage != null)} shelves and holders known";
    }

    /// <summary>What the camera really draws right now. The player has to look at it.</summary>
    private static string Seen()
    {
        var pieces = Marked.Where(t => !t.Gone && t.Piece != null).ToList();
        if (pieces.Count == 0)
            return "FAIL core view mark first, next to a building";
        var drawn = pieces.Count(t => t.Piece.GetComponentsInChildren<Renderer>().Any(r => r.isVisible));
        var off = pieces.Count(t => CullingGrid.IsCellCulled(t.Piece.transform.position));
        var away = Vector3.Distance(LocalPlayer.Transform.position, _mark);
        if (drawn * 2 >= pieces.Count)
            SeenUpTo[_buildings] = Math.Max(SeenUpTo.GetValueOrDefault(_buildings), away);
        return FormattableString.Invariant($"INFO at {_buildings}x from {away:0} m: {drawn} of {pieces.Count} pieces are drawn, {off} switched off by the grid; {_lastFrames}");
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
        foreach (var piece in Marked.Where(t => !t.Gone && t.Piece != null).Select(t => t.Piece).Take(60))
        {
            var steps = piece.GetLODs();
            var last = steps[steps.Length - 1].screenRelativeTransitionHeight;
            sizes.Add(last <= 0f ? float.MaxValue : piece.size * piece.transform.lossyScale.y * bias / (2f * tangent * last));
            var picture = piece.GetComponentInChildren<Renderer>(true);
            if (picture != null)
                layers.Add($"{LayerMask.LayerToName(picture.gameObject.layer)} {distances[picture.gameObject.layer]:0}");
        }

        if (sizes.Count == 0)
            return "FAIL core view mark first, next to a building";
        sizes.Sort();
        return FormattableString.Invariant($"INFO at {_buildings}x: circle of the grid {(_grid == null ? 0f : _grid._onRadius):0} (usual {_usualRadius:0}), pieces too small beyond {sizes[0]:0} to {sizes[^1]:0} m (half of them {sizes[sizes.Count / 2]:0}), layers {string.Join(", ", layers.Distinct())} (0 = no limit), camera up to {camera.farClipPlane:0} m, detail factor {bias:0.##}, world numbers {string.Join(" ", LodManager.Instance.RangeMultiplierPerQuality.ToArray().Select(n => n.ToString("0.##")))}");
    }
}
