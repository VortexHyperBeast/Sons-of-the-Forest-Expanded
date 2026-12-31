using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// What the player is looking at. The game's <see cref="LocalPlayer.IsInWorld"/> only means the plain view: it is false while the inventory, the food bag
/// at a fire or the building book is open, and in the scene after dying.
/// </summary>
internal static class PlayerView
{
    /// <summary>In the world, also with the inventory or the food bag open.</summary>
    public static bool IsPlaying => LocalPlayer.CurrentView is PlayerInventory.PlayerViews.World or PlayerInventory.PlayerViews.Inventory
        or PlayerInventory.PlayerViews.ClosingInventory or PlayerInventory.PlayerViews.GrabBag;

    /// <summary>The world is not there yet.</summary>
    public static bool IsLoading => LocalPlayer.CurrentView is PlayerInventory.PlayerViews.Loading or PlayerInventory.PlayerViews.PlaneCrash;

    /// <summary>
    /// The player is in a loaded world, whatever is open: inventory, building book, menu, the scene after dying. What the host decides for everybody
    /// has to go on then, because the world does. On a dedicated server nobody sits: there it is the world alone. Only buttons, prompts and windows need the plain view.
    /// </summary>
    public static bool IsThere => Server.IsDedicated ? Server.WorldIsUp : LocalPlayer._instance != null && LocalPlayer.Transform != null && !IsLoading;

    /// <summary>For <see cref="IFeature.Prepare"/>: the world has loaded.</summary>
    public static bool MayPrepare => Server.IsDedicated ? Server.WorldIsUp : LocalPlayer.IsInWorld;

    /// <summary>A place to try things out at while the world loads: that of the player, or on a dedicated server just anywhere.</summary>
    public static Vector3 Here => Server.IsDedicated ? Vector3.zero : LocalPlayer.Transform.position;

    /// <summary>For tests: "windows close" closes all windows of this mod.</summary>
    public static string Test(string text)
    {
        if (text != "close")
            return "FAIL core windows close";
        MapScreen.CloseNow();
        CartScreen.CloseNow();
        TradeScreen.CloseNow();
        KelvinScreen.CloseNow();
        return "PASS closed";
    }

    private static Vector3 _staredAt;
    private static int _staredIn = -10;

    /// <summary>A test looks at something, called in every frame. Only the camera turns, which is enough for our buttons: they ask it in the same frame.</summary>
    public static void Stare(Vector3 place)
    {
        (_staredAt, _staredIn) = (place, Time.frameCount);
        LocalPlayer.MainCamTr.LookAt(place);
    }

    /// <summary>For a picture the player's own look has to turn as well: the game undoes the camera's before it draws.</summary>
    public static string Turn()
    {
        // In the main menu there is no camera of the player to ask.
        if (Time.frameCount - _staredIn > 1 || _staredAt - LocalPlayer.MainCamTr.position is not { sqrMagnitude: > 0.01f } way)
            return "INFO no test looks at anything";
        LocalPlayer.SetLookRotation(Quaternion.LookRotation(way), false, false);
        return "PASS turned";
    }
}
