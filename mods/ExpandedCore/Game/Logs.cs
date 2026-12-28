using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Items.Core;
using Sons.Multiplayer;
using Sons.Multiplayer.Client;
using TheForest.Items.Inventory;
using TheForest.Items.Special;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Players carry four logs instead of two. The game has no number for this: it counts the logs that lie ready, switched off, on the player's
/// shoulder. With two more of them there the game does all the rest itself, for four: picking up, dropping, building, storing, falling,
/// saving, and telling the other players. The arms stay as they are for two; whether the two new ones are drawn is each player's own setting.
/// </summary>
internal sealed class Logs : IFeature
{
    public const int LogId = 78;

    private const float LookEvery = 0.25f;

    public static readonly Type[] GameTypes = { typeof(HeldOnlyItemController), typeof(CoopHeldOnlyItemsController), typeof(PlayerInventory) };

    /// <summary>The logs on one player's shoulder: the game's own, and the same ones with ours behind them.</summary>
    private sealed class Pile
    {
        public readonly Il2CppReferenceArray<GameObject> Usual;
        public readonly Il2CppReferenceArray<GameObject> More;
        public bool Placed;
        private readonly List<Renderer> _drawn = new();
        private bool? _shown;

        public Pile(Il2CppReferenceArray<GameObject> usual)
        {
            Usual = usual;
            More = new Il2CppReferenceArray<GameObject>(Math.Max(LogPile.Most, usual.Length));
            for (var i = 0; i < More.Length; i++)
            {
                if (i < usual.Length)
                {
                    More[i] = usual[i];
                    continue;
                }

                var copy = UnityEngine.Object.Instantiate(usual[i % usual.Length], usual[i % usual.Length].transform.parent);
                copy.SetActive(false);
                copy.name = $"ExpandedLog{i + 1}";
                foreach (var collider in copy.GetComponentsInChildren<Collider>(true))
                    collider.enabled = false;
                _drawn.AddRange(copy.GetComponentsInChildren<Renderer>(true));
                More[i] = copy;
            }

            Show(false);
        }

        public void Show(bool wanted)
        {
            var show = wanted && Placed;
            if (_shown == show)
                return;
            _shown = show;
            foreach (var renderer in _drawn)
            {
                if (renderer != null)
                    renderer.forceRenderingOff = !show;
            }
        }

        /// <summary>Once, when both logs of the game lie on the shoulder.</summary>
        public void Place(Vector3 head)
        {
            if (Placed || Usual.Length < 2 || !Usual[0].activeInHierarchy || !Usual[1].activeInHierarchy)
                return;
            var (first, along) = Lies(Usual[0]);
            var (second, _) = Lies(Usual[1]);
            var way = LogPile.Step(ToPlain(first), ToPlain(second), ToPlain(along), ToPlain(head));
            var step = new Vector3(way.X, way.Y, way.Z);
            for (var i = Usual.Length; i < More.Length; i++)
            {
                var below = More[i - Usual.Length].transform;
                var copy = More[i].transform;
                copy.localRotation = below.localRotation;
                copy.position = below.position + step;
            }

            Placed = true;
            CoreLog.Info(FormattableString.Invariant($"logs: the game's two are {Vector3.Distance(first, second):0.00} m apart, {second.y - first.y:0.00} m of it up; ours lie {step.magnitude:0.00} m from them, {step.y:0.00} m of it up"));
        }

        /// <summary>The middle of a log and its direction.</summary>
        private static (Vector3 Middle, Vector3 Along) Lies(GameObject log)
        {
            var renderer = log.GetComponentInChildren<Renderer>(true);
            if (renderer == null)
                return (log.transform.position, log.transform.forward);
            var box = renderer.localBounds;
            var size = Vector3.Scale(box.size, renderer.transform.lossyScale);
            var longest = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
            return (renderer.transform.TransformPoint(box.center), renderer.transform.TransformDirection(longest));
        }

        private static System.Numerics.Vector3 ToPlain(Vector3 v) => new(v.x, v.y, v.z);
    }

    private static readonly Dictionary<int, Pile> Others = new();
    private static PlayerInventory _inventory;
    private static HeldOnlyItemController _carrier;
    private static HeldOnlyItemController.ControllerItemData _logs;
    private static Pile _pile;
    private static float _nextLook;
    private static ItemData _item;
    private static int _usualMost;

