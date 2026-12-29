using System.Globalization;
using Sons.Ai.Vail;
using Sons.Characters;
using Sons.Environment;
using Sons.Items.Core;
using Sons.Multiplayer;
using Sons.Settings;
using TheForest;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Cheats inside a running test game. Each one checks afterwards that it really happened.</summary>
internal static class World
{
    /// <summary>console.ps1 looks for this text and then tries "free".</summary>
    private const string NotInWorld = "the player is not in a world (or in a menu or cutscene)";

    private const float CheckTime = 5f;
    private const float ClockTolerance = 0.1f; // Hours. The clock goes on while the command waits.
    private const float NearPlayer = 80f;
    private const float CompanionDistance = 3f;
    private const int MaxSpawn = 20;
    private const int SpotTries = 4;
    private const int VillagePopulation = 4;

    public static int ConnectedGuests()
    {
        if (!BoltNetwork.isRunning || !BoltNetwork.isServer)
            return 0;
        var count = 0;
        var walker = BoltNetwork.clients.GetEnumerator().Cast<Il2CppSystem.Collections.IEnumerator>();
        while (walker.MoveNext())
            count++;
        return count;
    }

    public static string Status()
    {
        var role = !BoltNetwork.isRunning ? (CoopLobbyManager.IsInLobby() ? $"in a lobby, {Lobby.Members().Count} of {CoopLobbyManager.ActiveMemberLimit()}" : "no network game") : BoltNetwork.isServer ? $"host, {ConnectedGuests()} guest(s)" : "guest";
        if (LocalPlayer._instance == null)
            return $"{role}, not in a world. {Menu.Describe()}";
        return $"{role}, {(Intro.Playing() is { } scene ? $"in cutscene {scene.name}" : LocalPlayer.IsInWorld ? "in the world" : $"in a menu or cutscene, view {LocalPlayer.CurrentView}")}, at {Format(Position)}, " +
               $"clock {Clock()}, god mode {(Cheats.GodModeEnabled ? "on" : "off")}, health {LocalPlayer.Vitals.GetHealth():0}";
    }

    public static IEnumerable<Step> God(bool on)
    {
        RequireWorld();
        DebugConsole.Instance._godmode(on ? "on" : "off");
        yield return Step.Until("god mode to switch", CheckTime, () => Cheats.GodModeEnabled == on);
    }

    public static IEnumerable<Step> GoTo(Vector3 target)
    {
        RequireWorld();
        PlayerTeleportUtil.GotoPosition(target);
        yield return Step.Wait(2f);
        var away = Vector3.Distance(Flat(Position), Flat(target));
        if (away > 10f)
            throw new CommandFailed($"the player is {away:0} m away from the target");
        ConsoleLog.Info($"now at {Format(Position)}");
    }

    /// <summary>Without looking whether it worked.</summary>
    public static void Jump(Vector3 target) => PlayerTeleportUtil.GotoPosition(target);

    /// <summary>To the nearest village where enough cannibals live.</summary>
    public static IEnumerable<Step> GoToVillage()
    {
        RequireHost();
        var villages = new List<CannibalVillage>();
        foreach (var zone in VailWorldSimulation.Instance()._vailZoneBases)
        {
            var village = zone == null ? null : zone.TryCast<CannibalVillage>();
            // Creepy ones are caves full of other enemies.
            if (village != null && village.GetFamilyId() != 0 && village.GetPopulation() >= VillagePopulation && !village.IsCreepy)
                villages.Add(village);
        }

        var nearest = villages.MinBy(v => Vector3.Distance(v.GetCenterPosition(), Position)) ?? throw new CommandFailed($"no village with {VillagePopulation} living");
        ConsoleLog.Info($"village {nearest.DisplayName()}, {nearest.GetPopulation()} living");
        var center = nearest.GetCenterPosition();
        center.y = Endnight.Environment.TerrainUtilities.GetTerrainHeight(center) + 1f;
        return GoTo(center);
    }

    public static Vector3 PartnerPosition() => Partner().position + Vector3.up * 0.5f;

