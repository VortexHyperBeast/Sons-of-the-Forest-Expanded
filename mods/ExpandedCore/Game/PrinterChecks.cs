using Sons.Crafting.Structures;
using Sons.Electricity;
using Sons.Gameplay;
using Sons.Weapon;
using TheForest;
using TheForest.Utils;
using UnityEngine;
using GridWire = Sons.Electricity.Wire;

namespace ExpandedCore;

/// <summary>
/// Printers without hands, for "core printers X" of the test console. Everything goes through the game's own calls as far as possible,
/// on the guest too. "bunker" is the nearest one of the game, "home" the nearest one that was built.
/// </summary>
internal static class PrinterChecks
{
    private const string Usage = "FAIL printers status, ready, page open/closed, goto bunker/home/start, resin, print, printing, done, printed, waits (bunker/home), take, own parts/laptop/paper N, " +
        "collect, place, plans N, build, homes N, wire, unwire, power on/off, linked N, break/laptop/gone/back (bunker/home), loose N, saved, on/off";
    private const float Ahead = 3f;
    private const float Beside = 1.5f;
    private const float FarFromBunkers = 70f;
    private const float PanelReach = 30f;
    private const float PanelBeside = 3f;
    private const float CollectFrom = 12f;

    private static float _resinBefore;
    private static Vector3? _start;

    public static string Run(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var what = words.FirstOrDefault() ?? "status";
        var which = words.Skip(1).FirstOrDefault() ?? "";
        if (what is "on" or "off")
            return Switch(what == "on");
        if (!LocalPlayer.IsInWorld)
            return "FAIL the player is not in a world";
        if (what == "status")
            return Status();
        if (!Printers.Registered)
            return "FAIL printers are not ready";
        return what switch
        {
            "ready" => Judge(BunkerPrinters.Stations.Count > 0 && PrinterPaper.Known, $"{BunkerPrinters.Stations.Count} in bunkers, blueprint {(PrinterPaper.Known ? "offered" : "not offered")}"),
            "page" => Page(which == "open"),
            "goto" => GoTo(which),
            "resin" => Resin(which),
            "print" => Print(which),
            "printing" => With(which, (p, _) => Judge(p.IsPrinting && !p.IsPaused, Describe(p))),
            "waits" => With(which, (p, _) => Judge(p.IsPrinting && p.IsPaused, Describe(p))),
            "printed" => With(which, (p, _) => Judge(p.HasCompletedPrintsOnTheBed && _resinBefore - p.CurrentResinVolume is > 98f and < 102f, $"{Describe(p)}, used {_resinBefore - p.CurrentResinVolume:0} ml")),
            "done" => With(which, (p, _) => Judge(p.HasCompletedPrintsOnTheBed, Describe(p))),
            "take" => With(which, (p, _) => Take(p)),
            "own" => Own(which, words),
            "collect" => Collect(),
            "place" => Place(),
            "plans" => Count(which, PrinterPlans.Placed().Count, "unfinished blueprints"),
            "build" => Build(),
            "homes" => Count(which, HomePrinters.All.Count(h => h.Structure && h.Device), "rebuilt and with their device"),
            "wire" => Connect(),
            "unwire" => Unwire(),
            "power" => Power(which == "on"),
            "linked" => Count(which, HomePrinters.All.Where(h => h.Laptop).Sum(h => h.Printers.Count), "printers on laptops"),
            "break" => Break(which, false),
            "laptop" => Break(which, true),
            "gone" => Shown(false),
            "back" => Shown(true),
            "saved" => Saved(),
            "loose" => Count(which, HomePrinters.LooseItems, "things on the ground"),
            _ => Usage,
        };
    }

    private static string Judge(bool good, string text) => $"{(good ? "PASS" : "FAIL")} {text}";

    private static string Count(string wanted, int count, string what) => int.TryParse(wanted, out var number)
        ? Judge(number == count, $"{count} {what}, wanted {number}")
        : $"INFO {count} {what}";

    private static string Switch(bool on)
    {
        if (BoltNetwork.isClient)
            return "FAIL the host's setting counts";
        Settings.HomePrinters.Value = on;
        return $"PASS printers {(on ? "on" : "off")}";
    }