    public string Name => "logs";
    public float Rest => 0.1f;

    public string Doing { get; private set; } = "";

    private static bool On => Session.Ready && Settings.FourLogsOn;

    private static int Carried => _carrier._heldItemId == LogId ? _carrier._heldCount : 0;

    public bool Prepare()
    {
        if (!LocalPlayer.IsInWorld)
            return false;
        Find();
        return true;
    }

    public void Reset()
    {
        Others.Clear();
        if (_item != null)
            _item._maxAmount = _usualMost;
        (_inventory, _carrier, _logs, _pile, _nextLook, _item) = (null, null, null, null, 0f, null);
    }

    public void Update(float now)
    {
        if (now < _nextLook || !LocalPlayer.IsInWorld)
            return;
        _nextLook = now + LookEvery;
        Doing = "own logs";
        if (!Find())
            return;
        SetRoom(LogPile.Room(On, _pile.Usual.Length, Carried));
        if (Carried >= 2 && !LocalPlayer.IsInMidAction)
            _pile.Place(LocalPlayer.MainCamTr.position);
        _pile.Show(Settings.ShowFourLogs.Value);
        if (!BoltNetwork.isRunning)
            return;
        Doing = "logs of the others";
        LookAtOthers();
    }

    private static bool Find()
    {
        var inventory = LocalPlayer.Inventory;
        if (inventory == null)
            return false;
        if (_carrier != null && _inventory == inventory)
            return true;
        var carrier = inventory.HeldOnlyItemController?.TryCast<HeldOnlyItemController>();
        return carrier != null && Take(carrier, inventory);
    }

    private static bool Take(HeldOnlyItemController carrier, PlayerInventory inventory)
    {
        if (_carrier == carrier && _pile != null)
        {
            _inventory = inventory;
            return true;
        }

        var logs = carrier.GetControlledItem(LogId);
        if (logs == null || logs._held == null || logs._held.Length == 0)
            throw new InvalidOperationException("the logs on the player's shoulder were not found");
        (_inventory, _carrier, _logs, _pile) = (inventory, carrier, logs, new Pile(logs._held));
        if (_item == null)
        {
            _item = ItemDatabaseManager.ItemById(LogId);
            _usualMost = _item._maxAmount;
        }

        CoreLog.Info($"logs: the game has room for {_pile.Usual.Length}, the most of the item is {_usualMost}");
        return true;
    }

    private static void SetRoom(int room)
    {
        if (_logs._held.Length != room)
            _logs._held = room > _pile.Usual.Length ? _pile.More : _pile.Usual;
        // Holders and sleds ask the item how many somebody may have, and drop the log they give when it is too many. 0 is no limit.
        var most = _usualMost > 0 ? Math.Max(_usualMost, room) : _usualMost;
        if (_item._maxAmount != most)
            _item._maxAmount = most;
    }

    private static void LookAtOthers()
    {
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || !entity.isAttached || entity.isOwner)
                continue;
            var key = entity.GetInstanceID();
            if (!Others.TryGetValue(key, out var pile))
            {
                var logs = LogsOf(entity);
                if (logs == null)
                    continue;
                Others[key] = pile = new Pile(logs._visuals);
                logs._visuals = pile.More;
            }

