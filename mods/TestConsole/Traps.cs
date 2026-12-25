using Bolt;
using Sons.Ai.Vail;
using Sons.Crafting.Structures;
using Sons.Environment;
using Sons.Gameplay;
using Sons.Gameplay.Traps;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Puts up traps, sets them off, resets them as by hand and sleeps, to test that the core resets them after a night.</summary>
internal static class Traps
{
    private const float Around = 60f;
    private const float RoomBetween = 9f;
    private const double RealSleep = 1;

    /// <summary>What to type, and the game's name for it.</summary>
    private static readonly Dictionary<string, string> Kinds = new()
    {
        ["animal"] = nameof(SmallAnimalCatcherTrap), ["spring"] = nameof(SpringTrap), ["mace"] = nameof(MaceTrap), ["spin"] = nameof(SpinTrap),
        ["grind"] = nameof(GrindTrap), ["bone"] = nameof(BoneMakerTrap), ["swatter"] = nameof(FlySwatterTrap), ["uber"] = nameof(UberTrap),
        ["spear"] = nameof(SpearThrowerTrap), ["radio"] = nameof(RadioTrap),
    };

    public static IEnumerable<Step> Run(string[] words)
    {
        World.RequireWorld();
        var kind = words.Length > 1 ? words[1] : "";
        return words.FirstOrDefault() switch
        {
            "place" => Place(kind),
            "trigger" => Trigger(kind),
            "hand" => ByHand(kind),
            "lure" => Lure(kind),
            "stand" => World.GoTo(Bottom(Nearest(kind))),
            "catch" => Catch(),
            "take" => Take(),
            "holds" => Holds(),
            "set" => Expect(kind, false, Seconds(words)),
            "sprung" => Expect(kind, true, Seconds(words)),
            "away" => Away(),
            "list" => List(),
            _ => throw new CommandFailed($"trap place, trigger, hand, lure, stand, set or sprung and one of {string.Join(", ", Kinds.Keys)}; trap catch, take, holds, away, list; set and sprung also with \"all\" and seconds to wait"),
        };
    }

    /// <summary>As when everybody in the game has lain down: the night passes, with the game's own checks for enemies.</summary>
    public static IEnumerable<Step> Sleep()
    {
        World.RequireHost();
        var before = Clock();
        if (BoltNetwork.isRunning)
            global::Sleep.Create(GlobalTargets.Everyone).Send();
        else
            SleepingManager.DoSleep();
        yield return Step.WaitUpTo(45f, () => Clock() - before >= RealSleep);
        yield return Step.Wait(2f);
        yield return Step.WaitUpTo(45f, () => LocalPlayer.IsInWorld && Intro.Playing() == null);
        var passed = Clock() - before;
        if (passed < RealSleep)
            throw new CommandFailed(FormattableString.Invariant($"the clock went on by {passed:0.0} h only: no sleep, or enemies broke it off (see the game's log, \"Sleeping\")"));
        if (!LocalPlayer.IsInWorld)
            throw new CommandFailed($"the player did not wake up, cutscene {Intro.Playing()?.name ?? "none"}");
        ConsoleLog.Info(FormattableString.Invariant($"slept, the clock went on by {passed:0.0} h"));
    }

    private static IEnumerable<Step> Place(string kind)
    {
        World.RequireHost();
        var wanted = GameName(kind);
        if (!StructureCraftingSystem.TryGetInstance(out var system))
            throw new CommandFailed("the game's building system was not found");
        StructureRecipe chosen = null;
        foreach (var recipe in system._recipeDatabase.Recipes)
        {
            var built = recipe == null ? null : recipe.CompletedStructurePrefab;
            var trap = built == null ? null : built.GetComponentInChildren<BaseTrapController>(true);
            if (trap != null && NameOf(trap) == wanted && chosen == null)
                chosen = recipe;
        }

        if (chosen == null)
            throw new CommandFailed($"no blueprint builds a {wanted}");
        var before = Near().Select(t => t.GetInstanceID()).ToHashSet();
        system.PlaceStructureNode(chosen, FreePlace(), Quaternion.identity, false, default, true, false, null);
        BaseTrapController New() => Near().FirstOrDefault(t => !before.Contains(t.GetInstanceID()) && NameOf(t) == wanted);
        yield return Step.Until($"{chosen.name} to stand", 15f, () => New() != null);
        yield return Step.Wait(2f);
        var made = New() ?? throw new CommandFailed($"{chosen.name} is gone again");
        ConsoleLog.Info($"{chosen.name}: {Describe(made)}");
        if (made.IsTriggered)
            throw new CommandFailed("it is sprung from the start");
    }

