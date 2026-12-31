using RedLoader;
using RedLoader.Preferences;

namespace ExpandedCore;

/// <summary>The settings page of the mod (main menu > MODS). In a multiplayer game the host's settings count for everybody.</summary>
public static class Settings
{
    private const string SharedName = "settings";

    public static ConfigEntry<bool> OnlyAllowed;
    public static ConfigEntry<bool> Backups;
    public static ConfigEntry<int> BackupsKept;
    public static ConfigEntry<bool> Rescue;
    public static ConfigEntry<bool> Guns;
    public static ConfigEntry<bool> Virginia;
    public static ConfigEntry<string> Cannibals;
    public static ConfigEntry<bool> Tribes;
    public static ConfigEntry<bool> TribeNews;
    public static ConfigEntry<bool> Kelvin;
    public static ConfigEntry<bool> KelvinRevives;
    public static ConfigEntry<bool> KelvinRoutine;
    public static ConfigEntry<bool> KelvinCanDie;
    public static KeybindConfigEntry KelvinKey;
    public static KeybindConfigEntry HoldFireKey;
    public static ConfigEntry<bool> Kidnapping;
    public static ConfigEntry<bool> Scouts;
    public static ConfigEntry<bool> Peace;
    public static ConfigEntry<bool> AllyPleas;
    public static ConfigEntry<bool> AllyCloth;
    public static KeybindConfigEntry CallKey;
    public static ConfigEntry<bool> Trading;
    public static ConfigEntry<bool> MapCamps;
    public static ConfigEntry<bool> MapAllies;
    public static ConfigEntry<bool> MapHelp;
    public static ConfigEntry<bool> MapTraders;
    public static ConfigEntry<bool> Repairs;
    public static ConfigEntry<int> RepairHours;
    public static ConfigEntry<bool> Traps;
    public static ConfigEntry<int> TrapDistance;
    public static ConfigEntry<bool> MapMarks;
    public static KeybindConfigEntry MapKey;
    public static ConfigEntry<bool> Carts;
    public static ConfigEntry<string> GolfCartPower;
    public static ConfigEntry<bool> KnightV;
    public static ConfigEntry<bool> FourLogs;
    public static ConfigEntry<bool> ShowFourLogs;
    public static ConfigEntry<bool> Flashlight;
    public static ConfigEntry<float> FlashlightBrightness;
    public static ConfigEntry<float> FlashlightWidth;
    public static ConfigEntry<float> FlashlightReach;
    public static ConfigEntry<bool> FlashlightSoftNear;
    public static ConfigEntry<bool> Goggles;
    public static ConfigEntry<int> GoggleEdge;
    public static ConfigEntry<int> GoggleBrightness;
    public static ConfigEntry<int> GoggleHeat;
    public static ConfigEntry<bool> GoggleLamp;
    public static KeybindConfigEntry GoggleKey;
    public static ConfigEntry<bool> LeftTorch;
    public static KeybindConfigEntry TorchKey;
    public static ConfigEntry<bool> PlacedTorches;
    public static ConfigEntry<bool> KnightBag;
    public static ConfigEntry<int> BuildingDistance;
    public static ConfigEntry<int> WorldDistance;
    public static ConfigEntry<string> RiverLogs;
    public static ConfigEntry<bool> HomePrinters;
    public static ConfigEntry<bool> Gyrocopter;
    public static ConfigEntry<bool> AssaultRifle;
    public static ConfigEntry<bool> Mutants;
    public static ConfigEntry<bool> Ziplines;
    public static ConfigEntry<bool> Bears;
    public static ConfigEntry<bool> EventSupplies, EventWish, EventSiege;
    public static ConfigEntry<bool> SaveForEveryone;
    public static ConfigEntry<bool> GuestSaves;
    public static ConfigEntry<bool> StorageCraft;
    public static KeybindConfigEntry StorageKey;
    public static KeybindConfigEntry StorageNextKey;
    public static ConfigEntry<string> TeamPanel;
    public static ConfigEntry<bool> Pings;
    public static KeybindConfigEntry PingKey;
    public static ConfigEntry<int> CarryMore;
    public static ConfigEntry<string> Deaths;
    public static ConfigEntry<int> DownTime;
    public static ConfigEntry<bool> BackpackMark;
    public static ConfigEntry<bool> SharePlaces;
    public static ConfigEntry<bool> CatchUp;
    public static ConfigEntry<bool> CharacterLog;
    public static ConfigEntry<bool> DiveRebreather;
    public static ConfigEntry<bool> DiveSuit;
    public static ConfigEntry<bool> MeltCollectors;
    public static ConfigEntry<string> SolarSound;
    public static KeybindConfigEntry ReportKey;
    public static KeybindConfigEntry HelpKey;
    public static ConfigEntry<string> ItemsLogs;
    public static ConfigEntry<string> ItemsSticks;
    public static ConfigEntry<string> ItemsRocks;
    public static ConfigEntry<string> ItemsFish;
    public static ConfigEntry<string> ItemsBones;

