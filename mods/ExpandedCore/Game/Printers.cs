using Bolt;
using HarmonyLib;
using Sons.Crafting.Structures;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// A 3D printer at the players' base: break one in a bunker for its parts, take its laptop, print the blueprint on any printer,
/// build both and connect them with wires to a source of power.
/// The things themselves are in <see cref="PrinterItems"/>, <see cref="PrinterPaper"/> and <see cref="PrinterPlans"/>, the bunkers in
/// <see cref="BunkerPrinters"/>, what the players built in <see cref="HomePrinters"/>. Here is when all that happens.
/// </summary>
internal sealed class Printers : IFeature
{
    private const string DataName = "printers";
    private const float LookEvery = 0.25f;
    private const float WorkEvery = 1f;
    private const float RetryEvery = 5f;
    private const int MostTries = 12;
    private const float RestoreAfter = 5f;

    private static bool _registered;
    private static bool _inInventory;
    private static bool _restored;
    private static float _inWorldSince;
    private static float _nextLook;
    private static float _nextWork;
    private static float _nextTry;
    private static int _tries;
    private static string _doing = "";

    public string Name => "printers";
    public float Rest => HomePrinters.IsInReach ? 0f : 0.1f;
    public string Doing => _doing;

    /// <summary>True when everything can be printed and built in this world.</summary>
    internal static bool Registered => _registered && _inInventory;

    public static void Init()
    {
        PrinterItems.Register();
        Session.OnRequest(HomePrinters.RequestName, Answer);
        Worlds.Loaded += () =>
        {
            if (Worlds.Data.Parts.TryGetValue(DataName, out var text))
                HomePrinters.Loaded(PrinterBook.Read(text));
        };
        Worlds.Saving += () => Worlds.Data.Parts[DataName] = HomePrinters.Save().Write();
    }

    public bool Prepare()
    {
        HomePrinters.Warm();
        return true;
    }

    public void Reset()
    {
        BunkerPrinters.Reset();
        HomePrinters.Reset();
        PrinterPaper.Reset();
        PrinterPlans.Reset();
        _registered = _inInventory = _restored = false;
        _inWorldSince = _nextLook = _nextWork = _nextTry = 0f;
        _tries = 0;
    }

    /// <summary>
    /// Has to be done before the game reads buildings from a save and before a guest gets the first one from the host.
    /// The game's own printers are the model, so it has to wait for them.
    /// </summary>
    public static bool Register()
    {
        if (_registered)
            return true;
        if (BunkerPrinters.KnownPrinters.Count == 0)
        {
            foreach (var printer in Resources.FindObjectsOfTypeAll<Resin3dPrinter>())
                BunkerPrinters.Seen(printer);
        }

        BunkerPrinters.Refresh();
        var station = BunkerPrinters.Stations.FirstOrDefault();
        var (printerModel, laptopModel) = station != null ? (station.Printer, station.Laptop) : BoltNetwork.isClient ? NetworkModels() : (null, null);
        if (!printerModel || !laptopModel || !PrinterPlans.Ready())
            return false;

        PrinterItems.Register();
        var (home, homeLaptop) = HomePrinters.MakeDevices(printerModel, laptopModel);
        PrinterItems.MakePickup(PrinterItems.Parts, PrinterPlans.PartsPickup, PrinterItems.Model(home), 0.5f);
        PrinterItems.MakePickup(PrinterItems.Laptop, PrinterPlans.LaptopPickup, PrinterItems.Model(homeLaptop), 1f);
        PrinterItems.MakePickup(PrinterItems.Paper, PrinterPlans.PaperPickup, PrinterPaper.Model(), 1f);
        PrinterPlans.Register(home, homeLaptop);
        _registered = true;
        CoreLog.Info($"printers: ready, {BunkerPrinters.Stations.Count} in bunkers known");
        return true;
    }

    /// <summary>What the host's printers are made from on a guest. They are there before the bunkers are.</summary>
    private static (Resin3dPrinter, Resin3dPrinterLaptop) NetworkModels() =>
        (Resources.FindObjectsOfTypeAll<Resin3dPrinter>().FirstOrDefault(p => p && !p.gameObject.scene.IsValid() && p.GetComponent<BoltEntity>()),
            Resources.FindObjectsOfTypeAll<Resin3dPrinterLaptop>().FirstOrDefault(l => l && !l.gameObject.scene.IsValid() && l.GetComponent<BoltEntity>()));

    private static void TryRegister()
    {
        try
        {
            PrinterItems.Register();
            Register();
        }
        catch (Exception e)
        {
            CoreLog.Fail($"printers, getting ready: {e}");
        }
    }

    /// <summary>The inventory of the player is a new one in each game.</summary>
    private static void FillInventory()
    {
        var printer = HomePrinters.MakeDevices(null, null);
        PrinterItems.MakeInventoryModel(PrinterItems.Parts, PrinterItems.Model(printer.Printer), 0.25f);
        PrinterItems.MakeInventoryModel(PrinterItems.Laptop, PrinterItems.Model(printer.Laptop), 0.5f, 180f);
        PrinterItems.MakeInventoryModel(PrinterItems.Paper, PrinterPaper.Model(), 1f);
        _inInventory = true;
    }