    private static string Status()
    {
        var homes = HomePrinters.All.Select(h => $"{(h.Saved.IsLaptop ? "laptop" : "printer")} power {(h.HasPower ? "on" : "off")}{(h.Device ? "" : ", no device")}{(h.Disturbed ? ", disturbed" : "")}{(h.Printer ? ", " + Describe(h.Printer) : "")}");
        var near = BunkerPrinters.Stations.Count == 0 ? "" : $", nearest {BunkerPrinters.Stations.Min(s => Vector3.Distance(s.Printer.transform.position, Here)):0} m";
        return $"INFO {(Printers.Registered ? "ready" : "NOT ready")}, {BunkerPrinters.Stations.Count} in bunkers{near}, page {(PrinterPaper.PageIsOpen ? "open" : "closed")}, " +
               $"{HomePrinters.All.Count} rebuilt [{string.Join("; ", homes)}], {HomePrinters.LooseItems} loose";
    }

    private static string Describe(Resin3dPrinter p) => FormattableString.Invariant(
        $"{(p.IsPrinting ? p.IsPaused ? "waiting" : "printing" : p.HasCompletedPrintsOnTheBed ? "finished" : "free")} {p._timeInCurrentPrintJob:0} s, resin {p.CurrentResinVolume:0} of {p.MaxResinVolume:0} ml");

    private static Vector3 Here => LocalPlayer.Transform.position;

    private static string With(string which, Func<Resin3dPrinter, Resin3dPrinterLaptop, string> work)
    {
        if (which == "home")
        {
            var home = HomePrinters.All.Where(h => h.Laptop && h.Structure).MinBy(h => Vector3.Distance(h.Position, Here));
            var printer = home?.Laptop._connectedPrinter;
            if (home == null)
                return "FAIL no laptop was built";
            return printer ? work(printer, home.Laptop) : "FAIL the laptop has no printer";
        }

        var station = Nearest();
        return station == null ? "FAIL no printer in a bunker is known" : work(station.Printer, station.Laptop);
    }

    private static BunkerPrinters.Station Nearest() => BunkerPrinters.Stations.Where(s => s.IsThere).MinBy(s => Vector3.Distance(s.Printer.transform.position, Here));

    /// <summary>Asks the game's book itself. Creative mode may not know it either.</summary>
    private static string Page(bool open)
    {
        var seen = new List<bool>();
        foreach (var laptop in new[] { false, true })
        {
            foreach (var creative in new[] { false, true })
                seen.Add(BlueprintBookController.CheckPageIsDiscovered(PrinterPlans.Recipe(laptop), creative, out _));
        }

        return Judge(seen.All(s => s == open) && PrinterPaper.PageIsOpen == open,
            $"page {(PrinterPaper.PageIsOpen ? "open" : "closed")}, in the book: printer {seen[0]}, in creative mode {seen[1]}, laptop {seen[2]}, in creative mode {seen[3]}");
    }

    private static string GoTo(string which)
    {
        if (which == "start")
        {
            if (_start is not { } start)
                return "FAIL no place far from the bunkers is known: goto bunker has to begin more than 70 m away";
            PlayerTeleportUtil.GotoPosition(start);
            return Judge(BunkerPrinters.Stations.Where(s => s.IsThere).All(s => Vector3.Distance(s.Printer.transform.position, start) > FarFromBunkers), "going back to where the player came from");
        }

        Vector3? place = which == "home" ? HomePrinters.All.FirstOrDefault(h => h.Structure)?.Position : Nearest()?.Printer.transform.position;
        if (place == null)
            return "FAIL nothing to go to";
        // The way back: only that far away the bunker gets its printer again.
        if (which != "home" && Vector3.Distance(place.Value, Here) > FarFromBunkers)
            _start = Here + Vector3.up * 0.5f;
        // Not into it.
        PlayerTeleportUtil.GotoPosition(place.Value + Vector3.up * 0.5f + (which == "home" ? Vector3.back * 2f : Vector3.zero));
        return FormattableString.Invariant($"PASS going to {place.Value.x:0} {place.Value.y:0} {place.Value.z:0}");
    }

    private static string Resin(string which) => With(which, (printer, _) =>
    {
        printer.RefillResin(Mathf.CeilToInt(printer.MaxResinVolume - printer.CurrentResinVolume), true);
        return $"PASS asked for a full tank: {Describe(printer)}";
    });

