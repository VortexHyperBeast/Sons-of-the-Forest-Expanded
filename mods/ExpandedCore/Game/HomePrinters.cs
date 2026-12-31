using HarmonyLib;
using Sons.Crafting.Structures;
using Sons.Electricity;
using Sons.Gameplay;
using Sons.Input;
using SonsSdk;
using SonsSdk.Networking;
using TheForest.Utils;
using UnityEngine;
using GridWire = Sons.Electricity.Wire;

namespace ExpandedCore;

/// <summary>
/// Printers and laptops the players rebuilt. What is built is only a hook for wires; the game's real printer or laptop stands in it,
/// so printing, resin and what other players see are the game's own work. Without power it is dark and a print waits.
/// </summary>
internal static class HomePrinters
{
    internal sealed class Home
    {
        public ElectricDeviceScrewStructure Structure;
        public PowerFlowIndicator Power;
        public GridWire Wire;
        public Resin3dPrinter Printer;
        public Resin3dPrinterLaptop Laptop;
        public HomeDevice Saved;
        public bool? On;
        public bool WaitsForPower;
        public bool Disturbed;
        public List<Home> Printers = new(); // What a laptop is wired to.
        public Component Device => Printer ? Printer : Laptop;
        public Vector3 Position => Structure.transform.position;
        public bool HasPower => TestPower ?? (Power._hasPower && !Power._isOverloaded);
        public bool Busy => PrinterPlate.IsBusy(Printer);
    }

    public const string RequestName = "printer";
    private const string NextRequest = "next";
    private const string HomeName = "ExpandedHome"; // Also keeps the game from mixing up its data with a bunker's printer.
    private const float SamePlace = 0.05f;
    private const float SameDevice = 0.1f;
    private const float Reach = 2.5f;
    private const float FocusFrom = 5.5f;
    private const float MessageSeconds = 3f;

    private static readonly List<Home> Homes = new();
    private static readonly List<(int Item, GameObject Thing)> Loose = new();
    private static readonly Dictionary<int, PrintedItemBlueprint> Jobs = new();
    private static List<HomeDevice> _waiting = new(); // From the save, and not seen in the world yet.
    private static List<LooseItem> _waitingItems = new();
    private static List<HalfBuilt> _waitingPlans = new();
    private static List<HalfBuilt> _toFill = new();
    private static GameObject _printerPrefab;
    private static GameObject _laptopPrefab;
    private static bool _near;
    private static Component _focused;
    private static Home _shown;

    public static IReadOnlyList<Home> All => Homes;
    public static int LooseItems => Loose.Count(l => l.Thing && l.Thing.activeInHierarchy);
    public static int LooseNear(Vector3 place, float metres) => Loose.Count(l => l.Thing && l.Thing.activeInHierarchy && Vector3.Distance(l.Thing.transform.position, place) < metres);

    /// <summary>Only for tests: power on or off without wires. Null = what the wires really bring.</summary>
    public static bool? TestPower { get; set; }

    public static Spot SpotOf(Transform thing) => SpotOf(thing.position);
    private static Spot SpotOf(Vector3 place) => new(place.x, place.y, place.z);
    public static Vector3 VectorOf(Spot place) => new(place.X, place.Y, place.Z);

    /// <summary>True for a rebuilt printer, on every PC and before it is known what it belongs to.</summary>
    public static bool IsHome(Resin3dPrinter printer) => printer._printerName == HomeName;

    public static void Reset()
    {
        Homes.Clear();
        Loose.Clear();
        _waiting = new List<HomeDevice>();
        _waitingItems = new List<LooseItem>();
        _waitingPlans = new List<HalfBuilt>();
        _toFill = new List<HalfBuilt>();
        _near = false;
        _focused = null;
        _shown = null;
        TestPower = null;
    }