    public static Transform Partner()
    {
        RequireWorld();
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity != null && entity.gameObject != LocalPlayer.GameObject && !entity.isOwner)
                return entity.transform;
        }

        throw new CommandFailed("the other player was not found");
    }

    public static IEnumerable<Step> SetTime(int hour, int minute)
    {
        RequireHost();
        DebugConsole.Instance._setTimeOfDay($"{hour:00}:{minute:00}");
        yield return Step.Wait(1f);
        if (HoursOff(hour, minute) > ClockTolerance)
        {
            ConsoleLog.Info($"the game's time command gave {Clock()}, setting it directly");
            TimeOfDayHolder.SetDirect(TimeOfDayHolder.GetTimeOfDay().Days, hour, minute, 0, 0, true, 0f, null, true);
            yield return Step.Wait(1f);
        }

        if (HoursOff(hour, minute) > ClockTolerance)
            throw new CommandFailed($"the clock shows {Clock()}");
        ConsoleLog.Info($"clock {Clock()}, speed {TimeOfDayHolder.GetBaseSpeedMultiplier():0.##}");
    }

    public static IEnumerable<Step> SetDay(int day)
    {
        RequireHost();
        DebugConsole.Instance._setCurrentDay(day.ToString());
        yield return Step.Until($"day {day}, the characters' day is {VailWorldSimulation.Instance().DaysPassed}", 15f, () => VailWorldSimulation.Instance().DaysPassed == day);
    }

    public static IEnumerable<Step> Give(string item, int count)
    {
        RequireWorld();
        var data = FindItem(item);
        var id = data._id;
        var before = Amount(id);
        LocalPlayer.Inventory.AddItem(id, count, true, false, null);
        yield return Step.WaitUpTo(CheckTime, () => Amount(id) >= before + count);
        var got = Amount(id) - before;
        if (got < count)
            throw new CommandFailed($"got {got} of {count} {data.Name} (had {before}, the most is {LocalPlayer.Inventory.GetMaxAmountOf(id)})");
        ConsoleLog.Info($"{data.Name} ({id}): {before} -> {before + got}");
    }

    /// <summary>By the last spawn command, for "track new".</summary>
    public static List<int> LastSpawned { get; private set; } = new();

    /// <summary>Takes something into the hand, and gives it to the player first if it is missing.</summary>
    public static IEnumerable<Step> Hold(string item)
    {
        RequireWorld();
        var data = FindItem(item);
        if (Amount(data._id) < 1)
        {
            foreach (var step in Give(data._id.ToString(), 1))
                yield return step;
        }

        if (!LocalPlayer.Inventory.TryEquip(data._id, false, false, false))
            throw new CommandFailed($"the game does not let the player hold {data.Name} now");
        yield return Step.Wait(2f);
        ConsoleLog.Info($"{data.Name} ({data._id}) taken into the hand");
    }

    /// <summary>Takes the flashlight in the hand, which switches it on.</summary>
    public static IEnumerable<Step> Flashlight()
    {
        RequireWorld();
        var id = FindItem("Flashlight")._id;
        if (Amount(id) == 0)
            LocalPlayer.Inventory.AddItem(id, 1, true, false, null);
        yield return Step.WaitUpTo(CheckTime, () => Amount(id) > 0);
        LocalPlayer.Inventory.TryEquip(id, false, false, false);
        yield return Step.Until("the flashlight to shine", 15f, () => CoreCommands.Ask("flashlight status").StartsWith("PASS"));
        CoreCommands.Run("flashlight status");
    }

    public static IEnumerable<Step> Spawn(string name, int count)
    {
        RequireHost();
        if (count is < 1 or > MaxSpawn)
            throw new CommandFailed($"1 to {MaxSpawn} at once");
        var characters = CharacterManager.Instance;
        // The game also knows short names that are not in the list.
        if (characters.GetDefinition(name) == null)
            name = Names.Find(name, Characters(), n => n, "character");

        var world = VailWorldSimulation.Instance();
        var before = Living().Select(a => a.UniqueId).ToHashSet();
        var known = world._actors.ToArray().Where(a => a != null).Select(a => a.UniqueId).ToHashSet();
        var refused = 0;
        for (var i = 0; i < count; i++)
        {
            // The game picks a random spot and refuses when there is no free ground.
            var placed = false;
            for (var tries = 0; tries < SpotTries && !placed; tries++)
            {
                placed = characters.DebugAddCharacter(name, true);
                yield return Step.Wait(0.5f);
            }

            refused += placed ? 0 : 1;
        }

        // The game itself may spawn others too, so only new ones close to the player count.
        List<WorldSimActor> New() => Living().Where(a => !before.Contains(a.UniqueId)).ToList();
        yield return Step.WaitUpTo(CheckTime, () => New().Count(Near) >= count);
        var added = New().Where(Near).ToList();
        if (added.Count < count)
        {
            var far = New().Where(a => !Near(a)).Select(a => $"{a.TypeId} {Vector3.Distance(a.Position(), Position):0} m").Take(5).ToList();
            throw new CommandFailed($"{added.Count} of {count} {name} appeared near the player; the game refused {refused}, " +
                                    $"enemies are {(world.ShouldSpawnEnemies ? "on" : "off (Peaceful)")} in this world, " +
                                    $"{world._actors.ToArray().Count(a => a != null && !a.IsLiving() && !known.Contains(a.UniqueId))} new ones are dead already, " +
                                    $"new further away: {(far.Count == 0 ? "none" : string.Join(", ", far))}");
        }

        LastSpawned = added.Select(a => a.UniqueId).ToList();
        ConsoleLog.Info($"new near the player: {string.Join(", ", added.Select(a => $"{a.TypeId} {a.UniqueId}"))}");
    }

    /// <summary>
    /// Kills the nearest cannibals so that the game counts them as killed by the player: it only looks at whether a player hurt them.
    /// </summary>
    public static IEnumerable<Step> Kill(int count)
    {
        RequireHost();
        var world = VailWorldSimulation.Instance();
        for (var i = 0; i < count; i++)
        {
            var target = VailActorManager.GetActiveActors()
                .Where(a => a != null && a.ClassId == VailActorClassId.Cannibal && !a.IsDead())
                .OrderBy(a => Vector3.Distance(a.transform.position, Position)).FirstOrDefault();
            if (target == null || Vector3.Distance(target.transform.position, Position) > NearPlayer)
                throw new CommandFailed($"no living cannibal within {NearPlayer:0} m");
            var before = world.GetCannibalsKilledByPlayerCount();
            target._damageByPlayer = target.GetMaxHealth();
            target.DamageActor(target.GetHealth() + 1f, false);
            yield return Step.Until($"{target.TypeId} to die", CheckTime * 2, () => target == null || target.IsDead());
            var counted = world.GetCannibalsKilledByPlayerCount() - before;
            ConsoleLog.Info($"killed one, the game counts {counted:0.#} more killed by players");
            if (counted <= 0)
                throw new CommandFailed("the game did not count it as killed by a player: kill one by hand for tests of anger");
        }
    }

    /// <summary>Never makes a second Kelvin or Virginia: a living one is brought to the player.</summary>
    public static IEnumerable<Step> Companion(VailActorTypeId type)
    {
        RequireHost();
        var target = Position + LocalPlayer.Transform.forward * CompanionDistance;
        var actor = FindCompanion(type);
        if (actor == null)
        {
            VailWorldSimulation.SpawnCompanion(type, target, LocalPlayer.Transform.rotation, 0f);
            ConsoleLog.Info($"{type} was not alive, a new one is made");
        }
        else
        {
            Bring(actor, target);
        }

        yield return Step.Until($"{type} near the player", CheckTime, () =>
        {
            var found = FindCompanion(type);
            return found != null && Near(found);
        });
        foreach (var step in GiveBody(type))
            yield return step;
        var companion = FindCompanion(type);
        ConsoleLog.Info($"{type} {companion.UniqueId} is {Vector3.Distance(companion.Position(), Position):0} m away");
    }

    /// <summary>Usually the game waits until nobody looks there. That can take long, so it is asked to do it now.</summary>
    private static IEnumerable<Step> GiveBody(VailActorTypeId type)
    {
        bool Has() => VailActorManager.FindActiveActor(type) != null;
        yield return Step.WaitUpTo(2f, Has);
        var reason = "";
        for (var tries = 0; !Has() && tries < 5; tries++)
        {
            var data = FindCompanion(type) ?? throw new CommandFailed($"{type} is gone");
            Bring(data, Position + LocalPlayer.Transform.forward * CompanionDistance);
            VailWorldSimulation.Instance().ConvertToRealActor(data, out var failed, null, false, false);
            reason = failed.ToString();
            yield return Step.WaitUpTo(2f, Has);
        }

        if (!Has())
            throw new CommandFailed($"{type} has no body near the player, the game says: {reason}, area {FindCompanion(type)?.AreaMask}");
    }

    /// <summary>The game's own console commands.</summary>
    private static List<string> GameCommands()
    {
        var names = new List<string>();
        foreach (var command in DebugConsole.Instance._availableConsoleMethods)
            names.Add(command.Key);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    /// <summary>The game says nothing about a wrong name, so this does.</summary>
    public static void SendToGame(string[] words)
    {
        var name = words.FirstOrDefault() ?? throw new CommandFailed("game <command>, \"list commands [text]\" shows them");
        // Not a failure: the game also knows a few that are not in its list.
        if (!GameCommands().Contains(name, StringComparer.OrdinalIgnoreCase))
            ConsoleLog.Info($"the game does not list a command \"{name}\"; \"list commands {name[..Math.Min(4, name.Length)]}\" shows similar ones");
        DebugConsole.Instance.SendCommand(string.Join(' ', words));
    }

    public static string List(string what, string filter)
    {
        var names = what switch
        {
            "items" => Items().Select(i => $"{i.Name} ({i._id})"),
            "characters" => Characters(),
            "commands" => GameCommands(),
            _ => throw new CommandFailed("list items [text], list characters [text] or list commands [text]"),
        };
        var found = names.Where(n => Names.Plain(n).Contains(Names.Plain(filter))).ToList();
        if (found.Count == 0)
            throw new CommandFailed($"no {what} with \"{filter}\"");
        return string.Join(", ", found);
    }

    public static bool TryNumber(string text, out float number) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);

    public static Vector3 Position => LocalPlayer.Transform.position;

    public static void RequireWorld()
    {
        if (LocalPlayer._instance == null || !LocalPlayer.IsInWorld)
            throw new CommandFailed(NotInWorld);
    }

    /// <summary>
    /// Turns the player's own look, which stays: turning only the camera is undone by the game in the same frame, and pictures show something else.
    /// The camera is turned as well, for what asks it before the player's look has reached it.
    /// </summary>
    public static void LookAt(Vector3 place)
    {
        var way = place - LocalPlayer.MainCamTr.position;
        if (way.sqrMagnitude < 0.01f)
            return;
        LocalPlayer.SetLookRotation(Quaternion.LookRotation(way), false, false);
        LocalPlayer.MainCamTr.LookAt(place);
    }

    /// <summary>In the world, but the inventory or the food bag may be open: for the game that is not "in the world".</summary>
    public static void RequirePlaying()
    {
        if (LocalPlayer._instance == null || LocalPlayer.CurrentView is not (PlayerInventory.PlayerViews.World or PlayerInventory.PlayerViews.Inventory
                or PlayerInventory.PlayerViews.ClosingInventory or PlayerInventory.PlayerViews.GrabBag))
            throw new CommandFailed(NotInWorld);
    }

    public static void RequireHost()
    {
        RequireWorld();
        if (BoltNetwork.isClient)
            throw new CommandFailed("only the host can do this");
    }

    public static int Amount(int id) => LocalPlayer.Inventory.AmountOf(id, true, true);

    public static ItemData FindItem(string text)
    {
        if (int.TryParse(text, out var id))
            return Items().FirstOrDefault(i => i._id == id) ?? throw new CommandFailed($"no item {id}");
        return Names.Find(text, Items(), i => i.Name, "item");
    }

    private static IEnumerable<ItemData> Items()
    {
        foreach (var item in ItemDatabaseManager.Items)
        {
            if (item != null && item.Name != null)
                yield return item;
        }
    }

    private static IEnumerable<string> Characters()
    {
        if (CharacterManager.Instance == null)
            throw new CommandFailed("start a world first");
        foreach (var definition in CharacterManager.Instance._definitions)
            yield return definition._id;
    }

    private static List<WorldSimActor> Living()
    {
        var living = new List<WorldSimActor>();
        foreach (var actor in VailWorldSimulation.Instance()._actors)
        {
            if (actor != null && actor.IsLiving())
                living.Add(actor);
        }

        return living;
    }

    private static bool Near(WorldSimActor actor) => Vector3.Distance(actor.Position(), Position) < NearPlayer;

    public static WorldSimActor FindCompanion(VailActorTypeId type) => Living().FirstOrDefault(a => a.TypeId == type);

    /// <summary>Somebody close to a player has a real body, everybody else only exists as data.</summary>
    private static void Bring(WorldSimActor actor, Vector3 target)
    {
        foreach (var body in VailActorManager.GetActiveActors())
        {
            var data = body == null ? null : body.GetWorldSimActor();
            if (data == null || data.UniqueId != actor.UniqueId)
                continue;
            body.SetPositionAndRotation(target, body.transform.rotation, true);
            return;
        }

        actor.Teleport(target, actor.NavGraphMask, actor.AreaMask, null);
    }

    private static string Clock()
    {
        var time = TimeOfDayHolder.GetTimeOfDay();
        return $"{time.Hours:00}:{time.Minutes:00}";
    }

    /// <summary>How far the clock is from a time, also across midnight.</summary>
    private static float HoursOff(int hour, int minute)
    {
        var time = TimeOfDayHolder.GetTimeOfDay();
        var off = Math.Abs(time.Hours + time.Minutes / 60f - hour - minute / 60f);
        return Math.Min(off, 24f - off);
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    public static string Format(Vector3 v) => FormattableString.Invariant($"{v.x:0} {v.y:0} {v.z:0}");
}