            if (!pile.Placed && pile.Usual[0] != null)
                pile.Place(entity.transform.position + Vector3.up * 1.7f);
            pile.Show(Settings.ShowFourLogs.Value);
        }
    }

    private static CoopHeldOnlyItemsController.HeldOnlyItemData LogsOf(BoltEntity player)
    {
        var shown = player.GetComponentInChildren<CoopHeldOnlyItemsController>(true);
        if (shown == null)
            return null;
        foreach (var item in shown._heldOnlyItems)
        {
            if (item._itemId == LogId && item._visuals is { Length: > 0 })
                return item;
        }

        return null;
    }

    /// <summary>
    /// The game puts the saved logs back one by one, long before the host's settings are known here.
    /// Without room the third and fourth would be gone.
    /// </summary>
    [HarmonyPatch(typeof(HeldOnlyItemController), nameof(HeldOnlyItemController.Sons_Save_ISaveGameSerializer_TheForest_Items_Special_HeldOnlyItemController_HeldOnlyItemSaveData__OnDeserialize))]
    internal static class LoadPatch
    {
        private static void Prefix(HeldOnlyItemController __instance, HeldOnlyItemController.HeldOnlyItemSaveData data)
        {
            try
            {
                if (data == null || data.ItemId != LogId)
                    return;
                if (Take(__instance, null) && data.Count > _pile.Usual.Length)
                    SetRoom(LogPile.Most);
                CoreLog.Info($"logs: {data.Count} were saved, room for {_logs._held.Length}");
            }
            catch (Exception e)
            {
                CoreLog.Fail($"logs, loading: {e}");
            }
        }
    }

    // ---- tests ----

    /// <summary>What another player carries as this PC sees it: the number that came over the network, and how many are drawn.</summary>
    private static (int Count, int Drawn)? Partner()
    {
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || !entity.isAttached || entity.isOwner)
                continue;
            var state = entity.GetState<IPlayerState>();
            var logs = LogsOf(entity);
            var drawn = logs == null ? -1 : logs._visuals.Count(v => v != null && v.activeInHierarchy && v.GetComponentsInChildren<Renderer>().Any(r => !r.forceRenderingOff));
            return (state.HeldOnlyItemId == LogId ? state.HeldOnlyItemCount : 0, drawn);
        }

        return null;
    }

    internal static string Test(string text)
    {
        if (!LocalPlayer.IsInWorld || !Find())
            return "FAIL not in a world";
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : LogPile.Most;
        var state = $"carries {Carried}, room for {_logs._held.Length} (the game: {_pile.Usual.Length}), {(On ? "on" : "off")}, new ones {(_pile.Placed ? "placed" : "not placed yet")} and {(Settings.ShowFourLogs.Value ? "shown" : "hidden")}, item {_item.Name}, most {_item.MaxAmount} (the game: {_usualMost})";
        switch (words.FirstOrDefault())
        {
            case "status":
                foreach (var item in _carrier._heldOnlyItems)
                    CoreLog.Info($"logs: the game's room for item {item._itemId}: {item._held.Length}");
                return $"INFO {state}{(Partner() is { } seen ? $"; the partner carries {seen.Count}, {seen.Drawn} drawn" : "")}";
            case "on":
            case "off":
                if (BoltNetwork.isClient)
                    return "FAIL the host's setting counts";
                Settings.FourLogs.Value = words[0] == "on";
                return $"PASS four logs {words[0]}";
            case "show":
                Settings.ShowFourLogs.Value = words.LastOrDefault() == "on";
                return $"PASS the third and fourth log are {(Settings.ShowFourLogs.Value ? "shown" : "hidden")} on this PC";
            case "room":
                return $"{(_logs._held.Length == number ? "PASS" : "FAIL")} {state}";
            case "carried":
                return $"{(Carried == number ? "PASS" : "FAIL")} {state}";
            case "partner":
                var partner = Partner();
                return partner == null ? "FAIL no other player" : $"{(partner.Value.Count == number ? "PASS" : "FAIL")} the partner carries {partner.Value.Count}, {partner.Value.Drawn} drawn";
            case "saved":
                return Saved();
            default:
                return "FAIL core logs status, on, off, show on, show off, room 4, carried 4, partner 4, saved";
        }
    }

    /// <summary>Saves and loads what is on the shoulder with the game's own functions, as if there was no room yet.</summary>
    private static string Saved()
    {
        var before = Carried;
        var data = _carrier.Sons_Save_ISaveGameSerializer_TheForest_Items_Special_HeldOnlyItemController_HeldOnlyItemSaveData__OnSerialize();
        if (data == null || data.Count != before)
            return $"FAIL {data?.Count} of {before} would be saved";
        foreach (var log in _pile.More)
            log.SetActive(false);
        _logs._held = _pile.Usual;
        _carrier.Sons_Save_ISaveGameSerializer_TheForest_Items_Special_HeldOnlyItemController_HeldOnlyItemSaveData__OnDeserialize(data);
        return $"{(before > 0 && Carried == before ? "PASS" : "FAIL")} {before} saved, {Carried} loaded again";
    }
}
