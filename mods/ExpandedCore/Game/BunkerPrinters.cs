using Sons.Weapon;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// The printers the game has in its bunkers. Hit until it breaks, one leaves its parts, and its laptop can be taken.
/// Both are back when all players are far away, so nobody can end up without a printer. The host decides, guests ask.
/// </summary>
internal static class BunkerPrinters
{
    internal sealed class Station
    {
        public Resin3dPrinter Printer;
        public Resin3dPrinterLaptop Laptop;
        public bool IsThere => Printer && Laptop;
        public Spot Place => HomePrinters.SpotOf(Printer.transform);
        public bool Busy => Printer.IsPrinting || Printer.HasCompletedPrintsOnTheBed;
    }

    private const string SharedName = "printers";
    private const string BreakRequest = "break";
    private const string TakeRequest = "take";
    private const float SameStation = 1f;
    private const float BackAfter = 60f; // Metres from the nearest player.
    private const float AskFrom = 15f; // Metres. A guest further away cannot have hit it.
    private const float PrinterHolds = 36f; // Damage, three hits with an axe.
    private const float LaptopHolds = 1f;

    // Taken from the moments the game starts one: looking through all things of the game costs about 150 ms.
    private static readonly List<Resin3dPrinter> Printers = new();
    private static readonly List<Resin3dPrinterLaptop> Laptops = new();
    private static readonly Dictionary<IntPtr, List<Component>> Hidden = new();
    private static bool _new;
    private static string _applied;

    public static List<Station> Stations { get; } = new();
    public static IReadOnlyList<Resin3dPrinter> KnownPrinters => Printers;
    public static IReadOnlyList<Resin3dPrinterLaptop> KnownLaptops => Laptops;

    public static void Reset()
    {
        Printers.Clear();
        Laptops.Clear();
        Hidden.Clear();
        Stations.Clear();
        _new = false;
        _applied = null;
    }

    public static void Seen(Resin3dPrinter printer)
    {
        if (!printer || !printer.gameObject.scene.IsValid() || printer.transform.parent == PrinterItems.Holder || Printers.Any(p => p.Pointer == printer.Pointer))
            return;
        Printers.Add(printer);
        _new = true;
    }

    public static void Seen(Resin3dPrinterLaptop laptop)
    {
        if (!laptop || !laptop.gameObject.scene.IsValid() || laptop.transform.parent == PrinterItems.Holder)
            return;
        PrinterPaper.Offer(laptop);
        if (Laptops.Any(l => l.Pointer == laptop.Pointer))
            return;
        Laptops.Add(laptop);
        _new = true;
    }

    /// <summary>On guests the printers are copies that come from the host, at any time.</summary>
    public static void Refresh()
    {
        Stations.RemoveAll(s => !s.IsThere);
        if (!_new)
            return;
        _new = false;
        Printers.RemoveAll(p => !p);
        Laptops.RemoveAll(l => !l);
        foreach (var printer in Printers)
        {
            if (!printer._connectedLaptop)
            {
                // A guest's copy gets its laptop a little later.
                _new |= !HomePrinters.IsHome(printer);
                continue;
            }

            if (HomePrinters.IsHome(printer) || Stations.Any(s => s.Printer.Pointer == printer.Pointer))
                continue;
            var station = new Station { Printer = printer, Laptop = printer._connectedLaptop };
            Stations.Add(station);
            Seen(station.Laptop);
            MakeBreakable(station.Printer, false, PrinterHolds, () => HasBroken(station, false));
            MakeBreakable(station.Laptop, true, LaptopHolds, () => HasBroken(station, true));
            _applied = null;
        }
    }

    private static void MakeBreakable(Component device, bool laptop, float holds, Action broken)
    {
        var collider = device.GetComponentsInChildren<Collider>(true).First(c => !c.isTrigger);
        var node = collider.GetComponent<DamageNode>();
        if (!node)
            node = collider.gameObject.AddComponent<DamageNode>();
        node._collider = collider;
        node._autoFindCollider = false;
        node.SetUseBreak(true);
        node.SetBreakAmount(holds);
        node.RepairBreak();
        node.RegisterImpactCallback((Action<IImpactSender, IImpactData>)((_, _) => PrinterSounds.Hit(laptop, collider)));
        node.RegisterBreakCallback((Action<IBreakSender, IImpactData>)((_, _) => broken()));
    }

    private static void Repair(Component device) => device.GetComponentInChildren<DamageNode>(true).RepairBreak();

