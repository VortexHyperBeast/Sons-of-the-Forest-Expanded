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
    public static ConfigEntry<bool> Goggles;
    public static ConfigEntry<int> GoggleEdge;
    public static ConfigEntry<int> GoggleBrightness;
    public static ConfigEntry<int> GoggleHeat;
    public static ConfigEntry<bool> GoggleLamp;
    public static KeybindConfigEntry GoggleKey;
    public static ConfigEntry<bool> CharacterLog;
    public static KeybindConfigEntry ReportKey;

    internal static bool CharacterLogOn => Shared("characterLog", CharacterLog);
    internal static bool GunsOn => Shared("guns", Guns);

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
        Goggles = category.CreateEntry("goggles", true, "Better night vision goggles",
            "For you alone: the game's night vision goggles show much more in the dark and have a second, thermal mode. Off: as in the game.");
        GoggleKey = category.CreateKeybindEntry("goggle_key", EInputKey.n, "Goggles: night vision or thermal",
            "Switches while you wear the goggles. On a gamepad press both bumpers (LB and RB) at the same time.");
        GoggleBrightness = category.CreateEntry("goggle_brightness", GoggleRules.UsualBrightness, "Goggles: brightness", "For you alone: how much brighter the goggles make the dark.");
        GoggleBrightness.SetRange(0, GoggleRules.MostBrightness);
        GoggleLamp = category.CreateEntry("goggle_lamp", true, "Goggles: infrared lamp", "For you alone: a weak light that only you see, for caves without any light. Others and enemies do not notice it.");
        GoggleHeat = category.CreateEntry("goggle_heat", GoggleRules.UsualHeat, "Goggles: strength of the thermal view", "For you alone: how strongly warm bodies stand out. Enemies are orange, friends blue, animals dim yellow.");
        GoggleHeat.SetRange(GoggleRules.LeastHeat, 100);
        GoggleEdge = category.CreateEntry("goggle_edge", GoggleRules.UsualEdge, "Goggles: dark edge", "For you alone: how much of the dark rounded edge you see while you wear the goggles. 0 is none.");
        GoggleEdge.SetRange(0, GoggleRules.MostEdge);
        CharacterLog = category.CreateEntry("character_log", false, "Character log",
            "Host: writes the health, fear, anger and family of nearby characters to a file, on every PC in the game. For finding bugs.");
        ReportKey = category.CreateKeybindEntry("report_key", EInputKey.f8, "Bug report",
            "Saves a small report to UserData/ExpandedCore/reports. It holds no names, accounts or folders.");
    }

    /// <summary>On the host: tells the guests when something changed.</summary>
    internal static void Publish(SharedState state) =>
        state.Set(SharedName, $"characterLog={CharacterLog.Value};guns={Guns.Value}");

    private static bool Shared(string name, ConfigEntry<bool> own)
    {
        if (!BoltNetwork.isClient)
            return own.Value;
        var text = Session.State.Get(SharedName);
        return text != null && text.Split(';').Contains($"{name}={true}");
    }
}
