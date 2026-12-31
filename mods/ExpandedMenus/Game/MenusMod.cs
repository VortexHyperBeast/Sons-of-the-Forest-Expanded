using UnityEngine;
using System.Reflection;
using HarmonyLib;
using RedLoader.Utils;
using Sons.Gui;
using SonsSdk;
using SonsSdk.Attributes;
using SUI;

namespace ExpandedMenus;

public sealed class MenusMod : SonsMod, IOnUpdateReceiver
{
    /// <summary>Kept: the game's side would otherwise lose it to the garbage collector.</summary>
    private static readonly RedLoader.LemonAction<PauseMenu> Paused = _ => Core.Safe(PauseBar.Show), Resumed = _ => Core.Safe(PauseBar.Hide);

    private bool _ready;

    protected override void OnInitializeMod() => Config.Init();

    protected override void OnSdkInitialized()
    {
        Core.Open(Path.Combine(LoaderEnvironment.UserDataDirectory, "ExpandedMenus"));
        Core.Safe(() => SettingsRegistry.CreateSettings(this, null, typeof(Config)));
        // Each on its own: when a game update changes one menu, the others still work.
        int good = 0, bad = 0;
        foreach (var type in new[] { typeof(UiHooks), typeof(Characters), typeof(HelpPage) }.SelectMany(t => t.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)))
        {
            if (type.GetCustomAttribute<HarmonyPatch>() == null)
                continue;
            try
            {
                HarmonyInstance.CreateClassProcessor(type).Patch();
                good++;
            }
            catch (Exception e)
            {
                bad++;
                Core.Log($"FAIL hook {type.Name}");
                Core.Err(e);
            }
        }
        SdkEvents.OnPauseMenuOpened.Subscribe(Paused);
        SdkEvents.OnPauseMenuClosed.Subscribe(Resumed);
        Config.Character.OnValueChanged.Subscribe((_, _) => Title.Changed());
        AppDomain.CurrentDomain.SetData("ExpandedMenus.check", (Func<string, string>)Check.Run);
        AppDomain.CurrentDomain.SetData("ExpandedMenus.help", (Func<string, string>)HelpPage.Command);
        _ready = true;
        Core.Log($"loaded: Expanded Menus {Manifest.Version}, {good} hooks, {bad} failed");
        // The first main menu may already be up.
        Core.Safe(Title.Enter);
    }

    protected override void OnSonsSceneInitialized(ESonsScene scene)
    {
        if (!_ready)
            return;
        Core.InGame = scene is ESonsScene.Game or ESonsScene.Loading;
        Core.Safe(HelpPage.CloseNow);
        if (scene == ESonsScene.Title)
        {
            Characters.Forget();
            Core.Safe(PauseBar.Clear);
            Core.Safe(Title.Enter);
            return;
        }
        if (scene == ESonsScene.Game)
            Core.Safe(Characters.Read);
        Core.Safe(Title.Leave);
    }

    public void OnUpdate()
    {
        if (!_ready)
            return;
        Core.Safe(Title.Tick);
        Core.Safe(Face.Tidy);
        Core.Safe(Loading.Tick);
        Core.Safe(HelpPage.Tick);
        Core.Safe(PauseBar.Tick);
        Core.Safe(() => Characters.Update(Time.unscaledTime));
    }
}
