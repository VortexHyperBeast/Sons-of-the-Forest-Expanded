using Sons.Ai.Vail;
using Sons.Characters;
using Sons.Gameplay.GameSetup;
using Sons.Save;
using SotfExpanded.Shared;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Checks that the mod does on itself. The test console calls Run with the words after "core"; nothing else does.
/// The answer starts with PASS, FAIL or INFO.
/// </summary>
public static class TestCommands
{
    private const string NoteName = "test-note";
    private const double AverageLimitMs = 0.2;
    /// <summary>Nobody sees a single frame that takes this much longer. Everything over 1 ms still gets a line in the log.</summary>
    private const double WorstLimitMs = 3.0;
    private const int MostLate = 80;

    /// <summary>Why the last host refused this PC, null when none did.</summary>
    public static string LastRefusal { get; set; }

    public static string Run(string line)
    {
        var words = (line ?? "").Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var rest = words.Length > 1 ? words[1].Trim() : "";
        return (words.FirstOrDefault() ?? "") switch
        {
            "status" => $"INFO {Session.Version}, {Session.Describe()}, character log {(Settings.CharacterLogOn ? "on" : "off")}, saves of this world {Worlds.Data.Saves}",
            "ready" => Session.Ready && LocalPlayer.IsInWorld ? $"PASS {Session.Describe()}" : $"FAIL {Session.Describe()}",
            "log" => SetLog(rest),
            "logcheck" => CheckLog(),
            "cost" => Cost(),
            "parts" => CoreMod.Parts.Describe(),
            "costreset" => ResetCost(),
            "report" => $"PASS {Report.Make()}",
            "note" => SetNote(rest),
            "expect" => TestNotes.Expect(rest, Session.State.Get(NoteName)),
            "families" => Families(),
            "anger" => Anger(),
            "format" => Format(),
            "box" => ShowBox(),
            "help" => Help.Test(rest),
            "windows" => PlayerView.Test(rest),
            "turn" => PlayerView.Turn(),
            "block" => Block(),
            "version" => SetVersion(rest),
            "rescue" => RescueOf(rest),
            "guns" => Guns.Test(rest),
            "virginia" => Virginia.Test(rest),
            "kelvin" => Kelvin.Test(rest),
            "kidnap" => Kidnapping.Test(rest),
            "hunters" => Hunters.Test(rest),
            "scouts" => Scouts.Test(rest),
            "cannibals" => Cannibals.Test(rest),
            "tribes" => Tribes.Test(rest),
            "peace" => Peace.Test(rest),
            "trade" => Trading.Test(rest),
            "events" => IslandEvents.Test(rest),
            "repair" => Repairs.Test(rest),
            "traps" => Traps.Test(rest),
            "map" => MapMarks.Test(rest),
            "carts" => Carts.Test(rest),
            "knightv" => KnightV.Test(rest),
            "logs" => Logs.Test(rest),
            "flashlight" => Flashlight.Test(rest),
            "goggles" => Goggles.Test(rest),
            "torch" => Torch.Test(rest),
            "knightbag" => KnightBag.Test(rest),
            "hands" => Hands.Test(rest),
            "dive" => DiveGear.Test(rest),
            "ice" => Ice.Test(rest),
            "solar" => SolarSound.Test(rest),
            "view" => ViewDistance.Test(rest),
            "river" => RiverLogs.Test(rest),
            "printers" => PrinterChecks.Run(rest),
            "gyro" => Gyros.Test(rest),
            "ak" => Ak.Test(rest),
            "mutants" => Mutants.Test(rest),
            "ziplines" => Ziplines.Test(rest),
            "walks" => Creatures.Test(rest),
            "bears" => Bears.Test(rest),
            "save" => SaveForAll.Test(rest),
            "storage" => StorageCraft.Test(rest),
            "team" => Team.Test(rest),
            "pings" => Pings.Test(rest),
            "carry" => CarryMore.Test(rest),
            "deaths" => KinderDeaths.Test(rest),
            "backups" => SaveBackups.Test(rest),
            "catchup" => CatchUp.Test(rest),
            "allow" => SetAllow(rest),
            "items" => Items(rest),
            _ => "FAIL core status, ready, parts, help [has X, hasnot X, open, close, shown, group X, scroll X], log on, log off, logcheck, cost, costreset, report, note X, expect X, families, anger, format, box, block, version X, rescue kelvin, rescue forget kelvin, rescue look kelvin, rescue quiet kelvin, rescue watch on, guns watch, virginia status, kelvin status, kidnap status, hunters status, scouts status, cannibals status, tribes status, peace status, trade status, repair status, traps status, map status, carts status, knightv status, knightv on, knightv off, knightv walking, logs status, flashlight status, goggles status, torch status, hands status, knightbag status, ice status, solar report, items status, items limit 3x, items rest off, printers status, gyro status, mutants status, ziplines status, walks status, bears status, save status, storage status, team status, pings status, carry status, deaths status, backups status, catchup status, allow on, allow off",
        };
    }

