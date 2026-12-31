using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using RedLoader;
using RedLoader.Utils;
using SonsSdk;
using SonsSdk.Attributes;
using SonsSdk.Networking;
using SotfExpanded.Shared;
using SUI;
using UnityEngine;

namespace ExpandedCore;

public sealed class CoreMod : SonsMod, IOnUpdateReceiver, IOnBeforeLoadSaveReceiver, IOnGameActivatedReceiver
{
    private static readonly TimeSpan FrozenAfter = TimeSpan.FromSeconds(10);
    private bool _started;
    private bool _ready;

    internal static Features Features { get; } = new();
    internal static CharacterLog Characters { get; private set; }
    internal static Parts Parts { get; private set; }
    internal static FreezeWatch Freeze { get; } = new(FrozenAfter, CoreLog.Info);
    internal static bool AtTitle { get; private set; }

    protected override void OnInitializeMod() => Settings.Init();

    protected override void OnSdkInitialized() => Start();

    /// <summary>The loader never says "initialized" on a dedicated server, so there its first scene does.</summary>
    private void Start()
    {
        if (_started)
            return;
        _started = true;
        var folder = Path.Combine(LoaderEnvironment.UserDataDirectory, "ExpandedCore");
        Directory.CreateDirectory(folder);
        CoreLog.Open(Path.Combine(folder, "core.log"));
        try
        {
            Report.Init(folder, Path.GetDirectoryName(LoaderEnvironment.UserDataDirectory));
            Worlds.Init(folder);
            Session.Init(folder, Manifest.Version);
            Characters = new CharacterLog(Path.Combine(folder, "characters"));
            Parts = new Parts(Path.Combine(folder, "off.txt"), HarmonyInstance, Features);
            Features.Add(new Session(), vital: true);
            AddParts(folder);
            Parts.PatchTheRest();
            if (!Server.IsDedicated)
            {
                // The settings page and the keys. A server has its settings in UserData/ExpandedCore.cfg.
                SettingsRegistry.CreateSettings(this, null, typeof(Settings));
                Settings.ReportKey.Notify(Report.FromKey);
                Parts.AfterSettings();
                Help.Init();
            }

            new Thread(WatchForFreezes) { IsBackground = true, Name = "Expanded freeze watch" }.Start();
            CompileAhead();
            LongFrameProbe.Calibrate();
            LoadedCode.Watch();
            new Thread(LoadAhead) { IsBackground = true, Name = "Expanded load ahead" }.Start();
            _ready = true;
            CoreLog.Pass($"loaded: Sons of the Forest Expanded {Manifest.Version}{(Server.IsDedicated ? " on a dedicated server" : "")}");
        }
        catch (Exception e)
        {
            CoreLog.Fail($"start: {e}");
            if (!Server.IsDedicated)
                Box.Show("Sons of the Forest Expanded", "The mod could not start and does nothing now. UserData/ExpandedCore/core.log says why.");
        }
    }

