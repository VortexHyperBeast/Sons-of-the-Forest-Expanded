using RedLoader;
using RedLoader.Utils;
using Sons.Gui;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace SotfExpanded.Shared;

/// <summary>
/// When loading a world is refused, the game goes on with an empty new world under the refused world's number.
/// From that moment nothing may be saved, and the player goes back to the main menu with an explanation.
/// Built into each mod that can refuse a world.
/// </summary>
internal static class BlockedLoad
{
    private const float AfterSpawn = 4f; // Quitting in the middle of loading is asking for trouble.
    private const float RetryEvery = 30f;
    private const float MessageDelay = 2f;

    private static bool _blocked;
    private static float _quitAt;
    private static string _message;
    private static float _showAt;
    private static bool _atTitle;

    /// <summary>True until the main menu is back. Every save has to be refused while it is.</summary>
    public static bool Active => _blocked;

    public static void Block(string message)
    {
        _blocked = true;
        _atTitle = false;
        _quitAt = 0;
        _message = message;
        RLog.Warning($"world refused, back to the main menu: {message}");
    }

    public static void AtTitle()
    {
        _blocked = false;
        _atTitle = true;
        _showAt = Time.realtimeSinceStartup + MessageDelay;
    }

    /// <summary>Call every frame.</summary>
    public static void Update()
    {
        if (_message == null)
            return;
        var now = Time.realtimeSinceStartup;
        if (_blocked)
        {
            // Nobody is there to read a message or to go to a menu, and guests would play for hours in a world that is never saved.
            if (LoaderEnvironment.IsDedicatedServer)
            {
                RLog.Error($"{_message} This server stops now, nothing was changed in the saved world.");
                _message = null;
                Application.Quit();
                return;
            }

            if (LocalPlayer._instance == null)
                return;
            if (_quitAt == 0)
                _quitAt = now + AfterSpawn;
            if (now < _quitAt)
                return;
            _quitAt = now + RetryEvery;
            SonsTools.ShowMessage($"{_message} Going back to the main menu.", 10f);
            PauseMenu.QuitToTitleSkipConfirm();
        }
        else if (_atTitle && now >= _showAt)
        {
            Box.Show("World not loaded", _message + "\n\nNothing was changed in the saved world.");
            _message = null;
        }
    }
}
