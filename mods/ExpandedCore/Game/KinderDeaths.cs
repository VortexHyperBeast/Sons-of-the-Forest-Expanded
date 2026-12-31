using System.Globalization;
using HarmonyLib;
using Sons.Inventory;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Player.Actions;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Dying costs less time: friends have longer to help, weapons, tools and clothes stay with the player, the backpack is on everybody's map until it is
/// picked up, and dying again before that does not empty it. Food, materials and ammunition still have to be fetched.
/// The game asks each item whether it stays behind (<see cref="ItemData._dropsOnDeath"/>), so nothing is moved by hand. Rules: <see cref="DeathRules"/>.
/// </summary>
internal sealed class KinderDeaths : IFeature
{
    private const string TalkName = "backpack", SharedName = "backpack:", KeyOnMap = "backpack:";
    private const float LookEvery = 0.5f;
    private const int Orange = 2;

    private static readonly Dictionary<int, (ItemData Data, bool Drops, int Most)> Items = new();
    private static readonly HashSet<string> OnMap = new();
    private static readonly Dictionary<string, RateLimit> Limits = new();
    private static DeathLoss _loss = DeathLoss.AsInTheGame;
    private static PlayerRetrieveDroppedInventoryAction _bag;
    private static IntPtr _timer;
    private static float _usualTime;
    private static string _told, _seen;
    private static bool _tellMe;
    private static int _merged;
    private float _nextLook;

    public string Name => "kinder deaths";
    public float Rest => 0.1f;
    public string Doing { get; private set; } = "";

    /// <summary>Until this player wakes up somewhere else. 0 when not on the ground or not known.</summary>
    public static int SecondsLeft
    {
        get
        {
            var timer = LocalPlayer.Stats == null ? null : LocalPlayer.Stats._mpRespawnTimerGui;
            return timer == null || !timer.isActiveAndEnabled ? 0 : Mathf.Max(0, Mathf.CeilToInt(timer._autoRespawnTimer - (Time.time - timer._startTime)));
        }
    }