    /// <summary>From here on they can be placed, by this PC or by the host.</summary>
    public static (Transform Printer, Transform Laptop) MakeDevices(Resin3dPrinter printer, Resin3dPrinterLaptop laptop)
    {
        if (!_printerPrefab)
        {
            _printerPrefab = UnityEngine.Object.Instantiate(printer.gameObject, PrinterItems.Holder);
            var made = _printerPrefab.GetComponent<Resin3dPrinter>();
            made._printerName = HomeName;
            made._connectedLaptop = null;
            made._printedItemBlueprint = null;
            // The one that was copied may have had something on its plate.
            foreach (var print in _printerPrefab.GetComponentsInChildren<PickUp>(true))
                UnityEngine.Object.DestroyImmediate(print.gameObject);
            Prepare(_printerPrefab, PrinterPlans.PrinterDevice, BoltFactories.Resin3dPrinterState);
        }

        if (!_laptopPrefab)
        {
            _laptopPrefab = UnityEngine.Object.Instantiate(laptop.gameObject, PrinterItems.Holder);
            _laptopPrefab.GetComponent<Resin3dPrinterLaptop>()._connectedPrinter = null;
            Prepare(_laptopPrefab, PrinterPlans.LaptopDevice, BoltFactories.Resin3dPrinterLaptopState);
        }

        return (_printerPrefab.transform, _laptopPrefab.transform);
    }

    private static void Prepare(GameObject device, int prefab, string serializer)
    {
        device.transform.localPosition = Vector3.zero;
        device.transform.localRotation = Quaternion.identity;
        device.SetActive(true);
        PrinterItems.Network(device, prefab, serializer);
    }

    // ---- building and breaking ----

    /// <summary>Called for each one that is built, loaded or sent by the host.</summary>
    private static void Built(ElectricDeviceScrewStructure structure)
    {
        if (Homes.Any(h => h.Structure == structure))
            return;
        var home = new Home { Structure = structure, Power = structure.GetComponent<PowerFlowIndicator>(), Wire = structure.GetComponent<GridWire>() };
        var laptop = PrinterPlans.IsLaptop(structure._recipe);
        var saved = TakeSaved(laptop, home.Position);
        home.Saved = saved ?? new HomeDevice { IsLaptop = laptop, Place = SpotOf(structure.transform), Yaw = structure.transform.eulerAngles.y };
        structure._device.ToggleState(true); // It has no switch.
        foreach (var light in structure.GetComponentsInChildren<ElectricLight>(true))
            light._materialPropertyBlock ??= new MaterialPropertyBlock();
        Homes.Add(home);
        if (BoltNetwork.isClient)
            return;
        var device = PrinterItems.Spawn(laptop ? _laptopPrefab : _printerPrefab, home.Position, structure.transform.rotation);
        Connect(home, device);
        if (saved != null)
            Restore(home);
    }

    private static HomeDevice TakeSaved(bool laptop, Vector3 place)
    {
        var saved = _waiting.FirstOrDefault(d => d.IsLaptop == laptop && d.Place.Near(SpotOf(place), SamePlace));
        if (saved != null)
            _waiting.Remove(saved);
        return saved;
    }

    private static void Connect(Home home, GameObject device)
    {
        home.Printer = device.GetComponent<Resin3dPrinter>();
        home.Laptop = device.GetComponent<Resin3dPrinterLaptop>();
        if (home.Printer)
        {
            home.Printer._connectedLaptop = null;
            home.Printer.UpdateUI(true);
        }
        else
        {
            home.Laptop._connectedPrinter = null;
            PrinterPaper.Offer(home.Laptop);
        }

        SetPower(home, false);
    }

    /// <summary>On a guest the device comes from the host, before or after what is built.</summary>
    private static void FindDevices()
    {
        foreach (var home in Homes.Where(h => h.Structure && !h.Device))
        {
            var devices = home.Saved.IsLaptop ? BunkerPrinters.KnownLaptops.Where(l => l).Select(l => l.gameObject) : BunkerPrinters.KnownPrinters.Where(p => p).Select(p => p.gameObject);
            var device = devices.FirstOrDefault(d => Vector3.Distance(d.transform.position, home.Position) < SameDevice);
            if (device)
                Connect(home, device);
        }
    }

    private static void ForgetGone()
    {
        for (var i = Homes.Count - 1; i >= 0; i--)
        {
            var home = Homes[i];
            if (home.Structure)
                continue;
            Homes.RemoveAt(i);
            if (home.Device && !BoltNetwork.isClient)
                PrinterItems.Destroy(home.Device.gameObject);
        }
    }

