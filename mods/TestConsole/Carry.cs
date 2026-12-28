using Sons.Crafting.Structures;
using Sons.Gameplay;
using Sons.Inventory;
using TheForest.Items.Special;
using TheForest.Player.Actions;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExpandedTestConsole;

/// <summary>Picks up, drops, builds with and stores logs by the functions behind the game's buttons, and counts that none is lost or doubled.</summary>
internal static class Carry
{
    private const int LogId = 78;
    private const float Around = 60f;
    private const float OneLog = 10f;

    private static int _remembered;

    public static IEnumerable<Step> Run(string[] words)
    {
        World.RequireWorld();
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : 1;
        return words.FirstOrDefault() switch
        {
            "give" => Give(number),
            "pick" => Pick(number),
            "refuse" => Refuse(),
            "drop" => Drop(number),
            "dropall" => LoseAll("dropped", () => Carrier().DropAll()),
            "knock" => LoseAll("fallen down", () => LocalPlayer.AnimControl.StartKnockdown(PlayerAnimatorControl.KnockdownType.HitKnockdown)),
            "swim" => LoseAll("swimming", () => Carrier().IEnterSwimmingReceiver_OnEnterSwimming()),
            "remember" => Remember(),
            "same" => Same(),
            "plan" => Plan(),
            "build" => Build(number),
            "holder" => Holder(),
            "store" => Store(number),
            "take" => Take(number),
            _ => throw new CommandFailed("logs give 4, pick 4, refuse, drop 1, dropall, knock, swim, remember, same, plan, build 4, holder, store 4, take 4"),
        };
    }

    private static HeldOnlyItemController Carrier() =>
        LocalPlayer.Inventory.HeldOnlyItemController?.TryCast<HeldOnlyItemController>() ?? throw new CommandFailed("what the player carries was not found");

    private static int Carried()
    {
        var carrier = Carrier();
        return carrier._heldItemId == LogId ? carrier._heldCount : 0;
    }

