namespace ExpandedCore;

/// <summary>One feature in plain words.</summary>
/// <param name="Part">Its name in off.txt. Null: always there.</param>
/// <param name="Host">Settings that count for everybody: the host's are asked. All of them have to be on.</param>
/// <param name="Own">Settings that each player has.</param>
/// <param name="Buttons">Ids of <see cref="Controls"/>.</param>
public sealed record HelpEntry(string Id, string Group, string Part, string Title, string Text, string[] Host = null, string[] Own = null, string[] Buttons = null);

/// <summary>What the help page says. No numbers that a setting can change. A new feature gets its line here.</summary>
public static class HelpBook
{
    public const string KeysGroup = "Keys and buttons";

    private const string Friends = "Kelvin and Virginia", Island = "Cannibals and wildlife", Peace = "Tribes and trading", Gear = "Weapons and gear", Base = "Building and base", Carry = "Carrying and vehicles",
        Team = "Map and team", Saves = "Dying and saving", Look = "Look and sound";

    public static readonly string[] Groups = { KeysGroup, Friends, Island, Peace, Gear, Base, Carry, Team, Saves, Look };

    public static readonly HelpEntry[] All =
    {
        new("virginia", Friends, "virginia", "Virginia fights for you", "Give her a gun and she shoots at enemies. She guards a player who is on the ground. She goes down instead of dying: stay next to her for a few seconds to help her up.", new[] { "virginia" }),
        new("hold_fire", Friends, "virginia", "Tell Virginia to hold her fire", "Good when you want to make friends with a tribe. She has to be near enough to hear you. The same button lets her shoot again.", new[] { "virginia" }, Buttons: new[] { "hold_fire" }),
        new("kelvin", Friends, "kelvin", "Kelvin learns", "He gets better at work he does often and braver when you treat him well. He spares trees at your walls and near a tree symbol on the map.", new[] { "kelvin" }),
        new("kelvin_down", Friends, "kelvin", "Kelvin goes down instead of dying", "Stay next to him for a few seconds to help him up, or he gets up alone after some minutes.", new[] { "kelvin", "!kelvin_can_die" }),
        new("kelvin_list", Friends, "kelvin", "A list of jobs for Kelvin", "Stand next to him and give him several things to do, one after the other, once or again and again.", new[] { "kelvin" }, Buttons: new[] { "kelvin_list" }),
        new("kelvin_revives", Friends, "kelvin", "Kelvin helps you up", "When you are on the ground he pulls you away from enemies and helps you up. Enemies close to him stop him.", new[] { "kelvin", "kelvin_revives" }),
        new("kelvin_routine", Friends, "kelvin", "Kelvin looks after your base", "When he has nothing to do for a while he repairs, builds on and fills the storage.", new[] { "kelvin", "kelvin_routine" }),
        new("kidnapping", Friends, "kidnapping", "Kelvin can be kidnapped", "When he is down and nobody is with him, a hostile tribe may pull him away. Stop them, or free him from their camp. It is on the map.", new[] { "kidnapping", "kelvin", "tribes" }),
        new("rescue", Friends, "rescue", "No more stuck companions", "When Kelvin or Virginia cannot get on, they are freed by themselves and keep their orders.", new[] { "rescue" }),

        new("cannibals", Island, "cannibals", "Smarter cannibals", "They split up between players, take turns, go around you, run when they are hurt and come back with help.", new[] { "cannibals" }),
        new("hunters", Island, "hunters", "They search for you", "Whoever loses you looks where they saw you last. They get used to how you fight and find ways around obstacles.", new[] { "cannibals" }),
        new("tribes", Island, "tribes", "Tribes talk about you", "Cannibals are scared by a kill or strong armour. One may run home to tell his tribe: stop him, or they will know. Tribes that fear you raid less.", new[] { "tribes" }),
        new("scouts", Island, "scouts", "Scouts look at your base", "Somebody may sneak around your walls. If he gets away, the next raid goes for your weakest wall.", new[] { "scouts", "cannibals", "tribes" }),
        new("ziplines", Island, "ziplines", "Cannibals ride your ziplines", "They use them when that brings them to you sooner. A hit makes them fall off.", new[] { "cannibal_ziplines" }),
        new("bears", Island, "bears", "Brown bears", "A few live on the island. A bear stands up and roars to warn you. Walk away then, or it attacks.", new[] { "bears" }),
        new("old_mutants", Island, "old mutants", "Old mutants come back", "Late in the game an Armsy or a Creepy Virginia comes at night every few days. Skin it for mutant armour.", new[] { "old_mutants" }),
        new("event_supplies", Island, "world events", "Lost supplies", "Every 3 to 10 days something happens on the island. A crate may lie somewhere: the map shows the area. Cannibals want it too. Everybody gets a full share, and the group a prize.", new[] { "event_supplies" }, Buttons: new[] { "event_crate" }),
        new("event_wish", Island, "world events", "A tribe's wish", "A tribe that tolerates you asks for things. Lay them into the crate in its camp, everybody can add some. It brings respect, a reward and a hint to a hidden place.", new[] { "event_wish", "peace", "tribes" }, Buttons: new[] { "event_crate" }),
        new("event_siege", Island, "world events", "Night siege", "A tribe that hates you storms your base in the evening, in three waves. A horn warns you some minutes before. Beat them all for a rich reward: then they fear you.", new[] { "event_siege", "tribes" }),

        new("peace", Peace, "peace", "Make peace with a tribe", "Earn its respect: beat them and let them live, back off, drop food near their camp, kill mutants close to them. First they warn you, then they leave you alone, then they are friends.", new[] { "peace", "tribes" }),
        new("alliance", Peace, "peace", "Win allies", "When a friendly tribe offers it, more than half of you stand in its camp for some seconds. Allies wear a dark cloth and fight beside you. Their rivals become your enemies.", new[] { "peace", "tribes" }),
        new("call_allies", Peace, "peace", "Call your allies", "A horn calls some of them to you. They stay for half a day, then they need a few days of rest.", new[] { "peace", "tribes" }, Buttons: new[] { "call_allies" }),
        new("ally_pleas", Peace, "peace", "Allies ask for help", "Now and then rivals attack one of their camps. Come in time and beat them for respect and a gift.", new[] { "peace", "tribes", "ally_pleas" }),
        new("ally_cloth", Peace, "peace", "Wear their cloth", "While you have allies you wear their dark cloth. They help you from further away, but their rivals attack you on sight.", new[] { "peace", "tribes" }, new[] { "ally_cloth" }),
        new("trading", Peace, "trading", "Trade", "Friends and allies trade in their camps, and a trader visits you every few days. Food, medicine, weapons and mutant parts for materials and rare things.", new[] { "trading", "peace", "tribes" }, Buttons: new[] { "trade" }),
        new("peace_map", Peace, "peace", "Friendly camps on the map", "Blue is a friend, green an ally. A red cross means that somebody needs help, a bag that somebody wants to trade.", new[] { "peace", "tribes", "map_marks" }, new[] { "map_camps" }),

        new("guns", Gear, "guns", "Stronger guns", "A headshot kills every cannibal, also with a helmet. Armour breaks at the first hit. Bows and melee stay as they are.", new[] { "guns" }),
        new("ak74", Gear, "ak-74", "AK-74M", "An automatic rifle for late in the game. One lies in the Residential bunker for every player. It uses rifle ammo.", new[] { "assault_rifle" }),
        new("goggles", Gear, "goggles", "Better night vision goggles", "They show much more in the dark and have a thermal view: enemies orange, friends blue, animals yellow.", Own: new[] { "goggles" }, Buttons: new[] { "goggles" }),
        new("torch", Gear, "torch", "Torch in the left hand", "It leaves your right hand free and never burns down. Make one torch and keep it.", Own: new[] { "left_torch" }, Buttons: new[] { "torch" }),
        new("rebreather", Gear, "diving gear", "Rebreather goes on by itself", "When you own one, it is put on when you swim and taken off on land.", Own: new[] { "dive_rebreather" }),
        new("wet_suit", Gear, "diving gear", "Wet suit goes on by itself", "When you own one, you wear it while you swim, and your own clothes come back on land.", Own: new[] { "dive_suit" }),

        new("storage", Base, "craft from storage", "Craft from storage", "Crafting, cooking and blueprints also use what lies on shelves, in holders and in carts near by. In the inventory a line offers what can be fetched. At a blueprint just hold the build key.", new[] { "craft_from_storage" }, Buttons: new[] { "storage_take", "storage_next" }),
        new("repairs", Base, "repairs", "Bases repair themselves", "Damaged walls, floors, roofs, stairs, doors and fences get whole again over some hours. What was destroyed stays gone.", new[] { "repairs" }),
        new("traps", Base, "traps", "Traps are set again while you sleep", "Those near you that went off. A caught animal stays until you take it.", new[] { "traps" }),
        new("printer", Base, "printers", "3D printer at home", "Break a 3D printer in a bunker for its parts and take its laptop. Print the blueprint on another 3D printer, then build both at your base. They need power.", new[] { "home_printers" }, Buttons: new[] { "printer_next" }),
        new("placed_torches", Base, "placed torches", "Placed torches burn forever", "The rain does not put them out. Campfires stay as they are.", new[] { "placed_torches" }),
        new("ice", Base, "ice", "Fire melts water collectors", "In winter keep a fire burning next to a water collector and it goes on working.", new[] { "melt_collectors" }),
        new("items", Base, "items", "More things may lie around", "Logs, sticks, rocks, fish or bones stay longer before the game takes them away.", new[] { "items" }),

        new("logs", Carry, "logs", "Carry four logs", "Four instead of two.", new[] { "four_logs" }),
        new("carry_more", Carry, "carry more", "Carry more", "More materials, food and other small things fit into your bag. Not ammunition, arrows or bombs.", new[] { "carry_more" }),
        new("carts", Carry, "carts", "Carts that carry things", "Golf carts have crates and logs on the roof, and the building book has a cargo cart. Everybody shares what is in them. Hitch cargo carts behind a golf cart.", new[] { "carts" }, Buttons: new[] { "cart_open" }),
        new("knight_v", Carry, "knight v", "Never fall off the Knight V", "Crashes, jumps and hits do not throw you off.", new[] { "knight_v" }),
        new("knight_bag", Carry, "knight v in the inventory", "Knight V in the inventory", "With it in your hands, one button stores it. Click it in the inventory to take it out.", new[] { "knight_v_in_inventory" }, Buttons: new[] { "knight_store" }),
        new("gyrocopter", Carry, "gyrocopter", "Gyrocopter", "A small aircraft for two. Its blueprint lies next to the chainsaw in the Entertainment bunker, then it is the last page of the building book. Give full power, let it roll, then pull back a little. Duct Tape repairs it.", new[] { "gyrocopter" }, Buttons: new[] { "gyro_seat", "gyro_up", "gyro_down", "gyro_out", "gyro_repair", "gyro_away" }),
        new("river_logs", Carry, "river logs", "Rivers carry your logs", "Throw logs into a river and it takes them down at a good pace.", new[] { "river_logs" }),

        new("map_marks", Team, "map", "Draw on the map", "Open the GPS map big, place symbols, write and draw. Everybody sees it, and it stays in the world.", new[] { "map_marks" }, Buttons: new[] { "map_key" }),
        new("pings", Team, "pings", "Show a place", "Look somewhere and press: everybody has it on the map for a minute. Looking at your feet or the sky means \"come here\", on the ground it means \"help\".", new[] { "pings" }, Buttons: new[] { "ping" }),
        new("team", Team, "team", "Your friends at the top left", "Health, distance and direction, and who is hungry, thirsty or down.", Own: new[] { "team_panel" }),
        new("share_places", Team, "catch up", "Found places are for everybody", "A cave, bunker or camp that one of you finds is on the map of all.", new[] { "share_places" }),
        new("catch_up", Team, "catch up", "Help for newcomers", "Who joins later gets a small kit and some strength, and can go to a friend at once.", new[] { "catch_up" }, Buttons: new[] { "go_to_friend" }),

        new("save_all", Saves, "save for everyone", "One save for everybody", "When the host saves, every player is saved too. All of you see who is missing.", new[] { "save_for_everyone" }),
        new("guest_saves", Saves, "save for everyone", "Guests can save the world", "It goes into a save slot of its own with \"(shared)\" in its name.", new[] { "save_for_everyone", "guests_save_world" }),
        new("deaths_tools", Saves, "kinder deaths", "Dying costs less", "Weapons, tools and clothes stay with you. Food, materials and ammunition lie in your backpack where you died.", new[] { "deaths_tools" }),
        new("deaths_all", Saves, "kinder deaths", "Dying costs nothing", "Everything you carry stays with you.", new[] { "deaths_all" }),
        new("down_time", Saves, "kinder deaths", "More time to help a friend up", "Players lie on the ground longer before they wake up somewhere else.", new[] { "down_time" }),
        new("backpack", Saves, "kinder deaths", "Backpacks on the map", "One that was left behind is on everybody's map until its owner picks it up.", new[] { "backpack_on_map", "!deaths_all" }),
        new("backups", Saves, "save backups", "Backups of your worlds", "Old copies are kept on your PC. In the main menu, under MODS, \"Bring back a world\" makes a new save out of one.", Own: new[] { "backups" }),

        new("flashlight", Look, "flashlight", "Better flashlight", "Wider, brighter and further. You can set each of them in the settings.", Own: new[] { "flashlight" }),
        new("buildings", Look, "view distance", "Buildings from further away", "You see what players built from further away.", Own: new[] { "building_distance" }),
        new("world", Look, "view distance", "Trees and rocks from further away", "They keep their full look further away. This costs frames.", Own: new[] { "world_distance" }),
        new("solar", Look, "solar panel sound", "Quieter solar panels", "Their hum is much quieter. No other sound changes.", Own: new[] { "solar_panel_sound" }),
        new("character", Look, null, "Choose who you are", "In the main menu under CHARACTER, before you start or join a world."),
        new("report", Look, null, "Something went wrong?", "Save a small report and send it to whoever gave you the mod. It is in UserData/ExpandedCore/reports and holds no names.", Buttons: new[] { "report" }),
    };

