using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using RedLoader.Utils;
using SonsSdk;
using SonsSdk.Attributes;
using SonsSdk.Networking;
using SotfExpanded.Shared;
using SUI;
using UnityEngine;

namespace ExpandedCore;

public sealed class CoreMod : SonsMod, IOnUpdateReceiver
{
    private static readonly TimeSpan FrozenAfter = TimeSpan.FromSeconds(10);
    private bool _ready;

    internal static Features Features { get; } = new();
    internal static CharacterLog Characters { get; private set; }
    internal static FreezeWatch Freeze { get; } = new(FrozenAfter, CoreLog.Info);
    internal static bool AtTitle { get; private set; }

    protected override void OnInitializeMod() => Settings.Init();

    protected override void OnSdkInitialized()
    {
        var folder = Path.Combine(LoaderEnvironment.UserDataDirectory, "ExpandedCore");
        Directory.CreateDirectory(folder);
        CoreLog.Open(Path.Combine(folder, "core.log"));
        try
        {
            Report.Init(folder, Path.GetDirectoryName(LoaderEnvironment.UserDataDirectory));
            Worlds.Init(folder);
            HarmonyInstance.PatchAll(typeof(CoreMod).Assembly);
            Guns.Patch(HarmonyInstance);
            Virginia.Patch(HarmonyInstance);
            Session.Init(folder, Manifest.Version);
            Characters = new CharacterLog(Path.Combine(folder, "characters"));
            Features.Add(new Session(), vital: true);
            Features.Add(Characters);
            Features.Add(new Rescue());
            Features.Add(new Guns());
            Features.Add(new Virginia());
            SettingsRegistry.CreateSettings(this, null, typeof(Settings));
            Settings.ReportKey.Notify(Report.FromKey);
            new Thread(WatchForFreezes) { IsBackground = true, Name = "Expanded freeze watch" }.Start();
            CompileAhead();
            LongFrameProbe.Calibrate();
            LoadedCode.Watch();
            new Thread(LoadAhead) { IsBackground = true, Name = "Expanded load ahead" }.Start();
            _ready = true;
            CoreLog.Pass($"loaded: Sons of the Forest Expanded {Manifest.Version}");
        }
        catch (Exception e)
        {
            CoreLog.Fail($"start: {e}");
            Box.Show("Sons of the Forest Expanded", "The mod could not start and does nothing now. UserData/ExpandedCore/core.log says why.");
        }
    }

    protected override void OnSonsSceneInitialized(ESonsScene sonsScene)
    {
        AtTitle = sonsScene == ESonsScene.Title;
        Freeze.Doing = sonsScene.ToString();
        if (!_ready)
            return;
        var clock = Stopwatch.StartNew();
        if (AtTitle)
            BackAtTitle();
        else if (sonsScene == ESonsScene.Game)
            CharacterLog.Warm();
        CoreLog.Info($"scene {sonsScene}, the mod took {clock.ElapsedMilliseconds} ms");
    }

    private static void BackAtTitle()
    {
        BlockedLoad.AtTitle();
        Features.Reset();
        Worlds.Reset();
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

    [ModPanelAction("Save a bug report")]
    private void SaveReport(SBgButtonOptions button) => Box.Show("Bug report", $"Saved as UserData/ExpandedCore/reports/{Report.Make()}");

    /// <summary>Otherwise every method is compiled at its first use, in the middle of the game.</summary>
    private static void CompileAhead()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var method in typeof(CoreMod).Assembly.GetTypes().Where(t => !t.ContainsGenericParameters).SelectMany(t => t.GetMethods(all)))
        {
            if (method.IsAbstract || method.ContainsGenericParameters)
                continue;
            try
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
            catch (Exception)
            {
                // Then it is compiled when it is used, as usual.
            }
        }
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