    private static Vector3 FreePlace()
    {
        var others = Near();
        for (var tries = 0; tries < 30; tries++)
        {
            if (Enemies.DryPlace(Me, new Vector2(8f, 25f)) is { } place && others.All(t => Vector3.Distance(t.transform.position, place) > RoomBetween))
                return place;
        }

        throw new CommandFailed("no free dry ground around this player");
    }

    /// <summary>Goes off as if somebody stepped in, but nobody is there.</summary>
    private static IEnumerable<Step> Trigger(string kind)
    {
        World.RequireHost();
        foreach (var trap in Chosen(kind))
        {
            if (trap.IsTriggered)
                throw new CommandFailed($"already sprung: {Describe(trap)}");
            trap.TriggerTrap();
            yield return Step.Until($"{NameOf(trap)} to go off", 5f, () => trap == null || trap.IsTriggered);
            if (trap == null)
                throw new CommandFailed("it is gone");
        }
    }

    /// <summary>The same function as the button at the trap. On the guest too: the game tells the host.</summary>
    private static IEnumerable<Step> ByHand(string kind)
    {
        foreach (var trap in Chosen(kind))
        {
            if (!trap.IsTriggered)
                throw new CommandFailed($"not sprung: {Describe(trap)}");
            if (trap._trapReset == null)
                throw new CommandFailed($"{NameOf(trap)} cannot be reset by hand");
            trap.ResetTrap();
            // Looked at once: with somebody in it, it may go off again right away.
            if (trap.IsTriggered)
                yield return Step.Until($"{NameOf(trap)} to be set", 5f, () => trap == null || !trap.IsTriggered);
        }
    }

    /// <summary>A real cannibal in the trap, so that it goes off by itself.</summary>
    private static IEnumerable<Step> Lure(string kind)
    {
        World.RequireHost();
        var trap = Nearest(kind);
        if (trap.IsTriggered)
            throw new CommandFailed($"already sprung: {Describe(trap)}");
        var victim = VailActorManager.GetActiveActors().Where(a => a != null && a.ClassId == VailActorClassId.Cannibal && !a.IsDead())
            .OrderBy(a => Vector3.Distance(a.transform.position, Me)).FirstOrDefault() ?? throw new CommandFailed("no cannibal near, spawn one first");
        victim.SetPositionAndRotation(Bottom(trap), victim.transform.rotation, true);
        yield return Step.Until($"{NameOf(trap)} to go off under {victim.TypeId}", 15f, () => trap.IsTriggered);
        yield return Step.Wait(3f);
        ConsoleLog.Info($"{Describe(trap)}, {(victim == null ? "his body is gone" : victim.IsDead() ? "he is dead" : "he lives")}");
    }

    private static SmallAnimalCatcherTrap Catcher() => Nearest("animal").Cast<SmallAnimalCatcherTrap>();

    /// <summary>An animal is caught, without waiting for one.</summary>
    private static IEnumerable<Step> Catch()
    {
        World.RequireHost();
        foreach (var step in Trigger("animal"))
            yield return step;
        var trap = Catcher();
        TrappedAnimalProfile animal = null;
        for (ushort id = 0; id < 50 && animal == null; id++)
        {
            var profile = TrappedAnimalProfileDatabase.GetProfile(id);
            if (profile != null && profile.TrappedPrefab != null)
                animal = profile;
        }

        trap.SetCapturedAnimal(animal ?? throw new CommandFailed("the game's list of animals for traps is empty"));
        yield return Step.Until("the animal in the trap", 5f, trap.HasCapturedAnimal);
        ConsoleLog.Info($"caught {animal.name}");
    }

