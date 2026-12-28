using HarmonyLib;
using Sons.Cutscenes;
using Sons.Gameplay.GrabBag;
using Sons.Weapon;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>
/// "free": back to a player who can walk, whatever the last test left open: windows, bags, the book, cutscenes, lying on the ground. After dying the
/// cannibals have tied the player up: a real one looks down and cuts the rope, here the same button is pressed by code.
/// </summary>
internal static class Freeing
{
    private const float Longest = 100f, Again = 2f, SceneWithin = 25f;
    private const int StashAfter = 8, ForceAfter = 12;

    /// <summary>The button of the rope counts as pressed.</summary>
    private static bool _cuts;

    /// <summary>The scene with the rope asks for its button right now. Pressed at any other time it would be every button of the game, quick loading included.</summary>
    private static int _asking;

    private static PlayerInventory Bag => LocalPlayer.Inventory;

    private static bool IsFree => LocalPlayer.CurrentView == PlayerInventory.PlayerViews.World && !LocalPlayer.IsInMidAction && Intro.Playing() == null
                                  && !Virginia.IsDown(LocalPlayer.Entity);

    /// <param name="scene">After a death: the scene begins a few seconds later, until then the player looks free.</param>
    public static IEnumerable<Step> Run(bool scene)
    {
        if (LocalPlayer._instance == null)
            throw new CommandFailed("there is no world");
        CoreCommands.Ask("windows close");
        var end = Time.realtimeSinceStartup + Longest;
        if (scene)
            yield return Step.WaitUpTo(SceneWithin, () => !IsFree);
        var said = "";
        var tries = 0;
        try
        {
            while (true)
            {
                // An animation between two scenes also looks free for a moment.
                var held = false;
                yield return Step.WaitUpTo(1f, () => held |= !IsFree);
                if (!held && IsFree)
                    break;
                if (Time.realtimeSinceStartup > end)
                    throw new CommandFailed($"not free after {Longest:0} s, last: {said}, view {LocalPlayer.CurrentView}, busy {LocalPlayer.IsInMidAction}");
                var what = Help(tries++);
                if (what != said)
                    ConsoleLog.Info($"free: {what}");
                said = what;
                yield return Step.WaitUpTo(Again, () => IsFree);
            }
        }
        finally
        {
            _cuts = false;
        }

        ConsoleLog.Info(said == "" ? "was free" : "is free again");
    }

    private static string Help(int tries)
    {
        _cuts = false;
        if (Virginia.IsDown(LocalPlayer.Entity))
        {
            var timer = LocalPlayer.Stats._mpRespawnTimerGui;
            if (timer == null || !timer.isActiveAndEnabled)
                return "lies on the ground";
            timer.DoRespawn();
            return "gives up on the ground";
        }

        if (Rope() is { } rope)
        {
            _cuts = true;
            World.LookAt(rope.transform.position);
            return "tied up, cuts the rope";
        }

        if (Intro.Playing() is { } scene)
        {
            Intro.Try(scene, tries);
            return $"cutscene {scene.name}";
        }

        switch (LocalPlayer.CurrentView)
        {
            case PlayerInventory.PlayerViews.Inventory:
                Bag.Close(true);
                return "closes the inventory";
            // The building book has the food bag's view. This is how the game itself puts it away.
            case PlayerInventory.PlayerViews.GrabBag when UnityEngine.Object.FindObjectOfType<BlueprintBookController>() != null:
                Bag.StashLeftHandItem(false, false);
                Bag.StashRightHandItem(false, false, true);
                return "puts the building book away";
            case PlayerInventory.PlayerViews.GrabBag:
                if (UnityEngine.Object.FindObjectOfType<GrabBagController>() is { } food && food != null)
                {
                    food.PutAway();
                    return "closes the food bag";
                }

                return "waits for the food bag to close";
            case PlayerInventory.PlayerViews.Hidden when Bag.LeftHandItem != null || Bag.RightHandItem != null:
                Bag.CloseBook(new UnityEngine.InputSystem.InputAction.CallbackContext());
                return "closes the book";
            case PlayerInventory.PlayerViews.World when tries is >= StashAfter and < ForceAfter:
                Bag.StashHeldItems(false, false);
                return "busy for long: puts away what is in the hands";
            case PlayerInventory.PlayerViews.World when tries >= ForceAfter && LocalPlayer.IsInMidAction:
                // So that the rest of the round can go on. What kept the player busy is still to be found: see "hands" in core.log.
                LocalPlayer.FpCharacter.SetIsInMidAction(false);
                return "STILL BUSY WITHOUT A REASON: set free by force";
            default:
                return $"waits, view {LocalPlayer.CurrentView}, busy {LocalPlayer.IsInMidAction}";
        }
    }

    /// <summary>The place to cut at, once the scene offers it.</summary>
    private static CutsceneTrigger Rope()
    {
        foreach (var scene in UnityEngine.Object.FindObjectsOfType<PlayerDeathCutsceneBase>())
        {
            if (scene != null && !scene._isCoopPlayerProxy && scene._breakoutPrompt != null && scene._breakoutPrompt.activeInHierarchy)
                return scene._breakoutPrompt.GetComponentInChildren<CutsceneTrigger>(true);
        }

        return null;
    }

    /// <summary>The mouse would turn the head back: what is offered when the player looks at the rope is offered now.</summary>
    [HarmonyPatch(typeof(CutsceneTrigger), nameof(CutsceneTrigger.LateUpdate))]
    internal static class LookPatch
    {
        private static void Postfix(CutsceneTrigger __instance)
        {
            if (_cuts && __instance._myPickUp != null)
                __instance._myPickUp.SetActive(true);
        }
    }

    /// <summary>The two places that ask for the button of the rope: what hangs at the rope, and the scene itself.</summary>
    [HarmonyPatch]
    internal static class AskPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CutsceneTrigger), nameof(CutsceneTrigger.LateUpdate));
            yield return AccessTools.Method(typeof(PlayerDeathCutsceneBase._DoLocalPlayerOutroPhase_d__84), nameof(PlayerDeathCutsceneBase._DoLocalPlayerOutroPhase_d__84.MoveNext));
        }

        private static void Prefix() => _asking++;
        private static void Finalizer() => _asking--;
    }

    [HarmonyPatch]
    internal static class PressPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
            AccessTools.GetDeclaredMethods(typeof(Sons.Input.InputSystem)).Where(m => m.Name == "GetNewInputAction" && m.ReturnType == typeof(bool));

        private static void Postfix(ref bool __result) => __result |= _cuts && _asking > 0;
    }
}