    /// <summary>One line per feature. One that cannot start is left out, the others go on without it.</summary>
    private void AddParts(string folder)
    {
        Parts.Add("character log", () => Characters, patches: new[] { typeof(KillWatch) });
        Parts.Add("rescue", () => new Rescue(), patches: new[] { typeof(Rescue) });
        Parts.Add("guns", () => new Guns(), Guns.Patch);
        Parts.Add("virginia", () => new Virginia(), harmony =>
        {
            Virginia.Patch(harmony);
            VirginiaOrder.Init();
        }, () => Settings.HoldFireKey.Notify(VirginiaOrder.FromKey));
        Parts.Add("cannibals", () => new Cannibals(), Cannibals.Patch);
        Parts.Add("tribes", () => new Tribes(), Tribes.Patch);
        Parts.Add("peace", () => new Peace(), harmony =>
        {
            Peace.Patch(harmony);
            AllyCloth.Init();
            PeaceCall.Init(folder);
        }, () => Settings.CallKey.Notify(PeaceCall.FromKey));
        Parts.Add("trading", () => new Trading(), harmony =>
        {
            CreaturePatches(harmony);
            Trading.Init();
        });
        Parts.Add("kelvin", () => new Kelvin(), harmony =>
        {
            CreaturePatches(harmony);
            Kelvin.Patch(harmony);
            Kelvin.Init();
        }, () => Settings.KelvinKey.Notify(KelvinScreen.FromKey));
        Parts.Add("kidnapping", () => new Kidnapping(), CreaturePatches);
        Parts.Add("hunters", () => new Hunters(), CreaturePatches);
        Parts.Add("scouts", () => new Scouts(), CreaturePatches);
        Parts.Add("repairs", () => new Repairs(), Repairs.Patch);
        Parts.Add("traps", () => new Traps(), Traps.Patch);
        Parts.Add("map", () => new MapMarks(), _ => MapMarks.Init(), () => Settings.MapKey.Notify(MapMarks.OpenFromKey), patches: new[] { typeof(MapDevice) });
        Parts.Add("carts", () => new Carts(), harmony =>
        {
            Carts.Patch(harmony);
            Carts.Init();
        }, inGame: CartBlueprint.AddToGame);
        Parts.Add("knight v", () => new KnightV(), patches: new[] { typeof(KnightV) }, personal: true);
        Parts.Add("logs", () => new Logs(), patches: new[] { typeof(Logs) }, personal: true);
        Parts.Add("flashlight", () => new Flashlight(), Flashlight.Patch, personal: true);
        Parts.Add("goggles", () => new Goggles(), afterSettings: () => Settings.GoggleKey.Notify(Goggles.SwitchKey), personal: true);
        Parts.Add("torch", () => new Torch(), harmony =>
        {
            Torch.Patch(harmony);
            Torch.ListenToGuests();
        }, () => Settings.TorchKey.Notify(Torch.Switch));
        Parts.Add("placed torches", () => new PlacedTorches(), PlacedTorches.Patch);
        Parts.Add("knight v in the inventory", () => new KnightBag(), patches: new[] { typeof(KnightBag) }, personal: true);
        Parts.Add("hands", () => new Hands(), personal: true);
        Parts.Add("diving gear", () => new DiveGear(), patches: new[] { typeof(DiveGear) }, personal: true);
        Parts.Add("ice", () => new Ice(), Ice.Patch);
        Parts.Add("solar panel sound", () => new SolarSound(), SolarSound.Patch, personal: true);
        Parts.Add("items", () => new ItemLimits());
        Parts.Add("view distance", () => new ViewDistance(), ViewDistance.Patch, personal: true);
        Parts.Add("river logs", () => new RiverLogs(), RiverLogs.Patch);
        Parts.Add("printers", () => new Printers(), _ => Printers.Init(), patches: new[] { typeof(Printers), typeof(HomePrinters), typeof(PrinterPlans) });
        Parts.Add("gyrocopter", () => new Gyros(), _ => Gyros.Init(folder), patches: new[] { typeof(GyroPage) });
        Parts.Add("ak-74", () => new Ak(), harmony =>
        {
            Ak.Patch(harmony);
            Ak.Init(folder);
        });
        Parts.Add("save for everyone", () => new SaveForAll(), _ => SaveForAll.Init(folder), patches: new[] { typeof(SaveForAll) });
        Parts.Add("craft from storage", () => new StorageCraft(), _ => StorageCraft.Init(), () =>
        {
            Settings.StorageKey.Notify(StoragePrompt.TakeKey);
            Settings.StorageNextKey.Notify(StoragePrompt.NextKey);
        }, patches: new[] { typeof(Stores), typeof(StorageCraft), typeof(StorageBuild), typeof(PotBench) });
        Parts.Add("team", () => new Team(), _ => Team.Init());
        Parts.Add("pings", () => new Pings(), _ => Pings.Init(), () => Settings.PingKey.Notify(Pings.FromKey));
        Parts.Add("carry more", () => new CarryMore(), inGame: CarryMore.BeforeLoad, patches: new[] { typeof(CarryMore) });
        Parts.Add("kinder deaths", () => new KinderDeaths(), _ => KinderDeaths.Init(), patches: new[] { typeof(KinderDeaths) });
        Parts.Add("save backups", () => new SaveBackups(), patches: new[] { typeof(SaveBackups) });
        Parts.Add("catch up", () => new CatchUp(), _ => CatchUp.Init());
        Parts.Add("old mutants", () => new Mutants(), CreaturePatches);
        Parts.Add("ziplines", () => new Ziplines(), CreaturePatches);
        Parts.Add("bears", () => new Bears(), harmony =>
        {
            CreaturePatches(harmony);
            BearBody.Read(folder);
        }, inGame: BearBody.LoadAhead);
        Parts.Add("world events", () => new IslandEvents(), _ => IslandEvents.Init());
    }