    /// <summary>By the game's own number of the kind, as in <see cref="ItemLimitRules.Kinds"/>.</summary>
    internal static ConfigEntry<string> ItemLimit(int kind) => kind switch
    {
        0 => ItemsLogs,
        1 => ItemsSticks,
        2 => ItemsRocks,
        3 => ItemsFish,
        _ => ItemsBones,
    };

    internal static bool CharacterLogOn => Shared("characterLog", CharacterLog);
    internal static bool MapMarksShared => Shared("mapMarks", MapMarks);
    internal static bool CartsOn => Shared("carts", Carts);
    internal static float GolfCartTorque => PowerOf(BoltNetwork.isClient ? SharedText("golfCart") : GolfCartPower.Value);
    internal static bool GyrocopterOn => Shared("gyrocopter", Gyrocopter);
    internal static bool AssaultRifleOn => Shared("assaultRifle", AssaultRifle);
    internal static bool StorageCraftOn => Shared("storageCraft", StorageCraft);
    internal static bool KelvinOn => Shared("kelvin", Kelvin);
    internal static bool GunsOn => Shared("guns", Guns);
    internal static bool PingsOn => Shared("pings", Pings);
    internal static int CarryTimes => Shared("carryMore", CarryMore, 1, CarryRules.Most);
    internal static int DownTimes => Shared("downTime", DownTime, 1, DeathRules.MostTime);
    internal static bool BackpackOnMap => Shared("backpack", BackpackMark);
    internal static bool SharePlacesOn => Shared("sharePlaces", SharePlaces);
    internal static ExpandedCore.DeathLoss DeathLoss =>
        Enum.TryParse<ExpandedCore.DeathLoss>(BoltNetwork.isClient ? SharedText("deaths") : Deaths.Value, out var loss) ? loss : ExpandedCore.DeathLoss.AsInTheGame;
    internal static bool FourLogsOn => Shared("fourLogs", FourLogs);

    internal static bool KnightVOn => Shared("knightV", KnightV);
    internal static bool PlacedTorchesOn => Shared("placedTorches", PlacedTorches);
    internal static bool KnightBagOn => Shared("knightBag", KnightBag);

    /// <summary>A guest moves the logs that he threw himself, so he has to know the host's choice.</summary>
    private static readonly Remembered<RiverSpeed> RiverSpeeds = new(text => Enum.TryParse<RiverSpeed>(text, out var speed) ? speed : RiverSpeed.Off);
    internal static RiverSpeed RiverSpeed => RiverSpeeds.Of(BoltNetwork.isClient ? SharedText("riverLogs") : RiverLogs.Value);
    internal static bool PrintersOn => Shared("printers", HomePrinters);

    /// <summary>All entries by their names in the file.</summary>
    internal static ConfigCategory Category { get; private set; }

