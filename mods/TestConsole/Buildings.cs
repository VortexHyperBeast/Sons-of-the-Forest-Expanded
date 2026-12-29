using ExpandedCore;
using Construction;
using Sons.Crafting.Structures;
using Sons.Environment;
using Sons.Physics;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Puts up buildings, damages them and compares their shape, to test the repairs of the core.</summary>
internal static class Buildings
{
    private const float Around = 40f;
    private const float Bent = 0.02f; // Metres, or the same share of a quarter turn.
    private const float Straight = 0.05f;
    private const float WantedDamage = 0.4f;
    private const int MostHits = 25;
    private const string TargetName = "ExpandedTarget";

    private static Vector3 _middle;

    private sealed record Shape(string Name, List<(Vector3 Place, Quaternion Turn)> Elements);

    private static readonly Dictionary<(int, uint), Shape> Remembered = new();

    /// <summary>"base": the first blueprint of a house made of real logs. "fire": what must be left alone. Else the name of a blueprint.</summary>
    public static IEnumerable<Step> Build(string what)
    {
        World.RequireHost();
        var place = Enemies.DryPlace(LocalPlayer.Transform.position, new Vector2(8f, 20f)) ?? throw new CommandFailed("no dry ground around this player");
        var before = Near().Count;
        if (what == "fire")
        {
            var builder = UnityEngine.Object.FindObjectOfType<ConstructionVailActions>() ?? throw new CommandFailed("the game's builder for characters was not found");
            builder.Sons_Ai_Vail_IConstructionVailActions_BuildFire(place, Quaternion.identity);
        }
        else
        {
            var system = StructureCraftingSystem.TryGetInstance(out var crafting) ? crafting : throw new CommandFailed("the game's building system was not found");
            var recipes = new List<StructureRecipe>();
            foreach (var recipe in system._recipeDatabase.Recipes)
            {
                if (recipe != null)
                    recipes.Add(recipe);
            }

            var houses = recipes.Where(r => r.UseFreeFormStructure && !r.IsTreeStructure && r.Category == StructureRecipe.CategoryType.Shelters).ToList();
            ConsoleLog.Info($"houses of logs: {string.Join(", ", houses.Select(r => r.name))}");
            var chosen = what == "base" ? houses.FirstOrDefault() ?? throw new CommandFailed("no blueprint of a house of logs") : Names.Find(what, recipes, r => r.name, "blueprint");
            system.PlaceStructureNode(chosen, place, Quaternion.identity, false, default, true, false, null);
            ConsoleLog.Info($"builds {chosen.name}");
        }

        yield return Step.WaitUpTo(15f, () => Near().Count > before);
        yield return Step.Wait(5f); // It is put up piece by piece.
        var now = Near();
        if (now.Count <= before)
            throw new CommandFailed("nothing was built");
        ConsoleLog.Info($"{now.Count - before} new piece(s) at {World.Format(place)}: {string.Join(", ", now.GroupBy(Kind).Select(g => $"{g.Count()} {g.Key}"))}");
    }

    public static IEnumerable<Step> Run(string[] words)
    {
        World.RequireWorld();
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : 1;
        return words.FirstOrDefault() switch
        {
            "remember" => Remember(),
            "bent" => Compare(true, number),
            "straight" => Compare(false, number),
            "hit" => words.Skip(1).FirstOrDefault() == "all" ? Hit(int.MaxValue) : Hit(number),
            "hurt" => Hurt(number),
            "away" => Away(number),
            "seen" => Seen(words.Length > 1 ? words[1] : null),
            _ => throw new CommandFailed("base remember, base hit 3, base hurt 10, base bent, base straight, base away 200, base seen (and a name for a picture)"),
        };
    }

    /// <summary>The clock goes on, as when the players sleep.</summary>
    public static IEnumerable<Step> Hours(int hours)
    {
        World.RequireHost();
        var before = Clock();
        TimeOfDayHolder.SetDirectDayAndTime(TimeOfDayHolder.GetTimeOfDay().AddHours(hours), true, 0f, null, true);
        yield return Step.Wait(1f);
        var passed = Clock() - before;
        if (Math.Abs(passed - hours) > 0.3)
            throw new CommandFailed($"the clock went on by {passed:0.00} h, not {hours}");
        ConsoleLog.Info($"the clock went on by {passed:0.00} h");
    }

    private static StructureDestructionManager Damage() =>
        StructureDestructionManager.TryGetInstance(out var damage) ? damage : throw new CommandFailed("the game's damage to buildings was not found");