    /// <summary>The note comes back with the world, and guests get it again.</summary>
    internal static void Loaded()
    {
        if (Worlds.Data.Parts.TryGetValue(NoteName, out var note))
            Session.State.Set(NoteName, note);
    }

    private const string TrackedName = "test-track";
    private static readonly TestCost ConsoleCost = new();
    private static bool _costShown;

    /// <summary>What the mod last told this character. For the tracking of the test console.</summary>
    public static string OrderOf(IntPtr actor) => Orders.Of(actor);

    public static void FollowOrders(bool on)
    {
        if (on != Orders.Followed)
            Orders.Follow(on);
    }

    /// <summary>Shows the time of the test console in "core cost", as a line of its own.</summary>
    public static void ConsoleTook(long ticks)
    {
        if (!_costShown)
            CoreMod.Features.Add(ConsoleCost);
        _costShown = true;
        ConsoleCost.Took(ticks);
    }

    /// <summary>The host's names for tracked characters, so that the guest uses the same.</summary>
    public static string Tracked
    {
        get => Session.State.Get(TrackedName) ?? "";
        set => Session.State.Set(TrackedName, value);
    }

    private static string RequireHost()
    {
        if (!LocalPlayer.IsInWorld)
            return "FAIL the player is not in a world";
        return BoltNetwork.isClient ? "FAIL only the host can do this" : null;
    }

    private static string SetLog(string text)
    {
        if (BoltNetwork.isClient)
            return "FAIL the host's setting counts";
        Settings.CharacterLog.Value = text == "on";
        return $"PASS character log {(text == "on" ? "on, on every PC" : "off")}";
    }

    private static string CheckLog()
    {
        var moods = CoreMod.Characters.Moods.Values.ToList();
        var cannibals = moods.Where(m => m.Cannibal).ToList();
        var text = $"{CoreMod.Characters.Passes} passes, {moods.Count} characters near, {cannibals.Count} cannibals, " +
                   $"{cannibals.Count(m => m.Fear >= 0 && m.Anger >= 0)} of them with fear and anger";
        // The numbers do not go over the network, so a guest never has them.
        var complete = BoltNetwork.isClient || cannibals.All(m => m.Fear >= 0 && m.Anger >= 0);
        if (cannibals.Count > 0 && !BoltNetwork.isClient)
            text += FormattableString.Invariant($", highest fear {cannibals.Max(m => m.Fear):0.#}, highest anger {cannibals.Max(m => m.Anger):0.#}");
        return CoreMod.Characters.Passes > 0 && moods.Count > 0 && complete ? $"PASS {text}" : $"FAIL {text}";
    }

    private static string ShowBox()
    {
        Box.Show("Test box", "Close me with the mouse, the console or a gamepad.");
        return "PASS the box is on the screen";
    }

    private static LateCode _late;

    private static string ResetCost()
    {
        CoreMod.Features.ResetCosts();
        _late ??= new LateCode(LongFrameProbe.ThreadNumber());
        _ = _late.Take();
        return "PASS the time per frame is measured from now on";
    }

    private static string Cost()
    {
        var (average, worst, own) = (CoreMod.Features.AverageMs, CoreMod.Features.WorstMs, CoreMod.Features.WorstOwnMs);
        CoreLog.Info("time per frame:\n" + CoreMod.Features.Describe());
        if (_late?.Take() is { Count: > 0 } late)
            CoreLog.Info($"compiled late, the game's and the console's too: {late.Count}: {string.Join(", ", late.Distinct().Take(MostLate))}");
        // Judged like the longest frame: by our own work. What the thread stood still is told, but it is not ours to make faster.
        var averageOwn = CoreMod.Features.AverageOwnMs;
        var good = averageOwn < AverageLimitMs && own < WorstLimitMs;
        return FormattableString.Invariant($"{(good ? "PASS" : "FAIL")} {averageOwn:0.000} ms per frame of its own (limit {AverageLimitMs}), {average:0.000} with stalls, longest of its own {own:0.00} ms (limit {WorstLimitMs}), longest with the game's and Windows' stalls {worst:0.00} ms; {CoreMod.Features.Describe().Replace(Environment.NewLine, "; ")}");
    }