    internal static void Init()
    {
        var category = Category = ConfigSystem.CreateFileCategory("ExpandedCore", "Sons of the Forest Expanded", "ExpandedCore.cfg");
        OnlyAllowed = category.CreateEntry("only_allowed_players", false, "Only allowed players",
            "Host: only players on your list may join. When you switch it on in a running game, everybody who is playing is added to the list. More: \"Allow players in game\" in this mod's menu.");
        Backups = category.CreateEntry("backups", true, "Back up worlds",
            $"Copies a world before it is loaded and after every save, to UserData/ExpandedCore/backups. The newest ones stay, and one for each of the last {ExpandedCore.Backups.Days} days. \"Bring back a world\" in this mod's menu makes a new save out of a copy; it never writes over one.");
        BackupsKept = category.CreateEntry("backups_kept", ExpandedCore.Backups.UsualKeep, "Copies kept of each world",
            "The newest copies that stay, besides the one for each day. A long game can take some 10 MB for each copy.");
        BackupsKept.SetRange(ExpandedCore.Backups.LeastKeep, ExpandedCore.Backups.MostKeep);
        Rescue = category.CreateEntry("rescue", true, "Free stuck Kelvin and Virginia",
            "Host: when Kelvin or Virginia cannot get on, they are helped by themselves: first a new path, then a small hop, then to where they wanted to go. Orders are kept.");
        Guns = category.CreateEntry("guns", true, "Stronger guns",
            "Host: a headshot kills every cannibal, also with a helmet. One or two shots kill a normal cannibal, a few more a big one. Armour breaks at the first hit. Arrows and melee stay as they are.");
        Virginia = category.CreateEntry("virginia", true, "Virginia fights and guards",
            "Host: Virginia shoots at enemies with the guns you gave her, has more health than a player, and guards a player on the ground while a friend helps them up. She goes down instead of dying: stay next to her for 5 seconds to help her up, or she gets up alone after 3 minutes. Only a player can kill her, by hitting her again and again while she is on the ground.");
        HoldFireKey = category.CreateKeybindEntry("hold_fire_key", EInputKey.h, "Virginia: hold your fire",
            $"Tells Virginia not to shoot, or that she may shoot again. She hears you within {VirginiaRules.HearsAt:0} m. On a gamepad look at her and hold LB.");
        Kelvin = category.CreateEntry("kelvin", true, "Kelvin learns and gets braver",
            "Host: Kelvin goes down instead of dying, gets better at work he does often and braver when you treat him well. He runs to you when he is afraid, spares trees at your walls and near a tree symbol on the map, and works through a list. Off: as in the game.");
        KelvinRevives = category.CreateEntry("kelvin_revives", true, "Kelvin helps players up",
            "Host: he comes to a player on the ground, pulls them away from enemies and helps them up. That takes him about 20 seconds, less with practice, and enemies close by stop him.");
        KelvinRoutine = category.CreateEntry("kelvin_routine", true, "Kelvin looks after the base",
            "Host: when he has had nothing to do for some minutes at your base, he repairs, builds on and fills the storage.");
        KelvinCanDie = category.CreateEntry("kelvin_can_die", false, "Kelvin can die",
            "Host: off means that Kelvin only goes down. Stay next to him for 5 seconds to help him up, or he gets up alone after 3 minutes.");
        KelvinKey = category.CreateKeybindEntry("kelvin_key", EInputKey.k, "Kelvin's list",
            "Next to Kelvin: a window to give him several things to do, one after the other. On a gamepad hold LB.");
        Kidnapping = category.CreateEntry("kidnapping", true, "Tribes kidnap Kelvin",
            "Host: when Kelvin is down and nobody is with him, a hostile tribe may pull him away, at most every 5 days. Stop them, or free him from their camp; it is on the map. Needs \"Kelvin learns and gets braver\" and \"Tribes talk about you\".");
        Cannibals = category.CreateEntry("cannibals", nameof(Cunning.Smart), "Cannibals in fights",
            "Host: how clever cannibals fight. They split between players, take turns, go around you, hesitate less, run away when hurt and come back with help. They look for you where they saw you last, get used to how you fight, and find ways around obstacles. They get no extra health. Off: as in the game.");
        Cannibals.SetOptions(Enum.GetNames<Cunning>());
        Tribes = category.CreateEntry("tribes", true, "Tribes talk about you",
            "Host: cannibals get scared when they see a kill or strong armour. One may run home, and if you do not stop him his tribe hears of it. Tribes that are afraid raid less, tribes that also hate you come rarely but with more. Stories fade over some days. Off: as in the game.");
        Scouts = category.CreateEntry("scouts", true, "Scouts look at your base",
            "Host: every few days a hostile tribe sends somebody to look at your base. If he gets away, its next raid goes for the weakest wall he saw. Needs \"Tribes talk about you\" and \"Cannibals in fights\".");
        TribeNews = category.CreateEntry("tribe_news", true, "News of the tribes",
            "For you alone: a short message when somebody runs home to warn his tribe, and what became of it.");
        Peace = category.CreateEntry("peace", true, "Peace with tribes",
            "Host: earn the respect of a tribe: beat them and let them live, back off, drop food near their camps, kill mutants close to them. First they warn you, then they leave you alone, become friends and at last allies who wear a dark cloth and fight beside you. Killing them ends it. Needs \"Tribes talk about you\".");
        AllyPleas = category.CreateEntry("ally_pleas", true, "Allies ask for help",
            "Host: every few days rivals attack a camp of your allies. Come within 15 minutes and beat them for respect and a gift. If nobody comes, your allies trust you less.");
        CallKey = category.CreateKeybindEntry("call_key", EInputKey.u, "Call your allies",
            "Press it twice: a horn calls four allies who stay with you for half a day, once every three days. On a gamepad open the big map and hold the left stick down for a second.");
        AllyCloth = category.CreateEntry("ally_cloth", true, "Wear the cloth of your allies",
            "For you alone: while you have allies you wear their dark cloth on both arms. They see it and come to help from further away, but their rivals attack you on sight.");
        Trading = category.CreateEntry("trading", true, "Trade with friendly tribes",
            "Host: friends and allies trade with you, in their camps and through a trader who visits you every few days. Press E in front of the one with the bag. They want food, medicine, weapons and parts of mutants, and give materials, tape, wires and rare things. Needs \"Peace with tribes\".");
        MapCamps = category.CreateEntry("map_camps", true, "Friendly camps on the map",
            "For you alone: camps you found, blue for friends and green for allies. Enemies are never shown. Needs the markings on the GPS map.");
        MapAllies = category.CreateEntry("map_allies", true, "Allies on the map",
            "For you alone: a green hand for allies near a player, a horn for allies who are on their way to help.");
        MapHelp = category.CreateEntry("map_help", true, "Hurt friends on the map",
            "For you alone: a red cross where an ally or Virginia is badly hurt or down, or where a camp of your allies is attacked.");
        MapTraders = category.CreateEntry("map_traders", true, "Traders on the map",
            "For you alone: a bag where somebody of a friendly tribe wants to trade with you.");
        Repairs = category.CreateEntry("repairs", true, "Bases repair themselves",
            "Host: damaged foundations, walls, floors, roofs, stairs, doors and fences get whole again by themselves, slowly. Fires, tents and furniture do not. What was destroyed stays gone. The repair tool works as always.");
        RepairHours = category.CreateEntry("repair_hours", RepairPlan.UsualHours, "Hours until repaired",
            "Host: how long the worst damage takes, in hours of the game's clock. Sleeping counts too. Small damage is gone sooner.");
        RepairHours.SetRange(RepairPlan.LeastHours, RepairPlan.MostHours);
        Traps = category.CreateEntry("traps", true, "Traps reset while you sleep",
            "Host: when you wake up, traps near the players that went off are set again. Traps you have already reset are not touched, and a caught animal stays in its trap until you take it. Traps that need new spears, leaves or explosives are not refilled.");
        TrapDistance = category.CreateEntry("trap_distance", TrapRound.UsualDistance, "Distance to the traps",
            "Host: how far from a sleeping player a trap may be, in metres.");
        TrapDistance.SetRange(TrapRound.LeastDistance, TrapRound.MostDistance);
        MapMarks = category.CreateEntry("map_marks", true, "Markings on the GPS map",
            "Hold the zoom button of the GPS to open its map big. Place symbols, write and draw on it; everybody in the game sees it, and it stays in the world. The host's setting counts for new markings.");
        MapKey = category.CreateKeybindEntry("map_key", EInputKey.n, "Open the big map",
            "With the GPS in your hand. Holding the zoom button of the GPS does the same, also on a gamepad.");
        Carts = category.CreateEntry("carts", true, "Carts that carry things",
            "Host: golf carts have crates and logs on the roof, and the blueprint book has a cargo cart. Everybody shares what is in them, and it stays in the world. Hitch cargo carts behind a golf cart. Off: the crates are hidden, nothing in them is lost.");
        GolfCartPower = category.CreateEntry("golf_cart_power", Powers[1], "Power of golf carts",
            "Host: how hard golf carts pull, uphill and at the start.");
        GolfCartPower.SetOptions(Powers);
        KnightV = category.CreateEntry("knight_v", true, "Never fall off the Knight V",
            "Host: crashes, hard landings, jumps and hits of enemies do not throw anybody off the Knight V. You get off when you want to, when you go down or die, and in deep water.");
        FourLogs = category.CreateEntry("four_logs", true, "Carry four logs",
            "Host: every player can carry four logs instead of two. When you switch it off, nobody loses a log: whoever carries more keeps them until they are put down.");
        ShowFourLogs = category.CreateEntry("show_four_logs", false, "Show all four logs",
            "For you alone: also draws the third and fourth log on the shoulder, on you and on the others. Off: it looks like two.");
        Flashlight = category.CreateEntry("flashlight", true, "Better flashlight",
            "For you alone: a wider, brighter cone that reaches further, for your flashlight, the one on a gun and those of the others. Battery, shadows and what enemies notice stay as in the game.");
        FlashlightBrightness = category.CreateEntry("flashlight_brightness", FlashlightRules.UsualBrightness, "Flashlight brightness",
            "For you alone: times the game's brightness.");
        FlashlightBrightness.SetRange(FlashlightRules.LeastBrightness, FlashlightRules.MostBrightness);
        FlashlightWidth = category.CreateEntry("flashlight_width", FlashlightRules.UsualWidth, "Flashlight width",
            "For you alone: times the game's cone. A very wide one can cost some frames.");
        FlashlightWidth.SetRange(FlashlightRules.LeastSize, FlashlightRules.MostSize);
        FlashlightReach = category.CreateEntry("flashlight_reach", FlashlightRules.UsualReach, "Flashlight reach",
            "For you alone: times the game's reach. A far one can cost some frames.");
        FlashlightReach.SetRange(FlashlightRules.LeastSize, FlashlightRules.MostSize);
        FlashlightSoftNear = category.CreateEntry("flashlight_soft_near", true, "No glare up close",
            "For you alone: the extra brightness fades away when you look at something close.");
        Goggles = category.CreateEntry("goggles", true, "Better night vision goggles",
            "For you alone: the game's night vision goggles show much more in the dark and have a second, thermal mode. Off: as in the game.");
        GoggleKey = category.CreateKeybindEntry("goggle_key", EInputKey.n, "Goggles: night vision or thermal",
            "Switches while you wear the goggles. On a gamepad press both bumpers (LB and RB) at the same time.");
        GoggleBrightness = category.CreateEntry("goggle_brightness", GoggleRules.UsualBrightness, "Goggles: brightness", "For you alone: how much brighter the goggles make the dark.");
        GoggleBrightness.SetRange(0, GoggleRules.MostBrightness);
        GoggleLamp = category.CreateEntry("goggle_lamp", true, "Goggles: infrared lamp", "For you alone: a weak light that only you see, under the ground where there is no light at all. Others and enemies do not notice it.");
        GoggleHeat = category.CreateEntry("goggle_heat", GoggleRules.UsualHeat, "Goggles: strength of the thermal view", "For you alone: how strongly warm bodies stand out. Enemies are orange, friends blue, animals dim yellow.");
        GoggleHeat.SetRange(GoggleRules.LeastHeat, 100);
        GoggleEdge = category.CreateEntry("goggle_edge", GoggleRules.UsualEdge, "Goggles: dark edge", "For you alone: how much of the dark rounded edge you see while you wear the goggles. 0 is none.");
        GoggleEdge.SetRange(0, GoggleRules.MostEdge);
        LeftTorch = category.CreateEntry("left_torch", true, "Torch in the left hand",
            "For you alone: a torch is held in the left hand like the lighter, so the right hand stays free. Make one torch and keep it: it never burns down, and it is lit again by itself after you stored it away or dived. Off: as in the game.");
        TorchKey = category.CreateKeybindEntry("torch_key", EInputKey.j, "Take out or put away the torch",
            "You can also choose the torch in the inventory. The lighter's key puts it away too.");
        PlacedTorches = category.CreateEntry("placed_torches", true, "Placed torches burn forever",
            "Host: standing torches never burn down and the rain does not put them out. Campfires stay as they are.");
        KnightBag = category.CreateEntry("knight_v_in_inventory", true, "Carry the Knight V in the inventory",
            "Host: with the Knight V in your hands, E (A on a gamepad) puts it into your inventory. Click it there to take it out. When you switch it off, whoever has one stored gets it back into their hands.");
        MeltCollectors = category.CreateEntry("melt_collectors", true, "Fire melts water collectors",
            "Host: in winter a burning fire next to a water collector melts its ice, and it collects snow. Without the fire it freezes again. Off: as in the game.");
        SolarSound = category.CreateEntry("solar_panel_sound", nameof(SolarHum.Quieter30), "Solar panel sound",
            "For you alone: how much quieter the hum of solar panels is, in decibels. No other sound changes. AsInGame: off.");
        SolarSound.SetOptions(Enum.GetNames<SolarHum>());
        BuildingDistance = category.CreateEntry("building_distance", 2, "See buildings from further away",
            "For you alone: how many times further away you still see what players built, with the things on shelves and in holders. 1: as in the game. Higher costs frames near large bases.");
        BuildingDistance.SetRange(1, ViewDistance.Most);
        WorldDistance = category.CreateEntry("world_distance", 1, "See trees and rocks from further away",
            "For you alone: how many times further away trees, bushes, rocks and other things of the island keep their full look. 1: as in the game. This costs far more frames than buildings.");
        WorldDistance.SetRange(1, ViewDistance.Most);
        RiverLogs = category.CreateEntry("river_logs", nameof(ExpandedCore.RiverSpeed.Fast), "Faster logs in rivers",
            "Host: rivers carry logs at a walking pace (Fast) or a running pace (Faster), and they no longer jump out of the water. Off: as in the game.");
        RiverLogs.SetOptions(Enum.GetNames<RiverSpeed>());
        HomePrinters = category.CreateEntry("home_printers", true, "3D printer at your base",
            "Host: break a 3D printer in a bunker for its parts, take its laptop, print the blueprint on any 3D printer for 100 ml of resin, and build both at your base. They need power. Off: no new blueprints and no new parts, what is built stays.");
        Gyrocopter = category.CreateEntry("gyrocopter", true, "Gyrocopter",
            "Host: a small aircraft for two, late in the game. Its blueprint lies next to the chainsaw in the Entertainment bunker, then it is the last page of the building book. Off: hidden, nothing is lost.");
        AssaultRifle = category.CreateEntry("assault_rifle", true, "AK-74M",
            "Host: an automatic rifle, late in the game. One lies in the Residential bunker for every player. It uses rifle ammo. Off: nobody finds a new one, whoever has one keeps it.");
        Mutants = category.CreateEntry("old_mutants", true, "Old mutants",
            "Host: after day 20 an Armsy or a Creepy Virginia comes about every 5 days. Skinning one gives 3 mutant armours.");
        Ziplines = category.CreateEntry("cannibal_ziplines", true, "Cannibals use ziplines",
            "Host: cannibals ride your ziplines when that brings them to you sooner. A hit makes them fall off.");
        Bears = category.CreateEntry("bears", true, "Brown bears",
            "Host: a few brown bears live on the island. They warn you, then they attack. Small cannibals run from them, others fight them. Off: they are moose.");
        EventSupplies = category.CreateEntry("event_supplies", true, "Event: lost supplies",
            "Host: every 3 to 10 days something happens on the island. Sometimes a crate full of useful things lies somewhere, and cannibals want it too.");
        EventWish = category.CreateEntry("event_wish", true, "Event: a tribe's wish",
            "Host: sometimes a tribe that tolerates you asks for food or materials. Bring them to its camp for respect and a reward.");
        EventSiege = category.CreateEntry("event_siege", true, "Event: night siege",
            "Host: sometimes a tribe that hates you storms your base in three waves. Walls can be destroyed. Never in peaceful worlds.");
        SaveForEveryone = category.CreateEntry("save_for_everyone", true, "Save for everyone",
            "Host: when you save the world, every player is saved too, and everybody sees \"3/3 saved\" or who is missing.");
        GuestSaves = category.CreateEntry("guests_save_world", true, "Guests save the world too",
            "Host: when a guest saves, the world is saved as well, in a save slot of its own with \"(shared)\" in its name. Your own saves are never written over by this.");
        StorageCraft = category.CreateEntry("craft_from_storage", true, "Craft from storage near by",
            $"Host: crafting and blueprints also use what lies on shelves and in holders within {StorageRules.Reach:0} m. The backpack comes first. On the crafting mat a line offers what can be fetched; at a blueprint, just hold the build key.");
        // R, X and P are used by the game (docs/CONTROLS.md). The names of these three entries are new, otherwise a saved file would keep the old keys.
        StorageKey = category.CreateKeybindEntry("storage_take_key", EInputKey.f, "Take from storage",
            "In the inventory, with something on the crafting mat: fetches what is missing and lays it on the mat. Also at a fire and for the next logs of a house. Gamepad: press the left stick, or hold RB while building.");
        StorageNextKey = category.CreateKeybindEntry("storage_other_key", EInputKey.y, "Next recipe from storage",
            "Shows the next thing that could be crafted with things from storage. Gamepad: press the right stick.");
        TeamPanel = category.CreateEntry("team_panel", nameof(PanelShown.Always), "Team panel",
            "For you alone: your friends at the top left with health, distance and direction, and who is hungry, thirsty or down. WhenNeeded: only those who are hurt, down or far away.");
        TeamPanel.SetOptions(Enum.GetNames<PanelShown>());
        Pings = category.CreateEntry("pings", true, "Show places to friends",
            "Host: one key puts the place a player looks at on everybody's map for a minute. Looking at your feet or the sky means \"come here\", on the ground it means \"help\".");
        PingKey = category.CreateKeybindEntry("show_place_key", EInputKey.o, "Show a place",
            "Also in the big map, at the cursor. On a gamepad hold RB, in the big map press the right stick.");
        CarryMore = category.CreateEntry("carry_more", CarryRules.Usual, "Carry more",
            "Host: how many times as many materials, food and other small things fit into the bag. Never ammunition, arrows or bombs. 1: as in the game. When you lower it, what is too much is lost the next time the world is loaded.");
        CarryMore.SetRange(1, CarryRules.Most);
        Deaths = category.CreateEntry("deaths", nameof(ExpandedCore.DeathLoss.KeepTools), "What stays with you when you die",
            "Host: KeepTools: weapons, tools and clothes stay with you, food, materials and ammunition lie in your backpack where you died. Dying again before you fetch it does not empty it. KeepEverything: nothing is left behind.");
        Deaths.SetOptions(Enum.GetNames<ExpandedCore.DeathLoss>());
        DownTime = category.CreateEntry("down_time", DeathRules.UsualTime, "Time to help a friend up",
            "Host: how many times as long a player lies on the ground before waking up somewhere else. 1: as in the game.");
        DownTime.SetRange(1, DeathRules.MostTime);
        BackpackMark = category.CreateEntry("backpack_on_map", true, "Backpacks on the map",
            "Host: a backpack that was left behind is on everybody's map until its owner picks it up.");
        SharePlaces = category.CreateEntry("share_places", true, "Found places for everybody",
            "Host: a cave, bunker or camp that one player finds is on the map of all, also of those who join later.");
        CatchUp = category.CreateEntry("catch_up", true, "Help for newcomers",
            $"Host: who joins your world for the first time from day {CatchUpRules.FromDay} on gets a small kit, half of your strength, and can go to a friend with one key.");
        CharacterLog = category.CreateEntry("character_log", false, "Character log",
            "Host: writes the health, fear, anger and family of nearby characters to a file, on every PC in the game. For finding bugs.");
        DiveRebreather = category.CreateEntry("dive_rebreather", true, "Rebreather when swimming",
            "For you alone: the rebreather goes on when you swim and off again on land, if you have one.");
        DiveSuit = category.CreateEntry("dive_suit", true, "Wet suit when swimming",
            "For you alone: the wet suit goes on when you swim, and your own clothes come back on land, if you have one.");
        ItemsLogs = ItemsEntry("items_logs", "logs");
        ItemsSticks = ItemsEntry("items_sticks", "sticks");
        ItemsRocks = ItemsEntry("items_rocks", "rocks");
        ItemsFish = ItemsEntry("items_fish", "fish");
        ItemsBones = ItemsEntry("items_bones", "bones");
        ConfigEntry<string> ItemsEntry(string key, string kind)
        {
            var entry = category.CreateEntry(key, ItemLimitRules.Default, $"Loose {kind} kept",
                $"Host: how many loose {kind} may lie around before the game removes the furthest one, as a multiple of the game's own limit. More can cost frame rate. Game: as in the game.");
            entry.SetOptions(ItemLimitRules.Choices);
            return entry;
        }

        HelpKey = category.CreateKeybindEntry("help_key", EInputKey.f10, "Help page",
            "Everything this mod can do, with its keys and buttons. Also in the pause menu and in the main menu.");
        ReportKey = category.CreateKeybindEntry("report_key", EInputKey.f8, "Bug report",
            "Saves a small report to UserData/ExpandedCore/reports. It holds no names, accounts or folders.");
    }