    /// <summary>Puts one of the new items on the ground. The world remembers those, the game's own items it keeps by itself.</summary>
    public static void Drop(int item, Vector3 place)
    {
        var pickup = ItemTools.GetPickupPrefab(item);
        if (!pickup)
            return;
        if (Physics.Raycast(place, Vector3.down, out var ground, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            place = ground.point;
        var thing = PrinterItems.Spawn(pickup.gameObject, place, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
        if (item is PrinterItems.Parts or PrinterItems.Laptop or PrinterItems.Paper)
            Loose.Add((item, thing));
    }

    private static void Destroyed(Home home)
    {
        Leave(home.Device);
        if (BoltNetwork.isClient)
            return;
        PrinterSounds.Broken(home.Saved.IsLaptop, home.Position);
        var place = home.Position + Vector3.up * 0.4f;
        Drop(home.Saved.IsLaptop ? PrinterItems.Laptop : PrinterItems.Parts, place);
        // Half a print is lost.
        if (PrinterPlate.IsFinished(home.Printer))
        {
            foreach (var pickup in PrinterPlate.Things(home.Printer))
                Drop(pickup._itemId, place + Vector3.up * 0.2f);
        }

        PrinterItems.Destroy(home.Device.gameObject);
    }

    // ---- the world's memory ----

    public static void Loaded(PrinterBook book)
    {
        _waiting = book.Devices;
        _waitingItems = book.Items;
        _waitingPlans = book.Plans;
        foreach (var home in Homes.Where(h => h.Structure))
        {
            if (TakeSaved(home.Saved.IsLaptop, home.Position) is not { } saved)
                continue;
            home.Saved = saved;
            if (home.Device)
                Restore(home);
        }
    }

    public static PrinterBook Save()
    {
        ForgetGone();
        var book = new PrinterBook();
        foreach (var home in Homes)
        {
            if (home.Printer)
            {
                home.Saved.Resin = home.Printer.CurrentResinVolume;
                home.Saved.Job = home.Busy && home.Printer._printedItemBlueprint ? home.Printer._printedItemBlueprint.Id : 0;
                home.Saved.Seconds = home.Saved.Job == 0 ? 0f : home.Printer._timeInCurrentPrintJob;
                home.Saved.Done = PrinterPlate.IsFinished(home.Printer);
            }

            book.Devices.Add(home.Saved);
        }

        book.Devices.AddRange(_waiting);
        Loose.RemoveAll(l => !l.Thing || !l.Thing.activeInHierarchy);
        book.Items.AddRange(Loose.Select(l => new LooseItem(l.Item, SpotOf(l.Thing.transform))));
        book.Items.AddRange(_waitingItems);
        book.Plans.AddRange(PrinterPlans.Save());
        book.Plans.AddRange(_waitingPlans);
        return book;
    }

    /// <summary>Only on the host, some seconds after the world is there: what the game has not put back by itself.</summary>
    public static void RestoreMissing()
    {
        foreach (var missing in _waiting.ToList())
        {
            CoreLog.Info($"printers: the game did not put back a {(missing.IsLaptop ? "laptop" : "printer")}, the mod does");
            // Built takes it out of the waiting ones.
            PrinterItems.Spawn(PrinterPlans.Recipe(missing.IsLaptop)._builtPrefab, VectorOf(missing.Place), Quaternion.Euler(0f, missing.Yaw, 0f));
        }

        foreach (var item in _waitingItems)
            Drop(item.Item, VectorOf(item.Place) + Vector3.up * 0.3f);
        _waitingItems = new List<LooseItem>();
        _toFill = PrinterPlans.Restore(_waitingPlans);
        _waitingPlans = new List<HalfBuilt>();
    }

    private static void Restore(Home home)
    {
        var (printer, saved) = (home.Printer, home.Saved);
        if (!printer)
            return;
        printer._currentResinVolume = Mathf.Min(saved.Resin, printer.MaxResinVolume);
        var job = saved.Job == 0 ? null : FindJob(saved.Job);
        if (job)
        {
            printer.LoadBlueprint(job);
            printer.StartPrint(saved.Done ? job.TotalPrintTime : saved.Seconds);
        }

        printer.UpdateUI(true);
        if (BoltNetwork.isServer)
            printer.RefillResin(0, true); // Tells the guests.
    }

    /// <summary>All laptops offer the same things.</summary>
    private static PrintedItemBlueprint FindJob(int id)
    {
        if (Jobs.TryGetValue(id, out var known) && known)
            return known;
        foreach (var laptop in BunkerPrinters.KnownLaptops.Where(l => l && l._availableBlueprints != null))
        {
            foreach (var job in laptop._availableBlueprints)
            {
                if (job)
                    Jobs[job.Id] = job;
            }
        }

        return Jobs.TryGetValue(id, out known) ? known : null;
    }

    // ---- power and wires ----

    /// <summary>Four times a second.</summary>
    public static void Update()
    {
        ForgetGone();
        if (BoltNetwork.isClient)
            FindDevices();
        foreach (var home in Homes)
            SetPower(home, home.HasPower);
        _near = IsNear();
    }

    private static void SetPower(Home home, bool on)
    {
        if (!home.Device)
            return;
        if (home.Printer && home.Printer.IsPrinting && !BoltNetwork.isClient)
        {
            if (!on && !home.Printer.IsPaused)
            {
                home.WaitsForPower = true;
                home.Printer.PausePrint();
            }
            else if (on && home.WaitsForPower)
            {
                home.WaitsForPower = false;
                home.Printer.ResumePrint();
            }
        }

        if (home.On == on)
            return;
        if (!on)
            Leave(home.Device);
        if (home.On != null)
            PrinterSounds.Switched(home.Saved.IsLaptop, on, home.Position);
        home.On = on;
        foreach (var screen in home.Device.GetComponentsInChildren<Canvas>(true))
            screen.enabled = on;
        foreach (var trigger in home.Device.GetComponents<Collider>().Where(c => c.isTrigger))
            trigger.enabled = on;
        foreach (var light in home.Device.GetComponentsInChildren<Light>(true))
            light.enabled = on;
    }

    /// <summary>Once a second: following wires costs more the larger the grid is.</summary>
    public static void UpdateLinks()
    {
        if (_toFill.Count > 0)
            _toFill = PrinterPlans.Fill(_toFill);
        if (Homes.Count == 0)
            return;
        var working = Homes.Where(h => h.On == true && h.Structure && h.Wire).ToDictionary(h => h.Wire.Pointer);
        var laptops = working.Values.Where(h => h.Laptop).ToList();
        var shares = PrinterLinks.Share(laptops.ToDictionary(l => l, l => PrinterLinks.Reached(l.Wire.Pointer, WiresAt, EndsAt)
            .Where(working.ContainsKey).Select(w => working[w]).ToList()));
        foreach (var laptop in Homes.Where(h => h.Laptop))
        {
            var printers = shares.GetValueOrDefault(laptop);
            laptop.Disturbed = shares.ContainsKey(laptop) && printers == null;
            laptop.Printers = (printers ?? new List<Home>()).Where(p => p.Printer).OrderBy(p => p.Position.x).ThenBy(p => p.Position.z).ToList();
            var mayTurn = !BoltNetwork.isClient && !laptop.Laptop._isFocused;
            Choose(laptop, PrinterLinks.Pick(laptop.Printers, Chosen(laptop), p => p.Busy, mayTurn));
        }

        foreach (var printer in Homes.Where(h => h.Printer && h.Printer._connectedLaptop))
        {
            if (Homes.Any(l => l.Laptop && l.Laptop == printer.Printer._connectedLaptop && l.Printers.Contains(printer)))
                continue;
            printer.Printer._connectedLaptop = null;
            printer.Printer._networkPrinterLaptopSet = false;
        }
    }

    private static IEnumerable<IntPtr> WiresAt(IntPtr wire)
    {
        foreach (var other in new GridWire(wire)._connectedWires.ToArray())
        {
            if (other.TryCast<GridWire>() is { } next && next)
                yield return next.Pointer;
        }
    }

    private static bool EndsAt(IntPtr wire)
    {
        var hook = new GridWire(wire);
        return hook.GetComponent<ElectricDevice>() || hook.GetComponentInChildren<PowerSource>(true);
    }

    private static Home Chosen(Home laptop) => laptop.Printers.FirstOrDefault(p => p.Printer == laptop.Laptop._connectedPrinter);

    /// <summary>The game itself tells the other players, once its marks for "already told" are gone.</summary>
    private static void Choose(Home laptop, Home printer)
    {
        var device = printer?.Printer;
        if ((device ? device.Pointer : IntPtr.Zero) == (laptop.Laptop._connectedPrinter ? laptop.Laptop._connectedPrinter.Pointer : IntPtr.Zero))
            return;
        laptop.Laptop._connectedPrinter = device;
        laptop.Laptop._networkPrinterSet = false;
        laptop.Laptop._hasPrinted = printer is { Busy: true };
        if (!device)
            return;
        device._connectedLaptop = laptop.Laptop;
        device._networkPrinterLaptopSet = false;
    }

    /// <summary>Only on the host. True when the guest's request was one for a laptop.</summary>
    public static bool Answer(string what, Spot[] places)
    {
        if (what != NextRequest)
            return false;
        var laptop = places.Length < 2 ? null : Homes.FirstOrDefault(h => h.Laptop && h.Structure && SpotOf(h.Position).Near(places[0], SameDevice));
        var printer = laptop?.Printers.FirstOrDefault(p => p.Structure && SpotOf(p.Position).Near(places[1], SameDevice));
        if (printer != null)
            Choose(laptop, printer);
        return true;
    }

    // ---- looking at one ----

    private static bool IsNear()
    {
        if (!LocalPlayer.Transform)
            return false;
        var here = LocalPlayer.Transform.position;
        bool Close(Vector3 place) => (place - here).sqrMagnitude < FocusFrom * FocusFrom;
        foreach (var home in Homes)
        {
            if (Close(home.Position))
                return true;
        }

        foreach (var station in BunkerPrinters.Stations)
        {
            if (station.IsThere && (Close(station.Printer.transform.position) || Close(station.Laptop.transform.position)))
                return true;
        }

        return false;
    }

    /// <summary>A player can look at one.</summary>
    public static bool IsInReach => _near || _focused is not null || _shown != null;

    /// <summary>Every frame. The new colliders are in the way of the game's own look for something to use.</summary>
    public static void Focus()
    {
        if (!_near && !_focused && _shown == null)
        {
            _focused = null; // It can be gone from the world.
            return;
        }

        var target = LookedAt();
        if (_focused && _focused != target)
        {
            Leave(_focused);
            _focused = null;
        }

        if (target && !IsFocused(target))
        {
            if (target is Resin3dPrinter printer)
                printer.GrabEnter();
            else
                ((Resin3dPrinterLaptop)target).GrabEnter();
            _focused = target;
        }

        var laptop = Homes.FirstOrDefault(h => h.Laptop && h.Laptop._isFocused && (h.Printers.Count > 1 || h.Disturbed));
        if (laptop != _shown && laptop != null)
            Tell(laptop);
        _shown = laptop;
        // Not the reload key: on the keyboard that is R, with which the game chooses the plan here. Both are X on a gamepad.
        if (laptop is { Disturbed: false } && InputSystem.InputMapping.@default.Place.WasPerformedThisFrame())
            Next(laptop);
    }

    private static void Tell(Home laptop)
    {
        var text = laptop.Disturbed
            ? "No connection: another laptop is on the same wires"
            : $"Printer {laptop.Printers.IndexOf(Chosen(laptop)) + 1} of {laptop.Printers.Count}. {GyroHud.Key(InputSystem.InputMapping.@default.Place)}: next printer";
        if (HudGui._instance)
            HudGui._instance.DisplayGeneralMessage(text, MessageSeconds, null);
    }

    private static void Next(Home laptop)
    {
        var next = laptop.Printers[(laptop.Printers.IndexOf(Chosen(laptop)) + 1) % laptop.Printers.Count];
        Choose(laptop, next);
        PrinterSounds.Switched(true, true, next.Position);
        Tell(laptop);
        if (BoltNetwork.isClient)
            Session.Ask(RequestName, PrinterBook.WriteRequest(NextRequest, SpotOf(laptop.Position), SpotOf(next.Position)));
    }

    private static IEnumerable<RaycastHit> NearestFirst(IEnumerable<RaycastHit> hits) => hits.OrderBy(h => h.distance);

    /// <summary>.NET compiles these at their first use, which took 3 to 6 ms in the middle of the game.</summary>
    public static void Warm()
    {
        foreach (var _ in NearestFirst(new RaycastHit[2]))
        {
        }

        var broken = new[] { new Broken(new Spot(1f, 2f, 3f), true, false), new Broken(new Spot(4f, 5f, 6f), false, true) };
        _ = PrinterBook.ReadBroken(PrinterBook.WriteBroken(broken)).FirstOrDefault(b => b.Place.Near(broken[1].Place, SameDevice));
        var item = new PrinterBook();
        item.Items.Add(new LooseItem(PrinterItems.Parts, broken[0].Place));
        _ = PrinterBook.Read(item.Write());
    }

    private static Component LookedAt()
    {
        var eye = LocalPlayer.MainCamTr;
        if (!eye)
            return null;
        foreach (var hit in NearestFirst(Physics.RaycastAll(eye.position, eye.forward, Reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide)))
        {
            var thing = hit.collider.transform;
            if (thing.IsChildOf(LocalPlayer.Transform))
                continue;
            foreach (var home in Homes)
            {
                if (home.Device && home.Structure && (thing.IsChildOf(home.Structure.transform) || thing.IsChildOf(home.Device.transform)))
                    return home.On == true ? home.Device : null;
            }

            foreach (var station in BunkerPrinters.Stations)
            {
                if (station.IsThere && thing.IsChildOf(station.Laptop.transform))
                    return station.Laptop;
                if (station.IsThere && thing.IsChildOf(station.Printer.transform))
                    return station.Printer;
            }

            if (!hit.collider.isTrigger)
                return null;
        }

        return null;
    }

    private static bool IsFocused(Component device) => device is Resin3dPrinter printer ? printer._isFocused : ((Resin3dPrinterLaptop)device)._isFocused;

    public static void Leave(Component device)
    {
        if (device is Resin3dPrinter printer)
            printer.GrabExit();
        else if (device is Resin3dPrinterLaptop laptop)
            laptop.GrabExit();
    }

    // ---- patches ----

    private static Home Of(Component part) => Homes.FirstOrDefault(h => h.Structure && h.Structure.gameObject == part.gameObject);

    [HarmonyPatch(typeof(ElectricDeviceScrewStructure), nameof(ElectricDeviceScrewStructure.Start))]
    private static class BuiltPatch
    {
        private static void Postfix(ElectricDeviceScrewStructure __instance)
        {
            if (!PrinterPlans.IsOurs(__instance._recipe))
                return;
            try
            {
                Built(__instance);
            }
            catch (Exception e)
            {
                CoreLog.Fail($"printers, building: {e}");
            }
        }
    }

    [HarmonyPatch(typeof(ScrewStructureDestruction), nameof(ScrewStructureDestruction.DestroyStructure))]
    private static class DestroyPatch
    {
        private static void Prefix(ScrewStructureDestruction __instance)
        {
            var home = Of(__instance);
            if (home == null || !home.Device)
                return;
            try
            {
                Destroyed(home);
            }
            catch (Exception e)
            {
                CoreLog.Fail($"printers, breaking: {e}");
            }
        }
    }

    [HarmonyPatch(typeof(ScrewStructureDestruction), nameof(ScrewStructureDestruction.IImpactReceiver_OnImpact))]
    private static class HitPatch
    {
        private static void Postfix(ScrewStructureDestruction __instance)
        {
            if (Of(__instance) is { } home)
                PrinterSounds.Hit(home.Saved.IsLaptop, home.Structure.GetComponent<BoxCollider>());
        }
    }

    /// <summary>They have their own sound, see <see cref="PrinterSounds"/>.</summary>
    [HarmonyPatch(typeof(PowerGrid), nameof(PowerGrid.StartPowerUpOrDownEvent))]
    private static class GridSoundPatch
    {
        private static bool Prefix(MonoBehaviour closestDevice) => !closestDevice || Of(closestDevice) == null;
    }

    /// <summary>The game would give each rebuilt printer the print of the last one it saved. Ours are in the mod's part of the world.</summary>
    [HarmonyPatch(typeof(Resin3dPrinter), nameof(Resin3dPrinter.Sons_Save_ISaveGameSerializer_Resin3dPrinter_Resin3dPrinterSaveData__OnDeserialize))]
    private static class LoadPatch
    {
        private static bool Prefix(Resin3dPrinter __instance)
        {
            // It looks for a running print in the laptop's list.
            PrinterPaper.Offer(__instance._connectedLaptop);
            return !IsHome(__instance);
        }
    }
}