    private static string Items(string rest)
    {
        var words = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var value = words.Length > 1 ? words[1] : "";
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO game's limits: {ItemLimits.Describe()}; chosen: {string.Join(", ", ItemLimitRules.Kinds.Select((name, i) => $"{name} {Settings.ItemLimit(i).Value}"))}; rest {(ItemLimits.Rest ? "on" : "off")}";
            case "limit" when ItemLimitRules.Choices.Contains(value, StringComparer.OrdinalIgnoreCase):
                for (var i = 0; i < ItemLimitRules.Kinds.Length; i++)
                    Settings.ItemLimit(i).Value = ItemLimitRules.Choices.First(c => c.Equals(value, StringComparison.OrdinalIgnoreCase));
                return $"PASS all limits {value}";
            case "rest" when value is "on" or "off":
                ItemLimits.Rest = value == "on";
                return $"PASS rest {value}";
            default:
                return $"FAIL core items status, limit {string.Join("/", ItemLimitRules.Choices)}, rest on, rest off";
        }
    }

    private static string SetNote(string note)
    {
        var problem = RequireHost();
        if (problem != null)
            return problem;
        Worlds.Data.Parts[NoteName] = note;
        Session.State.Set(NoteName, note);
        return "PASS noted in the world and for the guests";
    }

    private static string SetVersion(string version)
    {
        if (BoltNetwork.isRunning || version == "")
            return "FAIL core version X, in the main menu";
        Session.Version = version;
        return $"PASS this PC now says it has version {version}, until the game is closed";
    }

    private static string SetAllow(string text)
    {
        Settings.OnlyAllowed.Value = text == "on";
        return $"PASS only allowed players: {Settings.OnlyAllowed.Value}";
    }

    /// <summary>"kelvin": did the last rescue work? "look kelvin": what the rescue sees now. "quiet kelvin": was it left alone? "forget kelvin": before a new test.</summary>
    private static string RescueOf(string text)
    {
        var problem = RequireHost();
        if (problem != null)
            return problem;
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.FirstOrDefault() == "watch")
        {
            Rescue.Explaining = words.LastOrDefault() == "on";
            return $"PASS every decision of the rescue in core.log: {(Rescue.Explaining ? "on" : "off")}";
        }

        var who = Rescue.Companions.FirstOrDefault(c => c.Name.Equals(words.LastOrDefault(), StringComparison.OrdinalIgnoreCase));
        if (who == null)
            return "FAIL rescue kelvin or rescue virginia";
        if (!Settings.Rescue.Value)
            return "FAIL the rescue is switched off in the settings";
        switch (words.Length > 1 ? words[0] : "")
        {
            case "forget":
                who.Forget();
                return $"PASS the last rescue of {who.Name} is forgotten";
            case "quiet":
                return who.Steps.Count == 0 ? $"PASS {who.Name} was left alone; now {who.Seen}" : $"FAIL {who.Name} was rescued: {string.Join(", ", who.Steps)}";
            case "look":
                return $"INFO {who.Name}: {who.Seen}";
            default:
                return who.Result ?? $"FAIL {who.Name}: {(who.Steps.Count == 0 ? "no rescue" : $"not finished, steps: {string.Join(", ", who.Steps)}")}; now {who.Seen}";
        }
    }

    /// <summary>Is a family of the game a whole tribe, a village or less?</summary>
    private static string Families()
    {
        var problem = RequireHost();
        if (problem != null)
            return problem;
        var world = VailWorldSimulation.Instance();
        var villages = new List<(int Family, string Text)>();
        foreach (var zone in world._vailZoneBases)
        {
            var village = zone == null ? null : zone.TryCast<CannibalVillage>();
            if (village == null)
                continue;
            var family = village.GetFamilyId();
            var center = village.GetCenterPosition();
            villages.Add((family, FormattableString.Invariant($"village \"{village.DisplayName()}\": family {family}, {village.GetPopulation()} living, look {village.GetVariationSubset()}, creepy {village.IsCreepy}, at {center.x:0} {center.y:0} {center.z:0}")));
        }

        var cannibals = new List<(int Family, Vector3 Position)>();
        foreach (var actor in world.GetAllActors())
        {
            if (actor != null && actor.IsLiving() && actor.ClassId == VailActorClassId.Cannibal)
                cannibals.Add((actor.FamilyId, actor.Position()));
        }

        foreach (var (_, text) in villages)
            CoreLog.Info($"families: {text}");
        var families = cannibals.GroupBy(c => c.Family).OrderByDescending(f => f.Count()).ToList();
        foreach (var family in families)
        {
            var middle = family.Aggregate(Vector3.zero, (sum, c) => sum + c.Position) / family.Count();
            var spread = family.Max(c => Vector3.Distance(c.Position, middle));
            CoreLog.Info(FormattableString.Invariant($"families: family {family.Key}: {family.Count()} living around {middle.x:0} {middle.z:0}, up to {spread:0} m apart, village {(villages.Any(v => v.Family == family.Key) ? "yes" : "no")}"));
        }

        var villageFamilies = villages.Where(v => v.Family != 0).GroupBy(v => v.Family).ToList();
        var shared = villageFamilies.Count(g => g.Count() > 1);
        var outside = families.Count(f => villages.All(v => v.Family != f.Key));
        return $"INFO {cannibals.Count} living cannibals in {families.Count} families, largest {(families.Count == 0 ? 0 : families[0].Count())}; {villages.Count} villages with {villageFamilies.Count} families, " +
               $"{shared} families in more than one village, {outside} families without a village. " +
               (shared > 0 ? "A family CAN be a whole tribe" : "A family is ONE village or group, not a whole tribe");
    }

    /// <summary>Asks the game's own formula. Nothing is changed.</summary>
    private static string Anger()
    {
        var problem = RequireHost();
        if (problem != null)
            return problem;
        var world = VailWorldSimulation.Instance();
        float Level(int days, float killed, int seen, int trees) => VailWorldSimulation.GetCannibalAngerLevel(days, killed, seen, trees);
        CoreLog.Info(FormattableString.Invariant($"anger: now {world.GetCannibalAngerLevel():0.###} on day {world.DaysPassed}, killed by players {world.GetCannibalsKilledByPlayerCount():0.#}"));
        foreach (var days in new[] { 0, 5, 20 })
        {
            var kills = string.Join(", ", new[] { 0, 1, 5, 20, 50, 100 }.Select(k => FormattableString.Invariant($"{k}: {Level(days, k, 0, 0):0.###}")));
            CoreLog.Info($"anger: day {days}, by kills {kills}");
        }

        CoreLog.Info(FormattableString.Invariant($"anger: day 5, by times seen in a village 0: {Level(5, 0, 0, 0):0.###}, 10: {Level(5, 0, 10, 0):0.###}; by trees cut 0: {Level(5, 0, 0, 0):0.###}, 100: {Level(5, 0, 0, 100):0.###}, 1000: {Level(5, 0, 0, 1000):0.###}"));
        var raises = Level(5, 50, 0, 0) > Level(5, 0, 0, 0);
        return $"INFO kills {(raises ? "RAISE" : "do NOT raise")} the island's anger; the numbers are in core.log";
    }

    /// <summary>Can the version be read from the saved world, as it is done before loading?</summary>
    private static string Format()
    {
        var id = (int)GameSetupManager.GetSelectedSaveId();
        if (id == 0)
            return "FAIL save this world first";
        var format = SaveFormat.Read(SaveGameManager.GetSaveFolderForId(GameSetupManager.GetSaveGameType(), id));
        return $"{(format == SaveFormat.Current ? "PASS" : "FAIL")} the saved world has format {format}, this mod writes {SaveFormat.Current}";
    }

    /// <summary>Plays a refused world: tries to save over this test world, then goes to the main menu with the message.</summary>
    private static string Block()
    {
        var problem = RequireHost();
        if (problem != null)
            return problem;
        var id = (int)GameSetupManager.GetSelectedSaveId();
        if (id == 0)
            return "FAIL save this world first";
        var type = GameSetupManager.GetSaveGameType();
        var folder = SaveGameManager.GetSaveFolderForId(type, id);
        var before = Stamp(folder);
        BlockedLoad.Block("Test: this world was refused.");
        SaveGameManager.Save(type, "ExpandedBlockTest", id);
        return Stamp(folder) == before
            ? "PASS nothing was saved over the refused world, going back to the main menu"
            : "FAIL the refused world was saved over";
    }

    private static string Stamp(string folder) => string.Join("|", Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
        .OrderBy(f => f, StringComparer.Ordinal).Select(f => $"{f} {new FileInfo(f).Length} {File.GetLastWriteTimeUtc(f).Ticks}"));
}