    private static double Clock()
    {
        var time = TimeOfDayHolder.GetTimeOfDay();
        return time.Days * 24d + time.Hours + time.Minutes / 60d;
    }

    private static string Kind(Structure structure) => structure.GetIl2CppType().Name;

    private static List<Structure> Near()
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<Structure>()
            .Where(s => s != null && s.InstanceID != 0 && Vector3.Distance(s.transform.position, me) < Around)
            .OrderBy(s => Vector3.Distance(s.transform.position, me)).ToList();
    }

    private static Shape ShapeOf(Structure structure)
    {
        var elements = new List<(Vector3, Quaternion)>();
        var root = structure.ElementRoot;
        for (var i = 0; i < root.childCount; i++)
        {
            var element = root.GetChild(i);
            elements.Add((element.position, element.rotation));
        }

        return new Shape($"{Kind(structure)} {structure.InstanceID}", elements);
    }

    private static IEnumerable<Step> Remember()
    {
        Remembered.Clear();
        foreach (var structure in Near())
            Remembered[(structure.TypeID, structure.InstanceID)] = ShapeOf(structure);
        if (Remembered.Count == 0)
            throw new CommandFailed("no building near");
        _middle = Near().Aggregate(Vector3.zero, (sum, piece) => sum + piece.transform.position) / Remembered.Count;
        ConsoleLog.Info($"the shape of {Remembered.Count} piece(s)");
        yield break;
    }

    /// <summary>So many metres away from the remembered building, if possible where no hill is in between.</summary>
    private static IEnumerable<Step> Away(int metres)
    {
        if (Remembered.Count == 0)
            throw new CommandFailed("base remember first");
        var places = Enumerable.Range(0, 24).Select(i => OnGround(_middle + Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * metres)).ToList();
        var hidden = places.Select(Hidden).ToList();
        // Some places cannot be reached, probably the open sea or the edge of the map: land first, then the next one.
        var sea = WaterUtilities.GetSeaLevel() + 1.5f;
        var order = Enumerable.Range(0, places.Count).OrderBy(i => places[i].y <= sea).ThenBy(i => hidden[i]).Take(6).ToList();
        foreach (var i in order)
        {
            World.Jump(places[i]);
            yield return Step.Wait(2f);
            var off = LocalPlayer.Transform.position - places[i];
            off.y = 0f;
            if (off.magnitude <= 10f)
            {
                ConsoleLog.Info(hidden[i] <= 0f ? "free view of the building" : $"a hill is in between, at least {hidden[i]:0} m too high");
                yield break;
            }

            ConsoleLog.Info($"not reached: {World.Format(places[i])}, {(places[i].y <= sea ? "sea" : "land")}, the player is {off.magnitude:0} m away from it");
        }

        throw new CommandFailed($"none of {order.Count} places {metres} m away could be reached");
    }

    private static Vector3 OnGround(Vector3 place)
    {
        place.y = Math.Max(Endnight.Environment.TerrainUtilities.GetTerrainHeight(place), WaterUtilities.GetSeaLevel()) + 1f;
        return place;
    }

    /// <summary>How far the ground rises over the line from the eyes to the building.</summary>
    private static float Hidden(Vector3 from)
    {
        var (eyes, target) = (from + Vector3.up, _middle + Vector3.up * 2f);
        var most = 0f;
        for (var i = 1; i < 60; i++)
        {
            var point = Vector3.Lerp(eyes, target, i / 60f);
            most = Math.Max(most, Endnight.Environment.TerrainUtilities.GetTerrainHeight(point) - point.y);
        }

        return most;
    }

    /// <summary>Looks at the building for a few seconds and asks the core meanwhile what the camera draws. With a name it takes a picture too.</summary>
    private static IEnumerable<Step> Seen(string picture)
    {
        if (Remembered.Count == 0)
            throw new CommandFailed("base remember first");
        var until = Time.realtimeSinceStartup + 6f;
        yield return Step.WaitUpTo(8f, () =>
        {
            World.LookAt(_middle + Vector3.up * 2f);
            return Time.realtimeSinceStartup > until;
        });
        var answer = CoreCommands.Ask("view seen");
        if (answer.StartsWith("FAIL"))
            throw new CommandFailed(answer);
        ConsoleLog.Info(answer);
        if (picture == null)
            yield break;
        foreach (var step in Goggles.Picture(picture))
            yield return step;
    }

    /// <summary>How far something moved or turned; a piece with other parts than before counts as 1.</summary>
    private static List<(string Name, float Off)> Differences()
    {
        var found = new List<(string, float)>();
        foreach (var structure in Near())
        {
            if (!Remembered.TryGetValue((structure.TypeID, structure.InstanceID), out var old))
                continue;
            var now = ShapeOf(structure);
            found.Add((old.Name, now.Elements.Count != old.Elements.Count ? 1f : now.Elements.Count == 0 ? 0f : now.Elements
                .Zip(old.Elements, (a, b) => Math.Max(Vector3.Distance(a.Place, b.Place), Quaternion.Angle(a.Turn, b.Turn) / 90f)).Max()));
        }

        return found;
    }

    /// <summary>What the game's own repair of a floor does to planks that were pushed far.</summary>
    private static int Doubled()
    {
        var doubled = 0;
        foreach (var structure in Near().Where(s => Kind(s) == "FloorStructure"))
        {
            var planks = ShapeOf(structure).Elements;
            doubled += planks.Where((p, i) => planks.Take(i).Any(q => Vector3.Distance(p.Place, q.Place) < Straight)).Count();
        }

        return doubled;
    }

    private static IEnumerable<Step> Compare(bool bent, int least)
    {
        if (Remembered.Count == 0)
            throw new CommandFailed("base remember first");
        bool Good()
        {
            var all = Differences();
            return bent ? all.Count(d => d.Off > Bent) >= least : all.Count == Remembered.Count && all.All(d => d.Off < Straight);
        }

        yield return Step.WaitUpTo(30f, Good);
        var differences = Differences();
        var text = $"{differences.Count} of {Remembered.Count} piece(s) still there, {differences.Count(d => d.Off > Bent)} crooked, " +
                   $"worst: {string.Join(", ", differences.OrderByDescending(d => d.Off).Take(4).Select(d => FormattableString.Invariant($"{d.Name} {d.Off:0.000}")))}; planks on the place of another one: {Doubled()}";
        if (!Good())
            throw new CommandFailed(text);
        ConsoleLog.Info(text);
    }

    /// <summary>Real damage by the game's own test command, until the pieces are clearly damaged.</summary>
    private static IEnumerable<Step> Hit(int count)
    {
        World.RequireHost();
        var damage = Damage();
        var targets = Near().Where(s => Health(s) is { Max: > 0f } h && h.Now >= h.Max).Where(s => RepairPlan.IsBase(Kind(s))).Take(count).ToList();
        var all = count == int.MaxValue;
        if (targets.Count == 0 || targets.Count < count && !all)
            throw new CommandFailed($"only {targets.Count} whole piece(s) near");
        foreach (var target in targets)
        {
            if (target == null)
                continue; // It fell with another one.
            var name = target.gameObject.name;
            var kind = Kind(target);
            for (var hits = 0; hits < MostHits && target != null && Health(target) is var health && 1f - health.Now / health.Max < WantedDamage; hits++)
            {
                target.gameObject.name = TargetName; // The game's command finds it by name.
                damage.DamageStructureDebug($"{TargetName} {Mathf.CeilToInt(health.Max * 0.15f)}");
                if (target != null)
                    target.gameObject.name = name;
                yield return Step.Wait(0.6f); // Fast hits do not count.
            }

            if (target == null && all)
            {
                ConsoleLog.Info($"{kind} was destroyed");
                continue;
            }

            if (target == null)
                throw new CommandFailed($"{kind} was destroyed");
            var left = Health(target);
            var text = FormattableString.Invariant($"{kind} {target.InstanceID}: health {left.Now:0.#} of {left.Max:0.#}, crooked {StructureDestructionManager.IsDistorted(target)}");
            if (left.Now >= left.Max)
                throw new CommandFailed($"no damage: {text}");
            ConsoleLog.Info(text);
        }
    }

    /// <summary>Everything near has only this much health left, in percent. Not crooked: only the number changes.</summary>
    private static IEnumerable<Step> Hurt(int percent)
    {
        World.RequireHost();
        if (percent is < 1 or > 99)
            throw new CommandFailed("base hurt 10");
        var near = Near();
        foreach (var structure in near)
        {
            var info = Damage().GetStructureInfo(structure, false);
            info.Health = info.MaxHealth * percent / 100f;
        }

        if (near.Count == 0)
            throw new CommandFailed("no building near");
        ConsoleLog.Info($"{near.Count} piece(s) have {percent} % health");
        yield break;
    }

    private static (float Now, float Max) Health(Structure structure) =>
        StructureDestructionManager.TryGetStructureHealth(structure, out var now, out var max) ? (now, max) : (0f, 0f);
}
