using HarmonyLib;
using Sons.Input;
using Sons.Item;
using Sons.Items.Core;
using Sons.Multiplayer;
using Sons.Multiplayer.Client;
using Sons.Weapon;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// The torch in the left hand. It is made once as in the game and never used up; the right hand stays free.
/// The item itself always stays in the inventory: the game goes on holding its lighter there, which <see cref="TorchOutfit"/> dresses as a torch.
/// So nothing can be lost or doubled by saving, dying or leaving. The host tells everybody who holds one.
/// </summary>
internal sealed class Torch : IFeature
{
    private const string SharedName = "torches";
    private const string Request = "torch";
    private const float LookEvery = 0.1f;
    private const float OthersEvery = 0.25f;
    private const float EquipFor = 8f;
    private const float SettleFor = 3f; // The game may still be putting the torch of the right hand away, and the lighter with it.
    private const float EquipEvery = 0.8f;
    private const float TakeOverEvery = 2f;
    private const float KeepEvery = 0.25f;
    private const string StrikeSound = "event:/combat/molotov_light";

    public static readonly Type[] GameTypes = TorchOutfit.GameTypes.Concat(new[]
    {
        typeof(PlayerInventory), typeof(Sons.Inventory.ItemInstance), typeof(CoopPlayerRemoteSetup), typeof(Sons.Player.InventoryProps), typeof(MultiplayerUtilities), typeof(HeldControllerBase),
    }).ToArray();

    private static readonly TorchFlame Flame = new();
    private static readonly Dictionary<string, string> Guests = new();
    private static readonly Dictionary<ulong, TorchOutfit> Others = new();

    private static int _torchId;
    private static int _lighterId;
    private static bool _ready;
    private static bool _want;
    private static bool _ours;
    private static bool _dressed;
    private static TorchOutfit _mine;
    private static float _nextLook;
    private static float _nextOthers;
    private static float _nextKeep;
    private static float _nextEquip;
    private static float _nextTakeOver;
    private static float _equipUntil;
    private static string _state = "";
    private static string _told = "";
    private static string _doing = "";

    public string Name => "torch";
    public float Rest => _want || _mine != null ? 0f : 0.1f;

    public string Doing => _doing;

    public static void Patch(HarmonyLib.Harmony harmony) =>
        harmony.Patch(AccessTools.Method(typeof(PlayerInventory), nameof(PlayerInventory.ToggleLeftHandItem)), prefix: new HarmonyMethod(typeof(Torch), nameof(Toggled)));

    /// <summary>The key for the lighter always means the lighter: it puts the torch away, or takes out the plain lighter.</summary>
    private static void Toggled(int __0)
    {
        if (!_ours && _ready && __0 == _lighterId)
            Forget();
    }

