using RedLoader;
using RedLoader.Preferences;

namespace ExpandedCore;

/// <summary>The settings page of the mod (main menu > MODS). In a multiplayer game the host's settings count for everybody.</summary>
public static class Settings
{
    private const string SharedName = "settings";

    public static ConfigEntry<bool> OnlyAllowed;
    public static ConfigEntry<bool> Backups;
    public static ConfigEntry<bool> Rescue;
    public static ConfigEntry<bool> Guns;
    public static ConfigEntry<bool> Virginia;
    public static ConfigEntry<bool> VirginiaCanDie;
    public static ConfigEntry<string> Cannibals;
    public static ConfigEntry<bool> Tribes;
    public static ConfigEntry<bool> TribeNews;
    public static ConfigEntry<bool> Repairs;
    public static ConfigEntry<int> RepairHours;
    public static ConfigEntry<int> BuildingDistance;
    public static ConfigEntry<int> WorldDistance;
    public static ConfigEntry<string> RiverLogs;
    public static ConfigEntry<bool> CharacterLog;
    public static KeybindConfigEntry ReportKey;

    internal static bool CharacterLogOn => Shared("characterLog", CharacterLog);
    internal static bool GunsOn => Shared("guns", Guns);

    /// <summary>A guest moves the logs that he threw himself, so he has to know the host's choice.</summary>
    internal static RiverSpeed RiverSpeed => Enum.TryParse<RiverSpeed>(BoltNetwork.isClient ? SharedText("riverLogs") : RiverLogs.Value, out var speed) ? speed : RiverSpeed.Off;

    internal static void Init()
    {
        var category = ConfigSystem.CreateFileCategory("ExpandedCore", "Sons of the Forest Expanded", "ExpandedCore.cfg");
        OnlyAllowed = category.CreateEntry("only_allowed_players", false, "Only allowed players",
            "Host: only players on your list may join. When you switch it on in a running game, everybody who is playing is added to the list. More: \"Allow players in game\" in this mod's menu.");
        Backups = category.CreateEntry("backups", true, "Back up worlds",
            $"Copies a world before it is loaded with this mod, to UserData/ExpandedCore/backups. The last {ExpandedCore.Backups.Keep} copies of each world are kept.");
        Rescue = category.CreateEntry("rescue", true, "Free stuck Kelvin and Virginia",
            "Host: when Kelvin or Virginia cannot get on, they are helped by themselves: first a new path, then a small hop, then to where they wanted to go. Orders are kept.");
        Guns = category.CreateEntry("guns", true, "Stronger guns",
            "Host: a headshot kills every cannibal, also with a helmet. One or two shots kill a normal cannibal, a few more a big one. Armour breaks at the first hit. Arrows and melee stay as they are.");
        Virginia = category.CreateEntry("virginia", true, "Virginia fights and guards",
            "Host: Virginia shoots at enemies with the guns you gave her, has more health than a player, and guards a player on the ground while a friend helps them up.");
        VirginiaCanDie = category.CreateEntry("virginia_can_die", false, "Virginia can die",
            "Host: off means that Virginia only goes down. Stay next to her for 5 seconds to help her up, or she gets up alone after 3 minutes.");
        Cannibals = category.CreateEntry("cannibals", nameof(Cunning.Smart), "Cannibals in fights",
            "Host: how clever cannibals fight. They split between players, take turns, go around you, hesitate less, run away when hurt and come back with help. They get no extra health. Off: as in the game.");
        Cannibals.SetOptions(Enum.GetNames<Cunning>());
        Tribes = category.CreateEntry("tribes", true, "Tribes talk about you",
            "Host: cannibals get scared when they see a kill or strong armour. One may run home, and if you do not stop him his tribe hears of it. Tribes that are afraid raid less, tribes that also hate you come rarely but with more. Stories fade over some days. Off: as in the game.");
        TribeNews = category.CreateEntry("tribe_news", true, "News of the tribes",
            "For you alone: a short message when somebody runs home to warn his tribe, and what became of it.");
        Repairs = category.CreateEntry("repairs", true, "Bases repair themselves",
            "Host: damaged foundations, walls, floors, roofs, stairs, doors and fences get whole again by themselves, slowly. Fires, tents and furniture do not. What was destroyed stays gone. The repair tool works as always.");
        RepairHours = category.CreateEntry("repair_hours", RepairPlan.UsualHours, "Hours until repaired",
            "Host: how long the worst damage takes, in hours of the game's clock. Sleeping counts too. Small damage is gone sooner.");
        RepairHours.SetRange(RepairPlan.LeastHours, RepairPlan.MostHours);
        BuildingDistance = category.CreateEntry("building_distance", 2, "See buildings from further away",
            "For you alone: how many times further away you still see what players built, with the things on shelves and in holders. 1: as in the game. Higher costs frames near large bases.");
        BuildingDistance.SetRange(1, ViewDistance.Most);
        WorldDistance = category.CreateEntry("world_distance", 1, "See trees and rocks from further away",
            "For you alone: how many times further away trees, bushes, rocks and other things of the island keep their full look. 1: as in the game. This costs far more frames than buildings.");
        WorldDistance.SetRange(1, ViewDistance.Most);
        RiverLogs = category.CreateEntry("river_logs", nameof(ExpandedCore.RiverSpeed.Fast), "Faster logs in rivers",
            "Host: rivers carry logs at a walking pace (Fast) or a running pace (Faster), and they no longer jump out of the water. Off: as in the game.");
        RiverLogs.SetOptions(Enum.GetNames<RiverSpeed>());
        CharacterLog = category.CreateEntry("character_log", false, "Character log",
            "Host: writes the health, fear, anger and family of nearby characters to a file, on every PC in the game. For finding bugs.");
        ReportKey = category.CreateKeybindEntry("report_key", EInputKey.f8, "Bug report",
            "Saves a small report to UserData/ExpandedCore/reports. It holds no names, accounts or folders.");
    }

    /// <summary>On the host: tells the guests when something changed.</summary>
    internal static void Publish(SharedState state) =>
        state.Set(SharedName, $"characterLog={CharacterLog.Value};guns={Guns.Value};riverLogs={RiverLogs.Value}");

    private static bool Shared(string name, ConfigEntry<bool> own)
    {
        if (!BoltNetwork.isClient)
            return own.Value;
        return SharedText(name) == $"{true}";
    }

    private static string SharedText(string name) =>
        Session.State.Get(SharedName)?.Split(';').FirstOrDefault(part => part.StartsWith(name + "="))?[(name.Length + 1)..];
}