    /// <summary>On the host: the features that nobody in this game has, for everybody's page.</summary>
    /// <param name="has">Whether a setting is on.</param>
    /// <param name="runs">Whether a part of the mod runs.</param>
    public static string OffHere(Func<string, bool> has, Func<string, bool> runs) =>
        string.Join(',', All.Where(e => e.Host != null && !(Runs(e, runs) && Meets(e.Host, has))).Select(e => e.Id));

    /// <param name="offAtHost">What <see cref="OffHere"/> said on the host. Null on the host itself, in the main menu and until it has come.</param>
    public static List<HelpEntry> Shown(Func<string, bool> has, Func<string, bool> runs, string offAtHost, bool isGuest)
    {
        var off = isGuest ? (offAtHost ?? "").Split(',').ToHashSet() : null;
        return All.Where(e => Runs(e, runs) && Meets(e.Own, has) && (off == null ? Meets(e.Host, has) : !off.Contains(e.Id))).ToList();
    }

    /// <summary>
    /// The page as rows of texts, because the menus are a mod of their own and know none of our types:
    /// "group" name / "entry" title, text / "button" what, key, button on a gamepad (empty when there is none).
    /// </summary>
    public static List<string[]> Rows(IReadOnlyList<HelpEntry> shown, Func<Control, (string Key, string Pad)> textOf)
    {
        var rows = new List<string[]> { new[] { "group", KeysGroup } };
        var ids = shown.SelectMany(e => e.Buttons ?? Array.Empty<string>()).ToHashSet();
        ids.Add("help");
        foreach (var control in Controls.All.Where(c => ids.Contains(c.Id)))
            Button(control);
        foreach (var group in Groups.Skip(1))
        {
            var entries = shown.Where(e => e.Group == group).ToList();
            if (entries.Count == 0)
                continue;
            rows.Add(new[] { "group", group });
            foreach (var entry in entries)
            {
                rows.Add(new[] { "entry", entry.Title, entry.Text });
                foreach (var id in entry.Buttons ?? Array.Empty<string>())
                    Button(Controls.Find(id));
            }
        }

        return rows;

        void Button(Control control)
        {
            var (key, pad) = textOf(control);
            rows.Add(new[] { "button", control.What, key ?? "", pad ?? "" });
        }
    }

    /// <summary>What a setting's value means: off, or as in the game, is off.</summary>
    public static bool IsOn(object value) => value switch
    {
        bool on => on,
        int times => times > 1,
        string choice => choice is not ("" or "Off" or "Game" or "AsInGame" or "AsInTheGame"),
        _ => false,
    };

    private static bool Runs(HelpEntry entry, Func<string, bool> runs) => entry.Part == null || runs(entry.Part);

    /// <summary>A "!" in front: this one has to be off.</summary>
    private static bool Meets(string[] settings, Func<string, bool> has) => settings == null || settings.All(s => s[0] == '!' ? !has(s[1..]) : has(s));
}
