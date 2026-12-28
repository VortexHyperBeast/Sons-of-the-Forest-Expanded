using TheForest.Items.Inventory;
using TheForest.Utils;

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
}
