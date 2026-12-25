using Sons.Gameplay;
using Sons.Items.Core;
using PlayerState = Sons.Player.PlayerState;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ExpandedCore;

/// <summary>
/// The blueprint of the 3D printer. The only way to it is to print it: every laptop of the game offers it for 100 ml of resin.
/// Taking it opens the page in the book in the game's own way for pages that have to be found, for the player who takes it.
/// </summary>
internal static class PrinterPaper
{
    public const int Resin = 100;
    public const int Job = 8390751; // Saved in worlds and sent between players: never change it.
    private const float PrintSeconds = 60f;
    private const string PageKey = "DiscoverablePageUnlocked_"; // The game's own, with the number of the item behind it.
    private const float Width = 0.3f;
    private const float Height = 0.21f;
    private const float PrintedScale = 0.6f;
    private const float Tilt = -40f;

    private static Mesh _mesh;
    private static Material _material;
    private static PrintedItemBlueprint _job;
    private static CheckIfDiscoveredBlueprintOwned _finder;

    /// <summary>True when this player has the page.</summary>
    public static bool PageIsOpen => PlayerState.TryGetInstance(out var state) && state.GetBool(PageKey + PrinterItems.Paper, false);

    public static bool Known => _job;

    public static void Reset() => _finder = null;

    /// <summary>A slightly bent sheet, to be seen from both sides.</summary>
    public static GameObject Model()
    {
        if (!_mesh)
            _mesh = MakeMesh();
        if (!_material)
        {
            _material = new Material(Shader.Find("HDRP/Lit")) { name = "ExpandedPrinterPaper", hideFlags = HideFlags.HideAndDontSave };
            _material.SetTexture("_BaseColorMap", PrinterItems.Picture("PrinterPaper"));
            _material.SetFloat("_Smoothness", 0.2f);
            _material.SetFloat("_Metallic", 0f);
        }

        var model = new GameObject("PrinterPaperModel");
        var sheet = new GameObject("Sheet");
        sheet.AddComponent<MeshFilter>().sharedMesh = _mesh;
        sheet.AddComponent<MeshRenderer>().sharedMaterial = _material;
        sheet.transform.SetParent(model.transform, false);
        return model;
    }

    private static Mesh MakeMesh()
    {
        const int across = 12;
        const float bend = 0.012f;
        var points = new List<Vector3>();
        var texture = new List<Vector2>();
        var corners = new List<int>();
        for (var side = 0; side < 2; side++)
        {
            var first = points.Count;
            for (var i = 0; i <= across; i++)
            {
                var t = i / (float)across;
                var middle = 2f * t - 1f;
                for (var row = 0; row < 2; row++)
                {
                    points.Add(new Vector3((t - 0.5f) * Width, 0.002f + bend * middle * middle, (row - 0.5f) * Height));
                    texture.Add(new Vector2(t, row));
                }
            }

            for (var i = 0; i < across; i++)
            {
                var a = first + i * 2;
                corners.AddRange(side == 0 ? new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 } : new[] { a, a + 2, a + 1, a + 2, a + 3, a + 1 });
            }
        }

        var mesh = new Mesh { name = "ExpandedPrinterPaper", vertices = points.ToArray(), uv = texture.ToArray(), triangles = corners.ToArray(), hideFlags = HideFlags.HideAndDontSave };
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Puts the blueprint into the list of a laptop, or takes it out when the host switched the feature off.
    /// Has to be done before the game looks for a print job by its number, on every PC.
    /// </summary>
    public static void Offer(Resin3dPrinterLaptop laptop)
    {
        var offers = laptop ? laptop._availableBlueprints : null;
        if (offers == null || offers.Count == 0)
            return;
        if (!_job && !Make(offers))
            return;
        var at = -1;
        for (var i = 0; i < offers.Count; i++)
        {
            if (offers[i] && offers[i].Id == Job)
                at = i;
        }

        if (Settings.PrintersOn == at >= 0)
            return;
        if (at < 0)
        {
            offers.Add(_job);
            return;
        }

        var printer = laptop._connectedPrinter;
        if (printer && (printer.IsPrinting || printer.HasCompletedPrintsOnTheBed))
            return; // Somebody still gets this one.
        offers.RemoveAt(at);
        if (laptop._currentBlueprintIndex >= offers.Count)
            laptop._currentBlueprintIndex = 0;
    }

