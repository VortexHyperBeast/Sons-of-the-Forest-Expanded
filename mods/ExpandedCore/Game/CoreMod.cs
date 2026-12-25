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
    internal static FreezeWatch Freeze { get; } = new(FrozenAfter, text => CoreLog.WriteFile("INFO", text));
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
            Session.Init(folder, Manifest.Version);
            Characters = new CharacterLog(Path.Combine(folder, "characters"));
            Features.Add(new Session(), vital: true);
            Features.Add(Characters);
            SettingsRegistry.CreateSettings(this, null, typeof(Settings));
            Settings.ReportKey.Notify(Report.FromKey);
            new Thread(WatchForFreezes) { IsBackground = true, Name = "Expanded freeze watch" }.Start();
            _ready = true;
            CoreLog.Pass($"loaded: Sons of the Forest Expanded {Manifest.Version}");
        }
        catch (Exception e)
        {
            CoreLog.Fail($"start: {e}");
            SonsTools.ShowMessageBox("Sons of the Forest Expanded", "The mod could not start and does nothing now. UserData/ExpandedCore/core.log says why.");
        }
    }

    protected override void OnSonsSceneInitialized(ESonsScene sonsScene)
    {
        AtTitle = sonsScene == ESonsScene.Title;
        Freeze.Doing = sonsScene.ToString();
        if (!_ready || !AtTitle)
            return;
        BlockedLoad.AtTitle();
        Features.Reset();
        Worlds.Reset();
    }

    public void OnUpdate()
    {
        Freeze.Beat(DateTime.UtcNow);
        if (!_ready)
            return;
        BlockedLoad.Update();
        Features.Update(Time.realtimeSinceStartup);
    }

    [ModPanelAction("Allow players in game")]
    private void AllowPlayers(SBgButtonOptions button) => SonsTools.ShowMessageBox("Allowed players", Session.AllowEverybodyHere());

    [ModPanelAction("Save a bug report")]
    private void SaveReport(SBgButtonOptions button) => SonsTools.ShowMessageBox("Bug report", $"Saved as UserData/ExpandedCore/reports/{Report.Make()}");

    private static void WatchForFreezes()
    {
        while (true)
        {
            Thread.Sleep(1000);
            Freeze.Look(DateTime.UtcNow);
        }
    }
}