    public static void BeforeLoad() => TryRegister();

    /// <summary>The player is there, their things not yet.</summary>
    public static void GameStarted()
    {
        TryRegister();
        if (!_registered || _inInventory || !LocalPlayer.Inventory)
            return;
        try
        {
            FillInventory();
        }
        catch (Exception e)
        {
            CoreLog.Fail($"printers, inventory: {e}");
        }
    }

    public void Update(float now)
    {
        // The host's printers go on for the others while this player has something open.
        if (!PlayerView.IsThere || !Session.Ready || (!Registered && !LocalPlayer.IsInWorld))
            return;
        if (!Registered)
        {
            _doing = "getting ready";
            GetReady(now);
            return;
        }

        if (_inWorldSince == 0f)
            _inWorldSince = now;
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            _doing = "looking at the power";
            HomePrinters.Update();
        }
        else if (now >= _nextWork) // Not in the same frame.
        {
            _nextWork = now + WorkEvery;
            _doing = "following the wires";
            HomePrinters.UpdateLinks();
            _doing = "looking at the bunkers";
            BunkerPrinters.Update();
            if (!LocalPlayer.IsInWorld)
                return;
            foreach (var laptop in BunkerPrinters.KnownLaptops)
                PrinterPaper.Offer(laptop);
            PrinterPaper.WatchInventory();
        }
        else if (!_restored && now >= _inWorldSince + RestoreAfter)
        {
            _restored = true;
            _doing = "putting back";
            if (!BoltNetwork.isClient)
                HomePrinters.RestoreMissing();
        }

        if (LocalPlayer.IsInWorld)
            HomePrinters.Focus();
    }

    /// <summary>Usually long done by now.</summary>
    private static void GetReady(float now)
    {
        if (now < _nextTry || _tries >= MostTries)
            return;
        _nextTry = now + RetryEvery;
        _tries++;
        GameStarted();
        if (!Registered && _tries == MostTries)
            CoreLog.Fail("printers: the game's printers were not found, nothing can be built in this world");
    }

    private static void Answer(string guest, string text)
    {
        if (!Registered || PrinterBook.ReadRequest(text) is not { } request)
            return;
        if (!BunkerPrinters.Answer(request.What, request.Places))
            HomePrinters.Answer(request.What, request.Places);
    }

    [HarmonyPatch(typeof(ScrewStructureManager), nameof(ScrewStructureManager.Sons_Save_ISaveGameSerializer_Sons_Crafting_Structures_ScrewStructureManager_ScrewStructuresData__OnDeserialize))]
    private static class LoadBuiltPatch
    {
        private static void Prefix() => TryRegister();
    }

    [HarmonyPatch(typeof(StructureCraftingSystem), nameof(StructureCraftingSystem.Sons_Save_ISaveGameSerializer_Sons_Crafting_Structures_StructureCraftingSystem_ScrewNodeStructuresData__OnDeserialize))]
    private static class LoadPlansPatch
    {
        private static void Prefix() => TryRegister();
    }

    /// <summary>A guest who gets something it does not know is thrown out of the game.</summary>
    [HarmonyPatch(typeof(PrefabDatabase), nameof(PrefabDatabase.Find))]
    private static class FindPatch
    {
        private static void Prefix(PrefabId id)
        {
            if (!_registered && id.Value is >= PrinterPlans.FirstPrefab and <= PrinterPlans.LastPrefab)
                TryRegister();
        }
    }

    [HarmonyPatch(typeof(Resin3dPrinter))]
    private static class PrinterPatch
    {
        [HarmonyPostfix, HarmonyPatch(nameof(Resin3dPrinter.Awake))]
        private static void Awake(Resin3dPrinter __instance) => BunkerPrinters.Seen(__instance);

        [HarmonyPostfix, HarmonyPatch(nameof(Resin3dPrinter.SetupPrinterFromNetwork))]
        private static void FromNetwork(Resin3dPrinter __instance) => BunkerPrinters.Seen(__instance);
    }

    /// <summary>The blueprint has to be in the list before the game looks something up in it.</summary>
    [HarmonyPatch(typeof(Resin3dPrinterLaptop))]
    private static class LaptopPatch
    {
        [HarmonyPrefix, HarmonyPatch(nameof(Resin3dPrinterLaptop.Start))]
        private static void Start(Resin3dPrinterLaptop __instance) => BunkerPrinters.Seen(__instance);

        [HarmonyPrefix, HarmonyPatch(nameof(Resin3dPrinterLaptop.Attached))]
        private static void Attached(Resin3dPrinterLaptop __instance) => BunkerPrinters.Seen(__instance);

        [HarmonyPrefix, HarmonyPatch(nameof(Resin3dPrinterLaptop.SetupPrinterFromNetwork))]
        private static void FromNetwork(Resin3dPrinterLaptop __instance) => BunkerPrinters.Seen(__instance);

        [HarmonyPrefix, HarmonyPatch(nameof(Resin3dPrinterLaptop.SetCurrentBlueprintIdRemotely))]
        private static void Chosen(Resin3dPrinterLaptop __instance) => PrinterPaper.Offer(__instance);
    }
}