    /// <summary>The player takes the animal, as with the button at the trap.</summary>
    private static IEnumerable<Step> Take()
    {
        var trap = Catcher();
        if (!trap.HasCapturedAnimal())
            throw new CommandFailed("no animal in the trap");
        trap.GrabCaptured();
        yield return Step.Until("the animal to be taken", 5f, () => !trap.HasCapturedAnimal());
    }

    private static IEnumerable<Step> Holds()
    {
        yield return Step.Until("an animal in the trap", 10f, () => Catcher().HasCapturedAnimal());
    }

    private static IEnumerable<Step> Expect(string kind, bool sprung, float seconds)
    {
        yield return Step.WaitUpTo(seconds, () => Chosen(kind).All(t => t.IsTriggered == sprung));
        var wrong = Chosen(kind).Where(t => t.IsTriggered != sprung).ToList();
        if (wrong.Count > 0)
            throw new CommandFailed(string.Join(", ", wrong.Select(Describe)));
        ConsoleLog.Info($"{Chosen(kind).Count} {(sprung ? "sprung" : "set")}");
    }

    private static float Seconds(string[] words) => words.Length > 2 && World.TryNumber(words[2], out var seconds) && seconds is > 0 and <= 600 ? seconds : 15f;

    /// <summary>More than 25 m from every trap, but still close enough to look at them from here.</summary>
    private static IEnumerable<Step> Away()
    {
        var traps = Near();
        for (var tries = 0; tries < 30; tries++)
        {
            if (Enemies.DryPlace(Me, new Vector2(30f, 55f)) is { } place && traps.All(t => Vector3.Distance(t.transform.position, place) is > 25f and < Around))
                return World.GoTo(place + Vector3.up * 0.5f);
        }

        throw new CommandFailed("no dry ground away from the traps");
    }

    private static IEnumerable<Step> List()
    {
        ConsoleLog.Info(string.Join(", ", Near().Select(Describe)));
        yield break;
    }

    private static string Describe(BaseTrapController trap) =>
        $"{NameOf(trap)} {(trap.IsTriggered ? "sprung" : "set")} at {World.Format(trap.transform.position)}, {Vector3.Distance(trap.transform.position, Me):0} m{(trap._trapReset == null ? ", no reset by hand" : "")}";

    private static List<BaseTrapController> Chosen(string kind)
    {
        if (kind != "all")
            return new List<BaseTrapController> { Nearest(kind) };
        var near = Near();
        return near.Count > 0 ? near : throw new CommandFailed($"no trap within {Around:0} m");
    }

    private static BaseTrapController Nearest(string kind) =>
        GameName(kind) is var name && Near().FirstOrDefault(t => NameOf(t) == name) is { } trap ? trap : throw new CommandFailed($"no {name} within {Around:0} m");

    private static string GameName(string kind) =>
        Kinds.TryGetValue(kind, out var name) ? name : throw new CommandFailed($"one of {string.Join(", ", Kinds.Keys)}");

    private static string NameOf(BaseTrapController trap) => trap.GetIl2CppType().Name;

    private static List<BaseTrapController> Near()
    {
        var near = new List<BaseTrapController>();
        foreach (var trap in TrapSaveManager._trapStructures)
        {
            if (trap != null && Vector3.Distance(trap.transform.position, Me) < Around)
                near.Add(trap);
        }

        return near.OrderBy(t => Vector3.Distance(t.transform.position, Me)).ToList();
    }

    /// <summary>The ground in the part of a trap that sets it off.</summary>
    private static Vector3 Bottom(BaseTrapController trap)
    {
        var area = trap._onTriggerTrapProxy == null ? null : trap._onTriggerTrapProxy.GetComponent<Collider>();
        if (area == null)
            throw new CommandFailed($"{NameOf(trap)} has no place that sets it off");
        var bounds = area.bounds;
        return new Vector3(bounds.center.x, Mathf.Max(bounds.min.y, trap.transform.position.y) + 0.3f, bounds.center.z);
    }

    private static Vector3 Me => LocalPlayer.Transform.position;

    private static double Clock()
    {
        var time = TimeOfDayHolder.GetTimeOfDay();
        return time.Days * 24d + time.Hours + time.Minutes / 60d;
    }
}