    /// <summary>A copy of one of the game's own prints with other looks and another item, so that everything around it works as for those.</summary>
    private static bool Make(Il2CppSystem.Collections.Generic.List<PrintedItemBlueprint> offers)
    {
        PrinterItems.Register();
        if (!ItemTools.IsItemRegistered(PrinterItems.Paper))
            return false;
        PrintedItemBlueprint model = null;
        var best = (Special: 2, Resin: 0);
        for (var i = 0; i < offers.Count; i++)
        {
            var offer = offers[i];
            var item = offer && offer._printedItem ? offer._printedItem.GetComponentInChildren<PickUp>(true) : null;
            var data = item ? ItemDatabaseManager.ItemById(item._itemId) : null;
            if (!data)
                continue;
            // Things that do something of their own are bad to copy.
            var special = data.IsGPSLocator || data.IsVolumeContainer || data.HasVisualVariant || offer._positions is not { Count: 1 };
            var fit = (Special: special ? 1 : 0, Resin: offer.RequiredResin);
            if (fit.CompareTo(best) >= 0)
                continue;
            best = fit;
            model = offer;
        }

        if (!model)
        {
            CoreLog.Fail("printers: none of the game's prints can be copied for the blueprint");
            return false;
        }

        var thing = Object.Instantiate(model._printedItem, PrinterItems.Holder);
        thing.name = "PrintedPrinterPaper";
        var place = PrinterItems.BoundsOf(thing.transform)?.center ?? Vector3.zero;
        var pickup = thing.GetComponentInChildren<PickUp>(true);
        pickup._itemId = PrinterItems.Paper;
        pickup._itemDataCached = ItemDatabaseManager.ItemById(PrinterItems.Paper);
        pickup.ItemInstance = null;
        var layer = pickup._itemRenderable ? pickup._itemRenderable.gameObject.layer : pickup.gameObject.layer;
        if (pickup._itemRenderable)
            Object.DestroyImmediate(pickup._itemRenderable);
        foreach (var part in thing.GetComponentsInChildren<Endnight.Rendering.AssetReferenceRenderable>(true))
            Object.DestroyImmediate(part);
        foreach (var part in thing.GetComponentsInChildren<LODGroup>(true))
            Object.DestroyImmediate(part);
        foreach (var part in thing.GetComponentsInChildren<MeshRenderer>(true))
        {
            part.enabled = false;
            Object.DestroyImmediate(part);
        }

        var sheet = Model();
        foreach (var part in sheet.GetComponentsInChildren<Transform>(true))
            part.gameObject.layer = layer;
        sheet.transform.SetParent(thing.transform, false);
        // Where the copied thing was, leaning, to be seen from the front and from above.
        sheet.transform.localPosition = place;
        sheet.transform.localRotation = Quaternion.Inverse(model._printPlateRotationOffset) * Quaternion.Euler(Tilt, 0f, 0f);
        var scale = model._printPlateScale;
        sheet.transform.localScale = new Vector3(Shrink(scale.x), Shrink(scale.y), Shrink(scale.z));

        _job = Object.Instantiate(model);
        _job.name = "PrinterPaperPrint";
        _job.hideFlags = HideFlags.HideAndDontSave;
        _job._id = Job;
        _job._name = PrinterItems.NameOf(PrinterItems.Paper);
        _job._translationKey = $"I_{PrinterItems.Paper}";
        _job._iconTexture = PrinterItems.Picture("PrinterPaperIcon");
        _job._printedItem = thing;
        _job._requiredResinVolume = Resin;
        _job._totalPrintTime = PrintSeconds;
        while (_job._positions.Count > 1)
            _job._positions.RemoveAt(_job._positions.Count - 1);
        CoreLog.Info(FormattableString.Invariant($"printers: the blueprint is printed like {model.Name} ({model.Id}, {model.RequiredResin} ml, {model.TotalPrintTime:0} s), size {scale.x:0.00}, middle {place.x:0.00} {place.y:0.00} {place.z:0.00}"));
        return true;
    }

    private static float Shrink(float scale) => PrintedScale / (Mathf.Abs(scale) < 0.01f ? 1f : scale);

    /// <summary>The game's part of the player that opens a page for an item and says so. Called again and again, the player is a new one after each start.</summary>
    public static void WatchInventory()
    {
        if (!LocalPlayer.Inventory || PageIsOpen)
            return;
        if (!_finder)
        {
            _finder = LocalPlayer.GameObject.GetComponentInChildren<CheckIfDiscoveredBlueprintOwned>(true);
            if (_finder && !_finder._blueprints.Contains(PrinterItems.Paper))
                _finder._blueprints.Add(PrinterItems.Paper);
        }

        // Got it before the game's part knew of it.
        if (LocalPlayer.Inventory.AmountOf(PrinterItems.Paper, true, false) > 0 && PlayerState.TryGetInstance(out var state))
        {
            state.Set(PageKey + PrinterItems.Paper, true);
            CoreLog.Info("printers: the page is open, the player had the blueprint already");
        }
    }
}