    /// <summary>Several features share them.</summary>
    private static void CreaturePatches(HarmonyLib.Harmony harmony)
    {
        if (!Creatures.Patched)
            Creatures.Patch(harmony);
    }

    public override void OnSceneWasInitialized(int buildIndex, string sceneName)
    {
        if (Server.IsDedicated)
            RLog.Msg($"[Expanded] scene {sceneName}");
    }

    protected override void OnSonsSceneInitialized(ESonsScene sonsScene)
    {
        if (Server.IsDedicated)
            Start();
        AtTitle = sonsScene == ESonsScene.Title;
        Freeze.Doing = sonsScene.ToString();
        if (!_ready)
            return;
        var clock = Stopwatch.StartNew();
        if (AtTitle)
            BackAtTitle();
        else if (sonsScene == ESonsScene.Game)
        {
            CharacterLog.Warm();
            Parts.InGame();
        }

        CoreLog.Info($"scene {sonsScene}, the mod took {clock.ElapsedMilliseconds} ms");
    }

    /// <summary>A game that crashes does not get here, so the last line of the log tells a crash from a game that was closed.</summary>
    protected override void OnApplicationQuit() => CoreLog.Last("the game was closed in an orderly way");

    private static void BackAtTitle()
    {
        Server.WorldIsUp = false;
        BlockedLoad.AtTitle();
        Features.Reset();
        Creatures.Reset();
        Worlds.Reset();
    }

    public void OnBeforeLoadSave()
    {
        if (_ready)
            Parts.Do("printers", Printers.BeforeLoad);
        if (_ready)
            Parts.Do("ak-74", AkItem.Register);
    }

    public void OnGameActivated()
    {
        Server.WorldIsUp = true;
        CoreLog.Info("the world is up");
        if (_ready)
            Parts.Do("printers", Printers.GameStarted);
        if (_ready)
            Parts.Do("ak-74", Ak.Loading);
    }

    public void OnUpdate()
    {
        Freeze.Beat(DateTime.UtcNow);
        Box.Update();
        if (!_ready)
            return;
        BlockedLoad.Update();
        Features.Update(Time.realtimeSinceStartup);
    }

    [ModPanelAction("Allow players in game")]
    private void AllowPlayers(SBgButtonOptions button) => Box.Show("Allowed players", Session.AllowEverybodyHere());

    [ModPanelAction("Bring back a world")]
    private void BringBackWorld(SBgButtonOptions button) => SaveBackups.Choose();

    [ModPanelAction("Save a bug report")]
    private void SaveReport(SBgButtonOptions button) => Box.Show("Bug report", $"Saved as UserData/ExpandedCore/reports/{Report.Make()}");

    /// <summary>Otherwise every method is compiled at its first use, in the middle of the game.</summary>
    private static void CompileAhead()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var ours = typeof(CoreMod).Assembly;
        var types = ours.GetTypes().Where(t => !t.ContainsGenericParameters).ToList();
        var methods = types.SelectMany(t => t.GetMethods(all)).Where(m => !m.IsAbstract && !m.ContainsGenericParameters).ToList();
        foreach (var method in methods)
        {
            try
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
            catch (Exception)
            {
                // Then it is compiled when it is used, as usual.
            }
        }

        // The game's side of the calls, many more, and lists of .NET over numbers. The start does not wait for it; the rest of .NET is compiled already.
        new Thread(() =>
        {
            var clock = Stopwatch.StartNew();
            try
            {
                var count = IlCalls.Compile(methods, a => a == ours || a.GetName().Name is { } name && !name.StartsWith("System.") && name != "netstandard");
                CoreLog.Info($"compiled {count} calls ahead in {clock.ElapsedMilliseconds} ms");
            }
            catch (Exception e)
            {
                CoreLog.Info($"not compiled ahead: {e.Message}");
            }
        }) { IsBackground = true, Priority = System.Threading.ThreadPriority.Lowest }.Start();
    }

    private static void LoadAhead()
    {
        var clock = Stopwatch.StartNew();
        try
        {
            var count = LoadedCode.LoadAhead(typeof(CoreMod).Assembly);
            CoreLog.Info($"loaded {count} parts of the game ahead in {clock.ElapsedMilliseconds} ms");
        }
        catch (Exception e)
        {
            CoreLog.Info($"not loaded ahead: {e.Message}");
        }
    }

    private static void WatchForFreezes()
    {
        while (true)
        {
            Thread.Sleep(1000);
            Freeze.Look(DateTime.UtcNow);
        }
    }
}