    private static List<PickUp> Lying()
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<PickUp>()
            .Where(p => p != null && p._itemId == LogId && !p._isCollected && !p.IsPendingDestroyThroughBolt() && !p.IsBeingDestroyed() && Vector3.Distance(p.transform.position, me) < Around)
            .OrderBy(p => Vector3.Distance(p.transform.position, me)).ToList();
    }

    /// <summary>Looking for the logs on the ground takes long, so not every frame.</summary>
    private static Func<bool> NowAndThen(Func<bool> check)
    {
        var next = 0f;
        return () =>
        {
            if (Time.realtimeSinceStartup < next)
                return false;
            next = Time.realtimeSinceStartup + 0.5f;
            return check();
        };
    }

    private static Step Free() => Step.Until("the player's hands to be free", OneLog, () => !LocalPlayer.IsInMidAction);

    private static string Count() => $"carries {Carried()}, {Lying().Count} lie within {Around:0} m";

    private static IEnumerable<Step> Give(int count)
    {
        for (var i = 0; i < count; i++)
        {
            yield return Free();
            var before = Carried();
            LocalPlayer.Inventory.AddItem(LogId, 1, true, false, null);
            yield return Step.Until($"log {before + 1} on the shoulder, there are {before}", OneLog, () => Carried() == before + 1);
        }

        yield return Free();
        ConsoleLog.Info(Count());
    }

    /// <summary>What the pick up button does with the nearest log.</summary>
    private static IEnumerable<Step> Pick(int count)
    {
        for (var i = 0; i < count; i++)
        {
            yield return Free();
            var (before, lying) = (Carried(), Lying());
            if (lying.Count == 0)
                throw new CommandFailed("no log on the ground near");
            lying[0].Collect();
            yield return Step.Until($"log {before + 1} on the shoulder, there are {before}", OneLog, () => Carried() == before + 1);
            yield return Step.Until($"{lying.Count - 1} logs on the ground", OneLog, NowAndThen(() => Lying().Count == lying.Count - 1));
        }

        yield return Free();
        ConsoleLog.Info(Count());
    }

    /// <summary>With full arms a log stays where it is.</summary>
    private static IEnumerable<Step> Refuse()
    {
        yield return Free();
        var (before, lying) = (Carried(), Lying());
        if (lying.Count == 0)
            throw new CommandFailed("no log on the ground near");
        lying[0].Collect();
        yield return Step.Wait(4f);
        if (Carried() != before || Lying().Count != lying.Count)
            throw new CommandFailed($"carried {before} and {lying.Count} on the ground before, now {Count()}");
        ConsoleLog.Info($"the log stays on the ground, {Count()}");
    }

    private static IEnumerable<Step> Drop(int count)
    {
        for (var i = 0; i < count; i++)
        {
            yield return Free();
            var (before, lying) = (Carried(), Lying().Count);
            if (before == 0)
                throw new CommandFailed("the player carries no log");
            Carrier().PutDown(false, true, true, null, -1, 0f);
            yield return Step.Until($"{before - 1} logs on the shoulder", OneLog, () => Carried() == before - 1);
            yield return Step.Until($"{lying + 1} logs on the ground", OneLog, NowAndThen(() => Lying().Count == lying + 1));
        }

        ConsoleLog.Info(Count());
    }

    private static IEnumerable<Step> LoseAll(string how, Action action)
    {
        yield return Free();
        var (before, lying) = (Carried(), Lying().Count);
        if (before == 0)
            throw new CommandFailed("the player carries no log");
        action();
        yield return Step.Until($"empty hands after {how}", OneLog, () => Carried() == 0);
        yield return Step.WaitUpTo(OneLog, NowAndThen(() => Lying().Count == lying + before));
        var now = Lying().Count - lying;
        if (now != before)
            throw new CommandFailed($"{how}: {before} were carried, {now} more lie on the ground");
        yield return Step.Wait(3f);
        ConsoleLog.Info($"{how}: all {before} lie on the ground, {Count()}");
    }

    private static int OnPartner()
    {
        try
        {
            var state = World.Partner().GetComponentInParent<BoltEntity>().GetState<IPlayerState>();
            return state.HeldOnlyItemId == LogId ? state.HeldOnlyItemCount : 0;
        }
        catch (CommandFailed)
        {
            return 0; // Alone.
        }
    }

    private static int Built() => Nodes().Sum(n => n.CountAddedIngredients());

    private static int Stored() => Holders().Sum(h => h.GetCurrentCount());

    private static int Total() => Carried() + OnPartner() + Lying().Count + Stored();

    private static string Totals() => $"{Total()} logs: {Carried()} here, {OnPartner()} on the partner, {Lying().Count} on the ground, {Stored()} in holders; {Built()} pieces in blueprints";

    private static IEnumerable<Step> Remember()
    {
        yield return Free();
        _remembered = Total();
        ConsoleLog.Info(Totals());
    }

    private static IEnumerable<Step> Same()
    {
        yield return Free();
        yield return Step.WaitUpTo(OneLog, NowAndThen(() => Total() == _remembered));
        if (Total() != _remembered)
            throw new CommandFailed($"{_remembered} before, now {Totals()}");
        ConsoleLog.Info(Totals());
    }

    // ---- building and storing ----

    private static List<StructureCraftingNode> Nodes() => Near<StructureCraftingNode>(n => n.transform);

    private static List<InWorldLayoutItemGroup> Holders() => Near<InWorldLayoutItemGroup>(g => g.transform).Where(g => g.ItemId == LogId && g._storage != null).ToList();

    private static List<T> Near<T>(Func<T, Transform> place) where T : MonoBehaviour
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<T>().Where(t => t != null && Vector3.Distance(place(t).position, me) < Around)
            .OrderBy(t => Vector3.Distance(place(t).position, me)).ToList();
    }

    private static List<StructureRecipe> Recipes(StructureCraftingSystem system)
    {
        var recipes = new List<StructureRecipe>();
        foreach (var recipe in system._recipeDatabase.Recipes)
        {
            if (recipe != null && !recipe.IsTreeStructure && !recipe.UseFreeFormStructure)
                recipes.Add(recipe);
        }

        return recipes;
    }

    private static StructureCraftingSystem Crafting()
    {
        World.RequireHost();
        return StructureCraftingSystem.TryGetInstance(out var system) ? system : throw new CommandFailed("the game's building system was not found");
    }

    private static Vector3 Ground() => Enemies.DryPlace(LocalPlayer.Transform.position, new Vector2(6f, 15f)) ?? throw new CommandFailed("no dry ground around this player");

    /// <summary>A blueprint that wants logs, nothing built yet.</summary>
    private static IEnumerable<Step> Plan()
    {
        var system = Crafting();
        var chosen = Recipes(system).Where(r => r.RequiredCount(LogId) >= 6).OrderBy(r => r.Ingredients.Count).ThenBy(r => r.RequiredCount(LogId)).FirstOrDefault()
                     ?? throw new CommandFailed("no blueprint that wants 6 logs");
        var before = Nodes().Count;
        system.PlaceStructureNode(chosen, Ground(), Quaternion.identity, false, default, false, false, null);
        yield return Step.Until($"the blueprint {chosen.name}", 15f, NowAndThen(() => Nodes().Count > before));
        ConsoleLog.Info($"blueprint {chosen.name}, wants {chosen.RequiredCount(LogId)} logs");
    }

    /// <summary>The build key while looking at the blueprint. The game plays an animation for each log and only then builds it in.</summary>
    private static IEnumerable<Step> Build(int count)
    {
        var (action, system) = (UnityEngine.Object.FindObjectOfType<PlayerStructureCraftingAction>() ?? throw new CommandFailed("the game's building action was not found"), Crafting());
        for (var i = 0; i < count; i++)
        {
            yield return Free();
            var node = Nodes().FirstOrDefault(n => n.TryGetRemainingAmountOfItem(LogId, out var left) && left > 0) ?? throw new CommandFailed("no blueprint near wants a log");
            var (before, added) = (Carried(), node.CountAddedIngredients());
            if (before == 0)
                throw new CommandFailed("the player carries no log");
            system.SetActiveStructureNode(node);
            action.OnAddIngredientToStructureAction(new InputAction.CallbackContext());
            yield return Step.Until($"{before - 1} logs on the shoulder", OneLog, () => Carried() == before - 1);
            yield return Step.Until($"{added + 1} pieces in the blueprint", OneLog, () => node == null || node.CountAddedIngredients() == added + 1);
            yield return Step.Wait(1f);
        }

        system.SetActiveStructureNode(null);

        ConsoleLog.Info(Totals());
    }

    private static IEnumerable<Step> Holder()
    {
        var system = Crafting();
        var recipes = Recipes(system);
        var chosen = recipes.FirstOrDefault(r => r.CompletedStructurePrefab != null && r.CompletedStructurePrefab.GetComponentsInChildren<InWorldLayoutItemGroup>(true).Any(g => g.ItemId == LogId && !g._blockAddItemInteraction))
                     ?? throw new CommandFailed($"no blueprint that holds logs among {string.Join(", ", recipes.Select(r => r.name))}");
        var before = Holders().Count;
        system.PlaceStructureNode(chosen, Ground(), Quaternion.identity, false, default, true, false, null);
        yield return Step.Until($"the holder {chosen.name}", 20f, NowAndThen(() => Holders().Count > before));
        yield return Step.Wait(2f);
        ConsoleLog.Info($"holder {chosen.name}, {Holders()[0].GetCurrentCount()} of {Holders()[0].MaxAmount} logs in it");
    }

    private static InWorldLayoutItemGroup Nearest() => Holders().FirstOrDefault() ?? throw new CommandFailed("no holder for logs near");

    private static IEnumerable<Step> Store(int count) => Move(count, -1, holder => holder.AddItem(new InputAction.CallbackContext()));

    private static IEnumerable<Step> Take(int count) => Move(count, 1, holder => holder.RemoveItem(new InputAction.CallbackContext()));

    private static IEnumerable<Step> Move(int count, int onShoulder, Action<InWorldLayoutItemGroup> press)
    {
        for (var i = 0; i < count; i++)
        {
            yield return Free();
            var holder = Nearest();
            var (before, stored) = (Carried(), holder.GetCurrentCount());
            press(holder);
            yield return Step.Until($"{before + onShoulder} logs on the shoulder, there were {before}", OneLog, () => Carried() == before + onShoulder);
            yield return Step.Until($"{stored - onShoulder} logs in the holder, there were {stored}", OneLog, () => holder.GetCurrentCount() == stored - onShoulder);
            yield return Step.Wait(1f);
        }

        yield return Free();
        ConsoleLog.Info(Totals());
    }
}