    internal static void HasBroken(Station station, bool laptop)
    {
        if (!station.IsThere)
            return;
        // Nobody may lose a print or the resin for it.
        if (!Settings.PrintersOn || station.Busy)
        {
            Repair(laptop ? station.Laptop : station.Printer);
            return;
        }

        if (BoltNetwork.isClient)
        {
            Repair(laptop ? station.Laptop : station.Printer);
            Session.Ask(HomePrinters.RequestName, PrinterBook.WriteRequest(laptop ? TakeRequest : BreakRequest, station.Place));
            return;
        }

        Break(station, laptop);
    }

    /// <summary>Only on the host. True when the guest's request was one for a bunker.</summary>
    public static bool Answer(string what, Spot[] places)
    {
        if (what is not (BreakRequest or TakeRequest))
            return false;
        var station = Stations.FirstOrDefault(s => s.IsThere && s.Place.Near(places[0], SameStation));
        if (station != null && !station.Busy && Settings.PrintersOn && NearestPlayer(station.Printer.transform.position) < AskFrom)
            Break(station, what == TakeRequest);
        return true;
    }

    internal static void Break(Station station, bool laptop)
    {
        Component device = laptop ? station.Laptop : station.Printer;
        if (!IsShown(device))
            return;
        Show(device, laptop, false);
        HomePrinters.Drop(laptop ? PrinterItems.Laptop : PrinterItems.Parts, device.transform.position + Vector3.up * 0.4f);
        CoreLog.Info($"printers: {(laptop ? "a laptop was taken" : "a printer was broken")} in a bunker");
        Publish();
    }

    /// <summary>About once a second.</summary>
    public static void Update()
    {
        Refresh();
        if (BoltNetwork.isClient)
        {
            var text = Session.State.Get(SharedName) ?? "";
            if (text != _applied)
                Apply(text);
            return;
        }

        foreach (var station in Stations)
        {
            if ((IsShown(station.Printer) && IsShown(station.Laptop)) || NearestPlayer(station.Printer.transform.position) < BackAfter)
                continue;
            Show(station.Printer, false, true);
            Show(station.Laptop, true, true);
        }

        Publish();
    }

    private static void Publish() => Session.State.Set(SharedName, PrinterBook.WriteBroken(Stations
        .Where(s => s.IsThere && !(IsShown(s.Printer) && IsShown(s.Laptop))).Select(s => new Broken(s.Place, !IsShown(s.Printer), !IsShown(s.Laptop)))));

    private static void Apply(string text)
    {
        _applied = text;
        var broken = PrinterBook.ReadBroken(text);
        foreach (var station in Stations)
        {
            var state = broken.FirstOrDefault(b => b.Place.Near(station.Place, SameStation));
            Show(station.Printer, false, !state.PrinterGone);
            Show(station.Laptop, true, !state.LaptopGone);
        }
    }

    internal static bool IsShown(Component device) => !Hidden.ContainsKey(device.gameObject.Pointer);

    /// <summary>Switching one off would take it out of the network for good, so it only cannot be seen, touched or used.</summary>
    private static void Show(Component device, bool laptop, bool on)
    {
        if (IsShown(device) == on)
            return;
        var thing = device.gameObject;
        foreach (var part in thing.GetComponentsInChildren<Renderer>(true))
            part.forceRenderingOff = !on;
        if (on)
        {
            Repair(device);
            Hidden.Remove(thing.Pointer, out var off);
            foreach (var part in off.Where(p => p))
                Enable(part, true);
            return;
        }

        HomePrinters.Leave(device);
        PrinterSounds.Broken(laptop, device.transform.position);
        var parts = new List<Component>();
        parts.AddRange(thing.GetComponentsInChildren<Collider>(true).Where(c => c.enabled));
        parts.AddRange(thing.GetComponentsInChildren<Canvas>(true).Where(c => c.enabled));
        parts.AddRange(thing.GetComponentsInChildren<Light>(true).Where(l => l.enabled));
        foreach (var part in parts)
            Enable(part, false);
        Hidden[thing.Pointer] = parts;
    }

    private static void Enable(Component part, bool on)
    {
        if (part.TryCast<Collider>() is { } collider)
            collider.enabled = on;
        else if (part.TryCast<Behaviour>() is { } behaviour)
            behaviour.enabled = on;
    }

    public static float NearestPlayer(Vector3 place)
    {
        var nearest = LocalPlayer.Transform ? Vector3.Distance(place, LocalPlayer.Transform.position) : float.MaxValue;
        if (!BoltNetwork.isRunning || !PlayerTracker.Instance)
            return nearest;
        foreach (var player in PlayerTracker.Instance.AllPlayers)
        {
            if (player)
                nearest = Mathf.Min(nearest, Vector3.Distance(place, player.transform.position));
        }

        return nearest;
    }
}
