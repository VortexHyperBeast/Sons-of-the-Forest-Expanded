using System.Reflection;
using HarmonyLib;
using Sons.Crafting;
using Sons.Crafting.Structures;
using Sons.Weapon;
using SonsSdk;
using TheForest.Player.Actions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ExpandedCore;

/// <summary>
/// The page in the game's building book. It is only there while the blueprint is known, at the very end. The game never gets
/// to place anything of it: choosing it starts <see cref="GyroPlacer"/>, so nothing of the mod ends up in the game's own data.
/// </summary>
internal static class GyroPage
{
    private const string TextKey = "EXPANDED_GYROCOPTER";
    private const string PageKey = "BlueprintBookPageIndex";
    private const int RecipeId = 7204519;

    private static StructureRecipe _recipe;
    private static BlueprintBookPageData _page;
    private static Texture2D _picture;

    /// <summary>The page in the book right now, for tests.</summary>
    public static string LastBook { get; private set; } = "the book was not opened yet";

    /// <summary>For a picture of it: the book opens on this page the next time.</summary>
    public static bool OpenOnOurs { get; set; }

    public static Texture2D Picture
    {
        get
        {
            if (_picture != null)
                return _picture;
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ExpandedCore.gyro-page.png") ?? throw new InvalidOperationException("the page picture is missing");
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            var bytes = copy.ToArray();
            _picture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "ExpandedGyroPage", hideFlags = HideFlags.DontUnloadUnusedAsset };
            ImageConversion.LoadImage(_picture, bytes);
            return _picture;
        }
    }

    /// <summary>For tests: a click on the drawing in the open book.</summary>
    public static string Choose()
    {
        var book = Object.FindObjectOfType<BlueprintBookController>();
        if (book == null || book._blueprintBookLayoutItems == null || book._blueprintBookLayoutItems.Count == 0)
            return "FAIL the book is not open";
        var pages = book._pages._pages;
        var open = book._currentPageIndex;
        if (open < 0 || open >= pages.Count || !IsOurs(pages[open]._topRecipe))
            return $"FAIL page {open} of {pages.Count} is open, not ours";
        book.OnInteractWithLayout(book._blueprintBookLayoutItems[0]);
        return "PASS clicked on it";
    }

    private static bool IsOurs(StructureRecipe recipe) => recipe != null && _recipe != null && recipe.Pointer == _recipe.Pointer;

    private static void PutIn(BlueprintBookController book)
    {
        var pages = book._pages._pages;
        var at = -1;
        for (var i = pages.Count - 1; i >= 0 && at < 0; i--)
        {
            if (IsOurs(pages[i]._topRecipe))
                at = i;
        }

        if (!Gyros.Known)
        {
            if (at >= 0)
                pages.RemoveAt(at);
        }
        else if (at < 0)
        {
            var pattern = pages[0];
            for (var i = 1; i < pages.Count && pattern._topRecipe == null; i++)
                pattern = pages[i];
            Make(pattern);
            pages.Add(_page);
        }

        // Without the mod, or in another world, the page that was open last may not exist.
        var state = TheForest.Utils.LocalPlayer.GameObject.GetComponentInChildren<Sons.Player.PlayerState>();
        if (state != null && OpenOnOurs && Gyros.Known)
            state.Set(PageKey, pages.Count - 1);
        OpenOnOurs = false;
        if (state != null && state.Get(PageKey, 0) >= pages.Count)
            state.Set(PageKey, 0);
        var table = LocalizationTools.ItemsTable;
        if (table != null && table.GetEntry(TextKey) == null)
            table.AddEntry(TextKey, "Gyrocopter");
        LastBook = $"{pages.Count} pages, ours {(Gyros.Known ? "is the last" : "is not in it")}";
    }

    private static void Make(BlueprintBookPageData pattern)
    {
        if (_recipe == null)
        {
            _recipe = Object.Instantiate(pattern._topRecipe);
            _recipe.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _recipe.name = "ExpandedGyrocopter";
            _recipe._id = RecipeId;
            _recipe._displayName = "Gyrocopter";
            _recipe._localizationId = TextKey;
            if (pattern._pageImage != null)
                CoreLog.Info($"gyrocopter: a page of the book is {pattern._pageImage.width} x {pattern._pageImage.height}");
        }

        _page = new BlueprintBookPageData { _pageImage = Picture, _pageTitleLocalizationId = TextKey, _topRecipe = _recipe, _bottomRecipe = null };
    }

    [HarmonyPatch(typeof(BlueprintBookController), nameof(BlueprintBookController.StartBlueprintSelectionMode))]
    internal static class OpenPatch
    {
        private static void Prefix(BlueprintBookController __instance)
        {
            try
            {
                PutIn(__instance);
            }
            catch (Exception e)
            {
                // The book has to open in any case.
                CoreLog.Fail($"gyrocopter: its page: {e}");
            }
        }
    }

    [HarmonyPatch(typeof(BlueprintBookController), nameof(BlueprintBookController.OnDisable))]
    internal static class ClosePatch
    {
        /// <summary>The number of the open page is kept in the world. Ours must not be: without the mod the book has one page less.</summary>
        private static void Postfix(BlueprintBookController __instance)
        {
            var state = __instance._playerData;
            if (state == null || _recipe == null || __instance._pages == null)
                return;
            var pages = __instance._pages._pages;
            var open = state.Get(PageKey, 0);
            if (open >= 0 && open < pages.Count && IsOurs(pages[open]._topRecipe))
                state.Set(PageKey, 0);
        }
    }

    [HarmonyPatch(typeof(BlueprintBookController), nameof(BlueprintBookController.CheckPageIsDiscovered))]
    internal static class DiscoveredPatch
    {
        private static bool Prefix(StructureRecipe recipe, ref bool newlyDiscovered, ref bool __result)
        {
            if (!IsOurs(recipe))
                return true;
            newlyDiscovered = false;
            __result = Gyros.Known;
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerStructurePlaceAction), nameof(PlayerStructurePlaceAction.EnterPlacementMode))]
    internal static class PlacePatch
    {
        private static bool Prefix(StructureRecipe recipe)
        {
            if (!IsOurs(recipe))
                return true;
            GyroPlacer.Begin();
            return false;
        }
    }
}