    public static void Init()
    {
        Session.OnRequest(TalkName, (who, text) =>
        {
            if (!Limits.TryGetValue(who, out var limit))
                Limits[who] = limit = new RateLimit(5f, 0.5f);
            if (limit.Allows(Time.realtimeSinceStartup))
                Place(who, text);
        });
        Session.State.Changed += (name, value) =>
        {
            if (name.StartsWith(SharedName, StringComparison.Ordinal) && Mark.Read(value) is { Kind: MarkKind.Text } mark)
                Show(name[SharedName.Length..], mark);
        };
        Session.State.Removed += name =>
        {
            foreach (var who in OnMap.Where(w => name == null || name == SharedName + w).ToList())
                Hide(who);
        };
    }

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare)
            return false;
        if (Server.IsDedicated)
            return true;
        FindBag();
        SetLoss(Settings.DeathLoss);
        return true;
    }

    public void Reset()
    {
        SetLoss(DeathLoss.AsInTheGame);
        foreach (var who in OnMap.ToList())
            Hide(who);
        Limits.Clear();
        _bag = null;
        _timer = IntPtr.Zero;
        _told = _seen = null;
        _tellMe = false;
        _nextLook = 0f;
    }

    public void Update(float now)
    {
        if (now < _nextLook || !PlayerView.IsThere)
            return;
        _nextLook = now + LookEvery;
        if (Server.IsDedicated)
        {
            Forget();
            return;
        }

        Doing = "looks for a dropped backpack";
        SetLoss(Settings.DeathLoss);
        MoreTime();
        if (_bag == null)
            FindBag();
        else
            TellPlace();
        if (!BoltNetwork.isClient)
            Forget();
    }

    // ---- time on the ground ----

    private static void MoreTime()
    {
        var timer = LocalPlayer.Stats == null ? null : LocalPlayer.Stats._mpRespawnTimerGui;
        if (timer == null)
            return;
        // The game makes the ring once and uses it again.
        if (timer.Pointer != _timer)
        {
            (_timer, _usualTime) = (timer.Pointer, timer._autoRespawnTimer);
            CoreLog.Info(FormattableString.Invariant($"kinder deaths: the game gives {_usualTime:0} s on the ground"));
        }

        var most = _usualTime * Settings.DownTimes;
        if (timer._autoRespawnTimer != most)
            timer._autoRespawnTimer = most;
    }

    // ---- what stays behind ----

    private static void SetLoss(DeathLoss loss)
    {
        if (loss == _loss)
            return;
        if (Items.Count == 0)
        {
            foreach (var data in ItemDatabaseManager.Items)
            {
                if (data != null && data._dropsOnDeath)
                    Items[data._id] = (data, true, CarryMore.UsualMost(data));
            }
        }

        var kept = new List<string>();
        foreach (var (data, drops, most) in Items.Values)
        {
            if (data == null)
                continue;
            data._dropsOnDeath = DeathRules.StaysBehind(drops, CarryMore.SortOf(data), most, loss);
            if (!data._dropsOnDeath)
                kept.Add(data._name);
        }

        _loss = loss;
        CoreLog.Info($"kinder deaths: {loss}, {kept.Count} of {Items.Count} kinds of things stay with the player: {string.Join(", ", kept.Take(120))}");
    }

    // ---- the backpack ----

    private static void FindBag()
    {
        _bag = LocalPlayer.Transform.root.GetComponentInChildren<PlayerRetrieveDroppedInventoryAction>(true);
        if (_bag == null)
            _bag = UnityEngine.Object.FindObjectOfType<PlayerRetrieveDroppedInventoryAction>(true);
        if (_bag == null)
            throw new InvalidOperationException("the game's part for dropped backpacks was not found");
    }

    /// <summary>The bag exists only on its owner's PC. The others see where it is, so that they can go there together.</summary>
    private static void TellPlace()
    {
        var text = "";
        if (_bag._isInventoryDropped && Settings.BackpackOnMap && BoltNetwork.isRunning)
        {
            var place = _bag._droppedInventoryPosition;
            if (_bag._pickupObject is { } bag && bag != null)
                place = bag.transform.position;
            text = Mark.Words(Mathf.RoundToInt(place.x), Mathf.RoundToInt(place.z), Orange, $"Backpack of {Team.MyName}").ToString();
        }

        // It can still be rolling: told once it lies still, or the host would drop the last place among too many.
        var rests = text == _seen;
        _seen = text;
        if (text != (_told ?? "") && rests)
        {
            if (BoltNetwork.isClient ? !Session.Ask(TalkName, text) : !Place(Session.Myself, text))
                return;
            _tellMe = text != "";
            _told = text;
        }

        // Once this player is awake again.
        if (!_tellMe || !LocalPlayer.IsInWorld || Team.IsDown || LocalPlayer.IsInMidAction || Mark.Read(_told) is not { } mark)
            return;
        _tellMe = false;
        SonsTools.ShowMessage($"Your backpack is on the map: {Team.WordsTo(new Vector3(mark.X, 0f, mark.Z))}. {(_loss == DeathLoss.AsInTheGame ? "" : "Weapons and tools are still with you.")}", 10f);
    }

    /// <summary>On the host. An empty text: it was picked up.</summary>
    private static bool Place(string who, string text)
    {
        if (text == "")
            Session.State.Remove(SharedName + who);
        else if (Mark.Read(text) is { Kind: MarkKind.Text } mark)
            Session.State.Set(SharedName + who, mark.ToString());
        return true;
    }

    private static void Forget()
    {
        if (OnMap.Count == 0)
            return;
        var here = Session.Welcome.Select(w => w.Who).ToHashSet();
        foreach (var who in OnMap.Where(w => w != Session.Myself && w != Pretended && !here.Contains(w)).ToList())
            Session.State.Remove(SharedName + who);
    }

    private static void Show(string who, Mark mark)
    {
        OnMap.Add(who);
        MapLayer.Show(KeyOnMap + who, Mark.Symbol(mark.X, mark.Z, Symbols.Find("bag"), Orange, mark.Text));
    }

    private static void Hide(string who)
    {
        OnMap.Remove(who);
        MapLayer.Hide(KeyOnMap + who);
    }

    /// <summary>
    /// In the game there is one bag: whoever dies again before fetching it loses what was in it. Here it goes into the new one.
    /// </summary>
    [HarmonyPatch(typeof(PlayerRetrieveDroppedInventoryAction), nameof(PlayerRetrieveDroppedInventoryAction.SpawnAndFillDroppedInventoryBag), typeof(Vector3), typeof(Vector3))]
    internal static class SecondBagPatch
    {
        /// <summary>What one kind of thing was like before: what the old bag held, and how many the player had.</summary>
        private readonly record struct Before(int Id, string Name, int InBag, int WithPlayer, List<ItemInstance> Things);

        private static void Prefix(PlayerRetrieveDroppedInventoryAction __instance, out (List<Before> Kinds, GameObject Bag)? __state)
        {
            __state = null;
            // While a world loads the bag is only put back where it was. In the scene after dying the player is not "in the world" for the game.
            if (!__instance._isInventoryDropped || __instance._loadInventoryFromSave || PlayerView.IsLoading || !Session.Ready || Settings.DeathLoss == DeathLoss.AsInTheGame || __instance._itemInstanceManager == null)
                return;
            var old = new List<Before>();
            foreach (var kind in ItemDatabaseManager.Items)
            {
                var count = kind == null ? 0 : __instance._itemInstanceManager.GetItemCount(kind._id);
                if (count == 0)
                    continue;
                var things = new List<ItemInstance>();
                foreach (var item in __instance._itemInstanceManager.GetAllItemsOfType(kind._id))
                    things.Add(item);
                old.Add(new Before(kind._id, kind._name, count, LocalPlayer.Inventory.AmountOf(kind._id), things));
            }

            __state = (old, __instance._pickupObject);
        }

        private static void Postfix(PlayerRetrieveDroppedInventoryAction __instance, (List<Before> Kinds, GameObject Bag)? __state)
        {
            if (__state is not var (old, bag))
                return;
            _merged = 0;
            var manager = __instance._itemInstanceManager;
            foreach (var kind in old)
            {
                // Counted, not simply added: 5 old and 3 new sticks once made 10.
                var added = Math.Max(0, kind.WithPlayer - LocalPlayer.Inventory.AmountOf(kind.Id));
                var wanted = kind.InBag + added;
                var before = manager.GetItemCount(kind.Id);
                foreach (var item in kind.Things)
                {
                    if (item != null && manager.GetItemCount(kind.Id) < wanted)
                        manager.TryAddItem(item, true);
                }

                var now = manager.GetItemCount(kind.Id);
                if (now < wanted && manager.TryAddItems(kind.Id, wanted - now, true))
                    now = manager.GetItemCount(kind.Id);
                _merged += Math.Min(now, wanted) - added;
                if (now != wanted)
                    CoreLog.Info($"kinder deaths: {kind.Name}: {kind.InBag} old and {added} new, {before} after the game was done, {now} now");
            }

            if (bag != null && __instance._pickupObject != null && bag != __instance._pickupObject)
                UnityEngine.Object.Destroy(bag);
            CoreLog.Info($"kinder deaths: {_merged} of {old.Sum(kind => kind.InBag)} things of the old backpack are in the new one");
        }
    }

    // ---- tests ----

    private const string Pretended = "test";

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words.FirstOrDefault())
        {
            case "status":
                return FormattableString.Invariant($"INFO {_loss}, {Items.Values.Count(i => i.Data != null && !i.Data._dropsOnDeath)} of {Items.Count} kinds are kept, backpack {(_bag == null ? "part not found" : _bag._isInventoryDropped ? "on the ground" : "on the back")}, {OnMap.Count} on the map, time x{Settings.DownTimes}, the game's {_usualTime:0} s, left {SecondsLeft} s");
            case "loss" when words.Length == 2 && Enum.TryParse<DeathLoss>(words[1], true, out var loss) && !BoltNetwork.isClient:
                Settings.Deaths.Value = loss.ToString();
                SetLoss(loss);
                return $"PASS {loss}";
            case "keeps" or "loses" when words.Length == 2:
                var data = ItemDatabaseManager.ItemById(CarryMore.IdOf(words[1]));
                return data == null ? $"FAIL no item {words[1]}" : $"{(data._dropsOnDeath == (words[0] == "loses") ? "PASS" : "FAIL")} {data._name} {(data._dropsOnDeath ? "stays behind" : "is kept")}, {CarryMore.SortOf(data)}";
            case "down":
                return $"{(Team.IsDown ? "PASS" : "FAIL")} {(Team.IsDown ? $"on the ground, {SecondsLeft} s left" : "up")}";
            case "die" when BoltNetwork.isRunning:
                // As the game's own command does it. Alone in a multiplayer game this is the same as with friends.
                TheForest.DebugConsole.Instance._killlocalplayer(null);
                return "PASS told to fall";
            case "time":
                return $"{(_usualTime > 0f && Team.IsDown && SecondsLeft > _usualTime * (Settings.DownTimes - 1) ? "PASS" : "FAIL")} {SecondsLeft} s left, the game gives {_usualTime.ToString("0", CultureInfo.InvariantCulture)} s";
            case "wake" when Team.IsDown:
                LocalPlayer.Stats._mpRespawnTimerGui.DoRespawn();
                return "PASS as if the player had pressed the button";
            case "awake":
                return $"{(!Team.IsDown && LocalPlayer.IsInWorld && !LocalPlayer.IsInMidAction && LocalPlayer.Vitals.GetHealth() > 0f ? "PASS" : "FAIL")} down {Team.IsDown}, busy {LocalPlayer.IsInMidAction}, health {LocalPlayer.Vitals.GetHealth():0}";
            case "bag" when words.Length == 2 && words[1] is "yes" or "no":
                var dropped = _bag != null && _bag._isInventoryDropped;
                return $"{(dropped == (words[1] == "yes") && OnMap.Contains(Session.Myself) == dropped ? "PASS" : "FAIL")} backpack {(dropped ? "on the ground" : "on the back")}, on the map {OnMap.Contains(Session.Myself)}";
            case "holds" when words.Length == 3 && int.TryParse(words[2], out var count):
                var held = _bag == null || _bag._itemInstanceManager == null ? -1 : _bag._itemInstanceManager.GetItemCount(CarryMore.IdOf(words[1]));
                return $"{(held == count ? "PASS" : "FAIL")} {held} of {words[1]} in the backpack on the ground";
            case "mine" when words.Length == 3 && int.TryParse(words[2], out var owned):
                var has = LocalPlayer.Inventory.AmountOf(CarryMore.IdOf(words[1]));
                return $"{(has == owned ? "PASS" : "FAIL")} {has} of {words[1]} with the player";
            case "drop":
                var here = LocalPlayer.Transform.position + LocalPlayer.Transform.forward * 1.5f + Vector3.up * 0.3f;
                _bag.SpawnAndFillDroppedInventoryBag(here, Vector3.zero);
                return "PASS as after dying, without dying";
            case "fetch" when _bag != null && _bag._pickupObject != null:
                _bag._pickupObject.GetComponent<Sons.Gameplay.DroppedInventoryItemsPickup>().RetrieveInventory();
                return "PASS picks the backpack up";
            default:
                return "FAIL core deaths status, loss KeepTools, keeps X, loses X, die, down, time, wake, awake, bag yes/no, holds X N, mine X N, drop, fetch";
        }
    }
}