    public static void ListenToGuests() => Session.OnRequest(Request, (guest, text) =>
    {
        if (TorchList.IsState(text))
            Guests[guest] = text;
    });

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare)
            return false;
        if (Server.IsDedicated)
            return true;
        _lighterId = PlayerInventory.GetPrimaryLighterId();
        foreach (var item in ItemDatabaseManager.Items)
        {
            if (item == null || item.Name != "Torch")
                continue;
            _torchId = item._id;
            _ready = TorchOutfit.MakeTemplate(item);
            break;
        }

        if (_ready)
            CoreLog.Info($"torch: item {_torchId}, lighter {_lighterId}, copy ready");
        else
            CoreLog.Fail($"torch: item {_torchId} has no model to hold, the left hand stays as in the game");
        return true;
    }

    public void Update(float now)
    {
        if (Server.IsDedicated)
        {
            if (!Session.Ready || now < _nextOthers)
                return;
            _nextOthers = now + OthersEvery;
            Tell();
            return;
        }

        if (!_ready || !Session.Ready)
            return;
        if (_mine != null)
        {
            if (_mine.Alive)
                _mine.Dim();
            else
                _mine = null;
        }

        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            _doing = "own torch";
            Look(now);
        }

        if (now < _nextOthers)
            return;
        _nextOthers = now + OthersEvery;
        _doing = "torches of others";
        Tell();
        Dress(now);
    }

    public void Reset()
    {
        _mine = null;
        Others.Clear();
        Guests.Clear();
        TorchOutfit.Forget();
        Forget();
        _ready = false;
        _equipUntil = _nextLook = _nextOthers = _nextTakeOver = 0f;
        _state = _told = "";
    }

    // ---- this player ----

    private static bool Free => LocalPlayer.IsInWorld && !LocalPlayer.IsInInventory && !LocalPlayer.IsInMidAction && !LocalPlayer.IsUnderwater &&
                                LocalPlayer.Inventory.CurrentView == PlayerInventory.PlayerViews.World;

    /// <summary>The key: takes the torch out, or puts it away.</summary>
    public static void Switch()
    {
        if (!_ready || !Session.Ready || !Settings.LeftTorch.Value || !Free || Typing)
            return;
        if (_want && _mine != null)
            PutAway();
        else if (Take() is { } problem)
            SonsTools.ShowMessage(problem, 4f);
    }

    private static bool Typing => InputSystem.GetState(InputState.Chat) || InputSystem.GetState(InputState.Console) || InputSystem.GetState(InputState.TextInput);

    /// <returns>Why not, or null.</returns>
    private static string Take()
    {
        var inventory = LocalPlayer.Inventory;
        if (inventory.AmountOf(_torchId, true, true) == 0)
            return "Craft a torch first. You only ever need one.";
        if (inventory.AmountOf(_lighterId, true, true) == 0)
            return "You need your lighter to light the torch.";
        _want = true;
        _dressed = false;
        _equipUntil = Time.realtimeSinceStartup + EquipFor;
        _nextEquip = 0f;
        return null;
    }

    /// <summary>The hands were stuck and are free again: whoever carried the torch gets it back.</summary>
    public static void ComeBack()
    {
        if (_want && _mine == null)
            _equipUntil = Time.realtimeSinceStartup + EquipFor;
    }

    private static void PutAway()
    {
        Forget();
        if (LocalPlayer.Inventory.IsLeftHandHolding(_lighterId))
            Toggle();
    }

    private static void Forget()
    {
        _want = false;
        _equipUntil = 0f;
        Flame.PutAway();
    }

    /// <summary>As if the player pressed the lighter's key, with all the game's own checks and animations.</summary>
    private static void Toggle()
    {
        _ours = true;
        try
        {
            LocalPlayer.Inventory.ToggleLeftHandItem(_lighterId);
        }
        finally
        {
            _ours = false;
        }
    }

    private static void Look(float now)
    {
        if (LocalPlayer._instance == null || LocalPlayer.Inventory == null)
            return;
        var inventory = LocalPlayer.Inventory;
        if (!Settings.LeftTorch.Value)
        {
            if (_want)
                Forget();
        }
        else
        {
            TakeOver(inventory, now);
            if (_want && inventory.AmountOf(_torchId, true, true) == 0)
                Forget(); // Dropped or given away.
        }

        var lighter = _want ? LighterInHand(inventory) : null;
        if (_want && lighter == null && now < _equipUntil && now >= _nextEquip && Free && (!_dressed || inventory.IsLeftHandEmpty()))
        {
            _nextEquip = now + EquipEvery;
            Toggle();
        }

        if (_mine != null && !_mine.Fits(lighter))
        {
            _mine.Undress();
            _mine = null;
        }

        if (lighter != null && _mine == null)
        {
            if (!_dressed)
                _equipUntil = now + SettleFor;
            _dressed = true;
            _mine = new TorchOutfit(lighter, LocalPlayer.Animator, true, now);
        }

        switch (Flame.Update(now, _mine != null, LocalPlayer.IsUnderwater || _mine == null && LocalPlayer.InWater))
        {
            case FlameStep.Strike:
                FMODCommon.PlayOneshot(StrikeSound, lighter.transform);
                break;
            case FlameStep.Light:
                _mine.Burn(true, now);
                break;
            case FlameStep.Out:
                _mine.Burn(false, now);
                break;
        }

        if (_mine != null && now >= _nextKeep)
        {
            _nextKeep = now + KeepEvery;
            _mine.Keep(now);
        }

        _state = _mine == null ? "" : Flame.Lit ? TorchList.Burns : TorchList.Held;
    }

    /// <summary>However the torch got into the right hand (inventory, quick select, just made): it goes to the left one.</summary>
    private static void TakeOver(PlayerInventory inventory, float now)
    {
        var right = inventory.RightHandItem;
        if (right == null || right._itemID != _torchId || now < _nextTakeOver || !Free)
            return;
        var held = right.ItemObject == null ? null : right.ItemObject.GetComponent<HeldControllerBase>();
        if (held == null || held.IsFirstLookRunning || !held.IsItemIdle())
            return;
        _nextTakeOver = now + TakeOverEvery;
        if (Take() != null)
            return; // No lighter: it stays a torch of the game.
        inventory.StashRightHandItem(true, false, false);
    }

    private static PlasmaLighterController LighterInHand(PlayerInventory inventory)
    {
        var left = inventory.LeftHandItem;
        if (left == null || left._itemID != _lighterId || left.ItemObject == null || !left.ItemObject.activeInHierarchy)
            return null;
        return left.ItemObject.GetComponentInChildren<PlasmaLighterController>();
    }

    // ---- everybody ----

    /// <summary>The guest tells the host, the host tells everybody. Only the host decides which player a guest is.</summary>
    private static void Tell()
    {
        if (BoltNetwork.isClient)
        {
            if (_told != _state && Session.Ask(Request, _state))
                _told = _state;
            return;
        }

        if (!BoltNetwork.isRunning)
            return;
        var torches = new List<(ulong, string)>();
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || !entity.isAttached)
                continue;
            var state = entity.isOwner ? _state : entity.source == null ? "" : Guests.GetValueOrDefault($"guest {entity.source.ConnectionId}", "");
            if (state != "" && torches.All(t => t.Item1 != entity.networkId.PackedValue))
                torches.Add((entity.networkId.PackedValue, state));
        }

        var me = LocalPlayer.Entity;
        if (_state != "" && me != null && me.isAttached && torches.All(t => t.Item1 != me.networkId.PackedValue))
            torches.Add((me.networkId.PackedValue, _state));
        var text = TorchList.Pack(torches);
        if (text != (Session.State.Get(SharedName) ?? ""))
            Session.State.Set(SharedName, text);
    }

    private static void Dress(float now)
    {
        var text = BoltNetwork.isRunning ? Session.State.Get(SharedName) : null;
        if (string.IsNullOrEmpty(text) && Others.Count == 0)
            return;
        var torches = TorchList.Unpack(text);
        var seen = new HashSet<ulong>();
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || !entity.isAttached || entity.isOwner || !torches.TryGetValue(entity.networkId.PackedValue, out var burns))
                continue;
            var id = entity.networkId.PackedValue;
            var setup = entity.GetComponentInChildren<CoopPlayerRemoteSetup>();
            var hand = setup == null || setup._inventoryProps == null ? null : setup._inventoryProps._leftHeldParent;
            var lighter = hand == null ? null : hand.GetComponentInChildren<PlasmaLighterController>();
            if (lighter == null)
                continue; // Between two items, or too far away to be drawn.
            seen.Add(id);
            if (Others.TryGetValue(id, out var torch) && !torch.Fits(lighter))
            {
                torch.Undress();
                Others.Remove(id);
                torch = null;
            }

            if (torch == null)
                Others[id] = torch = new TorchOutfit(lighter, setup._playerAnimator, false, now);
            torch.Burn(burns, now);
            torch.Keep(now);
        }

        foreach (var id in Others.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            Others[id].Undress();
            Others.Remove(id);
        }
    }

    // ---- tests ----

    private const string Help = "FAIL core torch take, away, held, gone, status, others, nobody, owned 1, on, off, seat, pose X Y Z RX RY RZ, placed ...";

    public static string Test(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.FirstOrDefault() == "placed")
            return PlacedTorches.Test(words.Skip(1).FirstOrDefault() ?? "status");
        if (!_ready)
            return "FAIL the torch is not ready";
        var inventory = LocalPlayer.Inventory;
        var right = inventory.RightHandItem;
        var hands = $"right hand {(right == null ? "empty" : right.Data?.Name)}, left hand {inventory.LeftHandItem?.Data?.Name ?? "empty"}, torches owned {inventory.AmountOf(_torchId, true, true)}";
        switch (words.FirstOrDefault())
        {
            case "take":
                return Take() is { } problem ? $"FAIL {problem}" : $"PASS takes it out; {hands}";
            case "away":
                PutAway();
                return $"PASS puts it away; {hands}";
            case "held":
                if (_mine == null || !Flame.Lit || right != null && right._itemID == _torchId)
                    return $"FAIL no burning torch in the left hand; wanted {_want}, {hands}";
                return $"{(_mine.Wrong() is { } wrong ? $"FAIL {wrong};" : "PASS")} {_mine.Describe()}; {hands}";
            case "gone":
                return _mine == null ? $"PASS no torch in the left hand; {hands}" : $"FAIL it is still held; {hands}";
            case "status":
                return $"INFO wanted {_want}, {(_mine == null ? "not held" : _mine.Describe())}; {hands}; players with a torch: {Session.State.Get(SharedName)}, drawn {Others.Count}";
            case "others":
                var lit = Others.Values.Where(o => o.Alive && o.Lit).ToList();
                var bad = lit.Select(o => o.Wrong()).FirstOrDefault(w => w != null);
                return lit.Count == 0 ? $"FAIL no other player with a burning torch is drawn, {Others.Count} held, the host says \"{Session.State.Get(SharedName)}\""
                    : $"{(bad == null ? "PASS" : $"FAIL {bad};")} {string.Join("; ", lit.Select(o => o.Describe()))}";
            case "nobody":
                return Others.Count == 0 ? "PASS no torch of another player is drawn" : $"FAIL {Others.Count} torch(es) of others";
            case "owned":
                var owned = inventory.AmountOf(_torchId, true, true);
                return $"{(owned.ToString() == words.LastOrDefault() ? "PASS" : "FAIL")} {hands}";
            case "on" or "off":
                Settings.LeftTorch.Value = words[0] == "on";
                return $"PASS torch in the left hand: {words[0]}";
            case "seat":
                _mine?.Reseat();
                return _mine == null ? "FAIL take it out first" : $"INFO {_mine.Describe()}";
            case "pose":
                var numbers = words.Skip(1).Select(w => float.TryParse(w, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : float.NaN).ToArray();
                if (_mine == null || numbers.Length != 6 || numbers.Any(float.IsNaN))
                    return "FAIL take it out first, then: core torch pose X Y Z RX RY RZ (metres, degrees)";
                _mine.Adjust(new Vector3(numbers[0], numbers[1], numbers[2]), new Vector3(numbers[3], numbers[4], numbers[5]));
                return $"PASS {_mine.Describe()}";
            default:
                return Help;
        }
    }
}