    /// <summary>What the keys at the laptop do.</summary>
    private static string Print(string which) => With(which, (printer, laptop) =>
    {
        if (printer.IsPrinting || printer.HasCompletedPrintsOnTheBed)
            return $"FAIL busy: {Describe(printer)}";
        var at = -1;
        var offers = laptop._availableBlueprints;
        for (var i = 0; i < offers.Count; i++)
        {
            if (offers[i] && offers[i].Id == PrinterPaper.Job)
                at = i;
        }

        if (at < 0)
            return "FAIL the laptop does not offer the blueprint";
        if (offers[at].RequiredResin != PrinterPaper.Resin)
            return $"FAIL it costs {offers[at].RequiredResin} ml";
        _resinBefore = printer.CurrentResinVolume;
        if (BoltNetwork.isClient)
        {
            // Local at once, and the host is told, as with the key.
            laptop._currentBlueprintIndex = at;
            laptop.DisplayBlueprintDetails();
            var choice = Resin3dPrinterSetRecipeIdEvent.Create(Bolt.GlobalTargets.OnlyServer);
            choice.Target = laptop.GetComponent<BoltEntity>();
            choice.RecipeId = PrinterPaper.Job;
            choice.Send();
        }
        else
        {
            laptop.SetCurrentBlueprintIdRemotely(PrinterPaper.Job);
            if (laptop._currentBlueprintIndex != at)
                return $"FAIL the laptop shows offer {laptop._currentBlueprintIndex} instead of {at}";
        }

        // Not "default": this struct of the game is a class for us, so that would be null.
        laptop.OnStart3dPrintJob(new UnityEngine.InputSystem.InputAction.CallbackContext());
        return $"PASS started for {offers[at].RequiredResin} ml: {Describe(printer)}";
    });

    private static string Take(Resin3dPrinter printer)
    {
        var before = Amount(PrinterItems.Paper);
        foreach (var print in printer._printedItemGameObjects.ToArray())
        {
            var pickup = print ? print.GetComponentInChildren<PickUp>() : null;
            if (!pickup || pickup._itemId != PrinterItems.Paper)
                continue;
            pickup.Collect();
            return $"PASS taken, had {before}, now {Amount(PrinterItems.Paper)}";
        }

        return $"FAIL no blueprint on the plate: {Describe(printer)}";
    }

    private static int Amount(int item) => LocalPlayer.Inventory.AmountOf(item, true, false);

    private static string Own(string which, string[] words)
    {
        var item = which switch { "parts" => PrinterItems.Parts, "laptop" => PrinterItems.Laptop, _ => PrinterItems.Paper };
        return Count(words.Length > 2 ? words[2] : "", Amount(item), $"{which} in the inventory");
    }

    /// <summary>What lies near, as if walked over and picked up.</summary>
    private static string Collect()
    {
        var found = 0;
        foreach (var pickup in UnityEngine.Object.FindObjectsOfType<PickUp>())
        {
            if (pickup._itemId is not (PrinterItems.Parts or PrinterItems.Laptop or PrinterItems.Paper) || Vector3.Distance(pickup.transform.position, Here) > CollectFrom)
                continue;
            pickup.Collect();
            found++;
        }

        return Judge(found > 0, $"{found} picked up; now {Amount(PrinterItems.Parts)} parts, {Amount(PrinterItems.Laptop)} laptops, {Amount(PrinterItems.Paper)} blueprints");
    }

