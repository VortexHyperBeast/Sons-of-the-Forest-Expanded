using Construction;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Environment;
using UnityEngine;

namespace ExpandedCore;

/// <summary>Where players have built. The game keeps no list that is cheap to read, so the near surroundings are felt out.</summary>
internal static class Homestead
{
    public static readonly Type[] GameTypes = { typeof(Structure), typeof(StructureDestructionManager), typeof(Collider), typeof(Physics) };

    private static readonly Dictionary<int, string> Kinds = new();
    private static Il2CppReferenceArray<Collider> _found;

    /// <summary>The name of the game's type, such as "WallStructure".</summary>
    public static string KindOf(Structure piece)
    {
        var type = piece.TypeID;
        if (!Kinds.TryGetValue(type, out var kind))
            Kinds[type] = kind = piece.GetIl2CppType().Name;
        return kind;
    }

    /// <summary>Pieces of a base around a place, each one once. Costs about as much as there are things there: not every frame.</summary>
    public static List<Structure> Pieces(Vector3 place, float within, bool one = false)
    {
        _found ??= new Il2CppReferenceArray<Collider>(160);
        var pieces = new List<Structure>();
        var seen = new HashSet<IntPtr>();
        var count = Physics.OverlapSphereNonAlloc(place, within, _found, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (var i = 0; i < count; i++)
        {
            var collider = _found[i];
            if (collider == null)
                continue;
            var piece = collider.GetComponentInParent<Structure>();
            if (piece == null || !seen.Add(piece.Pointer) || !RepairPlan.IsBase(KindOf(piece)))
                continue;
            pieces.Add(piece);
            if (one)
                break;
        }

        return pieces;
    }

    public static bool IsNear(Vector3 place, float within) => Pieces(place, within, true).Count > 0;

    /// <summary>0 to 1. Only pieces that were hit have a number in the game.</summary>
    public static float HealthOf(Structure piece)
    {
        if (!StructureDestructionManager.TryGetInstance(out var damage) || damage == null || !damage._structureHealth.TryGetValue(piece, out var info) || info == null || info.MaxHealth <= 0f)
            return 1f;
        return Mathf.Clamp01(info.Health / info.MaxHealth);
    }

    /// <summary>The weakest wall, door or fence around a place, null when there is none.</summary>
    public static (Structure Piece, float Weakness)? WeakestWall(Vector3 place, float within)
    {
        (Structure, float)? best = null;
        foreach (var piece in Pieces(place, within))
        {
            var weakness = ScoutRules.Weakness(KindOf(piece), HealthOf(piece));
            if (weakness > 0f && (best == null || weakness > best.Value.Item2))
                best = (piece, weakness);
        }

        return best;
    }

    public static void Warm(Vector3 place) => _ = (WeakestWall(place, 5f), IsNear(place, 5f));
}