    /// <summary>On the host: tells the guests when something changed.</summary>
    internal static void Publish(SharedState state) =>
        state.Set(SharedName, $"characterLog={CharacterLog.Value};kelvin={Kelvin.Value};guns={Guns.Value};mapMarks={MapMarks.Value};carts={Carts.Value};golfCart={GolfCartPower.Value};knightV={KnightV.Value};fourLogs={FourLogs.Value};placedTorches={PlacedTorches.Value};knightBag={KnightBag.Value};riverLogs={RiverLogs.Value};printers={HomePrinters.Value};gyrocopter={Gyrocopter.Value};assaultRifle={AssaultRifle.Value};storageCraft={StorageCraft.Value};pings={Pings.Value};carryMore={CarryMore.Value};deaths={Deaths.Value};downTime={DownTime.Value};backpack={BackpackMark.Value};sharePlaces={SharePlaces.Value}");

    private static readonly string[] Powers = { "AsInTheGame", "Stronger", "MuchStronger" };

    private static float PowerOf(string name) => name == Powers[2] ? 1.6f : name == Powers[1] ? 1.3f : 1f;

    private static readonly Dictionary<string, string> FromHost = new();
    private static string _readFrom;

    /// <summary>Asked many times in a frame, so it is taken apart only when the host sent something new.</summary>
    private static string SharedText(string name)
    {
        var text = Session.State.Get(SharedName);
        if (!ReferenceEquals(text, _readFrom))
        {
            _readFrom = text;
            FromHost.Clear();
            foreach (var part in (text ?? "").Split(';'))
            {
                var at = part.IndexOf('=');
                if (at > 0)
                    FromHost[part[..at]] = part[(at + 1)..];
            }
        }

        return FromHost.GetValueOrDefault(name);
    }

    /// <summary>Without the host's word: the least, as in the game.</summary>
    private static int Shared(string name, ConfigEntry<int> own, int least, int most) =>
        !BoltNetwork.isClient ? Math.Clamp(own.Value, least, most) : int.TryParse(SharedText(name), out var number) ? Math.Clamp(number, least, most) : least;

    private static bool Shared(string name, ConfigEntry<bool> own)
    {
        if (!BoltNetwork.isClient)
            return own.Value;
        return SharedText(name) == $"{true}";
    }
}
