using System.Reflection;
using System.Text;
using HarmonyLib;
using Pathfinding;
using Sons.Ai.Vail;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// For tests: writes down which of the game's steps of a walk happen to one character in every frame, and inside which other step. So one run shows who ends a walk.
/// Nothing is patched before the first <c>core walks probe</c>, so players never pay for it.
/// </summary>
internal static class WalkTrace
{
    private const int MostLines = 24;

    private static readonly string[] Steps =
    {
        "UpdatePathState", "UpdateActiveAction", "ClearActiveAction", "EndCurrentAction", "ClearPath", "IncreasePathIndex", "HoldAtTarget", "SetupMoveToTarget", "StartPathMove", "FindPath",
        "CancelFindPath", "OnNavMeshPathFound", "PerformAction",
    };

    private static readonly StringBuilder Frame = new();
    private static readonly List<string> Lines = new();
    private static HarmonyLib.Harmony _harmony;
    private static IntPtr _watched;
    private static string _last;
    private static int _same;

    public static void Watch(VailActor actor)
    {
        if (_harmony == null)
            Patch();
        _watched = actor.Pointer;
        Frame.Clear();
        Lines.Clear();
        (_last, _same) = (null, 0);
    }

    /// <summary>Writes what happened to the log.</summary>
    public static void End(string title)
    {
        _watched = IntPtr.Zero;
        Flush();
        CoreLog.Info($"walks: trace of {title}: {Lines.Count} different frames after each other");
        foreach (var line in Lines.Take(MostLines))
            CoreLog.Info($"walks:   {line}");
    }

    /// <summary>Between the game's steps: what this mod does.</summary>
    public static void Note(IntPtr actor, string what)
    {
        if (actor == _watched && _watched != IntPtr.Zero)
            Frame.Append('[').Append(what).Append(']');
    }

    /// <summary>At the end of a frame.</summary>
    public static void Sample(VailActor actor)
    {
        if (actor.Pointer != _watched)
            return;
        var text = $"{Frame} | way {(actor._hasPath ? 1 : 0)} waits {(actor._waitingForPath ? 1 : 0)} goal {(actor._hasMoveToTarget ? 1 : 0)} does {actor._activeGroup?._name ?? "nothing"} pace {actor._currentAnimatorSpeed:0} state {actor.GetState()?._name}";
        Frame.Clear();
        if (text == _last)
        {
            _same++;
            return;
        }

        Flush();
        (_last, _same) = (text, 1);
    }

    private static void Flush()
    {
        if (_last != null && Lines.Count < 400)
            Lines.Add(_same > 1 ? $"{_same}x {_last}" : _last);
        _last = null;
    }

    private static void Patch()
    {
        _harmony = new HarmonyLib.Harmony("ExpandedCore.WalkTrace");
        HarmonyMethod Mine(string name) => new(typeof(WalkTrace).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        void Add(string step, string before)
        {
            try
            {
                var method = AccessTools.Method(typeof(VailActor), step) ?? throw new MissingMethodException(step);
                _harmony.Patch(method, Mine(before), Mine(nameof(After)));
            }
            catch (Exception e)
            {
                CoreLog.Info($"walks: {step} cannot be watched: {e.Message}");
            }
        }

        foreach (var step in Steps)
            Add(step, nameof(Before));
        Add(nameof(VailActor.InterruptCurrentAction), nameof(BeforeInterrupt));
        Add(nameof(VailActor.GotPathResult), nameof(BeforeResult));
    }

    private static void Before(VailActor __instance, MethodBase __originalMethod)
    {
        if (__instance.Pointer == _watched)
            Frame.Append(__originalMethod.Name).Append('(');
    }

    private static void BeforeInterrupt(VailActor __instance, InterruptReason reason)
    {
        if (__instance.Pointer == _watched)
            Frame.Append("Interrupt:").Append(reason).Append('(');
    }

    private static void BeforeResult(VailActor __instance, Pathfinding.Path result)
    {
        if (__instance.Pointer != _watched)
            return;
        Frame.Append("GotPathResult:").Append(result == null ? "null" : result.error ? result.errorLog : $"{result.vectorPath?.Count ?? 0} points").Append('(');
    }

    private static void After(VailActor __instance)
    {
        if (__instance.Pointer == _watched)
            Frame.Append(')');
    }
}