    private static Vector3 Ground(Vector3 place) =>
        Physics.Raycast(place + Vector3.up * 3f, Vector3.down, out var hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point : place;

    private static void PlaceOne(StructureRecipe recipe, Vector3 offset)
    {
        var place = Ground(Here + LocalPlayer.Transform.TransformDirection(offset));
        StructureCraftingSystem._instance.PlaceStructureNode(recipe, place, Quaternion.Euler(0f, LocalPlayer.Transform.eulerAngles.y, 0f), false, default, false, false, null);
    }

    private static string Place()
    {
        if (!PrinterPaper.PageIsOpen)
            return "FAIL the page is closed";
        PlaceOne(PrinterPlans.Recipe(false), new Vector3(-Beside / 2f, 0f, Ahead));
        PlaceOne(PrinterPlans.Recipe(true), new Vector3(Beside / 2f, 0f, Ahead));
        return "PASS both placed";
    }

    /// <summary>Puts in what is missing, one by one. The things themselves are taken from the player as when building by hand.</summary>
    private static string Build()
    {
        var added = 0;
        var nodes = PrinterPlans.Placed();
        foreach (var node in nodes)
        {
            _ = node.StructureCraftingSystem;
            for (var i = 0; i < 20 && node && !node.IsStructureComplete(); i++)
            {
                var item = node.GetNextRequiredIngredientId();
                if (item <= 0 || Amount(item) == 0)
                    return $"FAIL item {item} is missing after {added}";
                var before = Amount(item);
                if (!node.TryAddIngredient(item, 1, true))
                    return $"FAIL item {item} was refused after {added}";
                if (Amount(item) == before)
                    LocalPlayer.Inventory.RemoveItem(item, 1, false, true);
                added++;
            }
        }

        return Judge(added > 0, $"{added} things put into {nodes.Count} blueprints");
    }

    /// <summary>The first call builds solar panels, the next ones connect everything near. On a guest only the second.</summary>
    private static string Connect()
    {
        var panels = UnityEngine.Object.FindObjectsOfType<SolarPanel>().Select(p => p.GetComponentInParent<GridWire>() ?? p.GetComponentInChildren<GridWire>())
            .Where(w => w && Vector3.Distance(w.transform.position, Here) < PanelReach).ToList();
        if (panels.Count == 0)
        {
            if (BoltNetwork.isClient)
                return "FAIL the host has built no solar panel";
            // Not a blueprint: the game puts up a panel like a log.
            var found = UnityEngine.Object.FindObjectsOfType<SolarPanel>().Count(p => Vector3.Distance(p.transform.position, Here) < PanelReach);
            if (found > 0)
                return $"FAIL {found} solar panels near, but none has a hook for wires";
            var (left, right) = (SolarSound.Place(-PanelBeside), SolarSound.Place(PanelBeside));
            return left.StartsWith("PASS") && right.StartsWith("PASS") ? "PASS two solar panels, call again to connect" : $"{(left.StartsWith("PASS") ? right : left)}";
        }

        var hooks = HomePrinters.All.Where(h => h.Structure && h.Wire).Select(h => h.Wire).ToList();
        if (hooks.Count == 0)
            return "FAIL nothing was built";
        foreach (var other in hooks.Skip(1).Concat(panels).Where(w => !hooks[0].IsConnectedWithWire(w)))
            hooks[0].ConnectWith(other);
        return $"PASS {hooks.Count} devices and {panels.Count} solar panels on one wire";
    }

    private static string Unwire()
    {
        var count = 0;
        foreach (var home in HomePrinters.All.Where(h => h.Structure && h.Wire))
        {
            foreach (var other in home.Wire._connectedWires.ToArray())
            {
                if (other.TryCast<GridWire>() is not { } wire)
                    continue;
                home.Wire.DisconnectWire(wire);
                count++;
            }
        }

        return Judge(count > 0, $"{count} wires taken off");
    }

    private static string Power(bool on)
    {
        var homes = HomePrinters.All.Where(h => h.Structure).ToList();
        return Judge(homes.Count > 0 && homes.All(h => h.HasPower == on && h.On == on), $"{homes.Count(h => h.HasPower)} of {homes.Count} have power, {homes.Count(h => h.On == true)} are switched on");
    }

    private static string Break(string which, bool laptop)
    {
        if (which == "home")
        {
            var home = HomePrinters.All.FirstOrDefault(h => h.Structure && h.Saved.IsLaptop == laptop);
            if (home == null)
                return "FAIL none was built";
            home.Structure.GetComponent<ScrewStructureDestruction>().DestroyStructure();
            return "PASS destroyed";
        }

        if (Nearest() is not { } station)
            return "FAIL no printer in a bunker is known";
        var busy = station.Busy;
        BunkerPrinters.HasBroken(station, laptop);
        return $"PASS hit until it broke{(busy ? ", but it is busy" : "")}{(BoltNetwork.isClient ? ", the host was asked" : "")}";
    }

    /// <summary>What would be written into the world now, read again.</summary>
    private static string Saved()
    {
        var text = HomePrinters.Save().Write();
        var book = PrinterBook.Read(text);
        return Judge(book.Write() == text && book.Devices.Count == HomePrinters.All.Count && book.Items.Count == HomePrinters.LooseItems,
            FormattableString.Invariant($"{book.Devices.Count} rebuilt with {book.Devices.Sum(d => d.Resin):0} ml, {book.Items.Count} loose, {book.Plans.Count} unfinished"));
    }

    private static string Shown(bool wanted)
    {
        if (BunkerPrinters.Stations.Count == 0)
            return "FAIL no printer in a bunker is known";
        var gone = BunkerPrinters.Stations.Sum(s => (BunkerPrinters.IsShown(s.Printer) ? 0 : 1) + (BunkerPrinters.IsShown(s.Laptop) ? 0 : 1));
        return Judge(wanted == (gone == 0), $"{gone} printers and laptops are gone from bunkers");
    }
}
