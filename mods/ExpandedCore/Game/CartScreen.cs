using TheForest.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>
/// The open crates: what the player carries on the left, what is in the cart on the right.
/// </summary>
internal static class CartScreen
{
    private const float BodyWidth = 1560f, BodyHeight = 900f;
    private const int Columns = 5, Rows = 4;
    private const float SideX = 385f, TopY = 215f;
    private const float CloseAfter = 5f;
    private const float RefreshEvery = 0.5f;

    private sealed class Side
    {
        public readonly List<ItemWindow.Slot> Slots = new();
        public List<(int Item, int Count)> Things = new();
        public Text Title, More;
        public int Row;
        public float X;
    }

    private static readonly string[] Tabs = { "All", "Materials", "Food", "Weapons and ammo", "Other" };
    private static readonly Side Mine = new() { X = -SideX }, Theirs = new() { X = SideX };

    private static ItemWindow _window;
    private static ItemWindow.Button _hitch;
    private static CartObject _cart;
    private static bool _dirty;
    private static int _tab;
    private static float _nextRefresh;

    public static bool IsOpen => _window is { IsOpen: true };

    /// <summary>Also just after closing, until the buttons are let go.</summary>
    public static bool IsBusy => _window is { IsBusy: true };

    // ---- building it, once ----

    public static void Build()
    {
        if (_window != null || Server.IsDedicated)
            return;
        _window = new ItemWindow("Expanded crates window", BodyWidth, BodyHeight, 890);
        MapArt.Picture(_window.Body, "line", MapArt.Plain, ItemWindow.Edge, 0f, -10f, 3f, 660f);
        for (var i = 0; i < Tabs.Length; i++)
        {
            var tab = i;
            _window.AddButton($"tab {Tabs[i]}", Tabs[i], (i - 2) * 250f, 395f, 240f, () => Choose(tab), () => _tab == tab);
        }

        BuildSide(Mine);
        BuildSide(Theirs);
        _window.AddButton("store all", "Store all", -SideX, -375f, 260f, StoreAll);
        _window.AddButton("take all", "Take all", SideX, -375f, 260f, TakeAll);
        _hitch = _window.AddButton("hitch", "Hitch", -65f, -375f, 230f, Hitch);
        _window.AddButton("close", "Close", 130f, -375f, 140f, Close);
        _window.Finish();
    }

    private static void BuildSide(Side side)
    {
        side.Title = MapArt.Words(_window.Body, "title", "", 28, ItemWindow.Words, side.X, 325f, Columns * ItemWindow.Step, 40f, TextAnchor.MiddleLeft);
        side.More = MapArt.Words(_window.Body, "more", "", 20, ItemWindow.Quiet, side.X, 325f, Columns * ItemWindow.Step, 40f, TextAnchor.MiddleRight);
        for (var i = 0; i < Columns * Rows; i++)
            side.Slots.Add(_window.AddSlot(side.X + (i % Columns - (Columns - 1) / 2f) * ItemWindow.Step, TopY - i / Columns * ItemWindow.Step));
    }

    // ---- opening and closing ----

    /// <returns>For the tests: begins with PASS or FAIL.</returns>
    public static string Open(CartObject cart)
    {
        if (_window == null)
            return "FAIL the window is not built yet";
        if (!Carts.All.ContainsKey(cart.Id))
            return "FAIL this cart is not in the book";
        _cart = cart;
        (_tab, Mine.Row, Theirs.Row) = (0, 0, 0);
        Fill();
        _window.Open(Theirs.Slots[0].Area.center);
        Draw();
        return "PASS open";
    }

    public static void Close()
    {
        _window?.Close();
        _cart = null;
    }

    public static void CloseNow()
    {
        _window?.CloseNow();
        _cart = null;
    }

    public static void Refresh() => _dirty = true;

    public static void Say(string message) => _window.Say(message);

    public static void Update()
    {
        if (IsOpen && (_cart is not { Alive: true } || !Carts.All.ContainsKey(_cart.Id) || !Settings.CartsOn || Vector3.Distance(_cart.PromptAt, LocalPlayer.Transform.position) > CloseAfter))
        {
            Close();
            return;
        }

        if (_window.Next() is not { } hands)
            return;
        Work(hands);
        if (!IsOpen)
            return;
        if (_dirty || Time.unscaledTime >= _nextRefresh)
            Fill();
        Draw();
    }

    // ---- working ----

    private static void Work(ItemWindow.Hands hands)
    {
        if (hands.Cancel)
        {
            Close();
            return;
        }

        if (hands.TabStep != 0)
            Choose((_tab + hands.TabStep + Tabs.Length) % Tabs.Length);
        var side = hands.Cursor.x < 0f ? Mine : Theirs;
        if (hands.Scroll != 0)
        {
            side.Row = Mathf.Clamp(side.Row - hands.Scroll, 0, LastRow(side));
            _dirty = true;
        }

        if (_window.Pick(hands) is var (slot, count))
            Move(side, slot.Item, count);
    }

    private static int LastRow(Side side) => Math.Max(0, (side.Things.Count + Columns - 1) / Columns - Rows);

    private static void Choose(int tab)
    {
        (_tab, Mine.Row, Theirs.Row, _dirty) = (tab, 0, 0, true);
    }

    private static void Move(Side side, int item, int count)
    {
        if (side == Mine)
            Carts.Put(_cart.Id, item, count);
        else
            Carts.Take(_cart.Id, item, count);
        _dirty = true;
    }

    private static void StoreAll()
    {
        if (Carts.All[_cart.Id].Kind == CartKind.Pile)
        {
            Say("Things can only be taken out of this.");
            return;
        }

        var kept = 0;
        foreach (var (item, count) in Mine.Things.ToList())
        {
            // Nobody wants to stand there without an axe.
            if (_tab == 0 && CartItems.IsTool(item))
                kept++;
            else
                Carts.Put(_cart.Id, item, count);
        }

        if (kept > 0)
            Say("Weapons and tools stay with you.");
        _dirty = true;
    }

    private static void TakeAll()
    {
        foreach (var (item, count) in Theirs.Things.ToList())
        {
            if (CartItems.Room(item) > 0)
                Carts.Take(_cart.Id, item, count);
        }

        _dirty = true;
    }

    private static void Hitch()
    {
        var cart = Carts.All[_cart.Id];
        var problem = cart.PulledBy != 0 ? Carts.Ask(CartTalk.Free(cart.Id))
            : Carts.PullerFor(cart.Id) is var puller and not 0 ? Carts.Ask(CartTalk.Hitch(cart.Id, puller)) : "Bring it close to a golf cart or another cargo cart first.";
        if (problem != null)
            Say(problem);
        _dirty = true;
    }

    // ---- drawing ----

    private static void Fill()
    {
        _dirty = false;
        _nextRefresh = Time.unscaledTime + RefreshEvery;
        var cart = Carts.All[_cart.Id];
        Mine.Things = InTab(CartItems.Bag());
        Theirs.Things = InTab(CartItems.Sorted(cart.Things.Keys.Select(Cart.ItemOf).Distinct().Select(i => (i, cart.CountOf(i)))));
        ItemWindow.SetText(Mine.Title, "You carry");
        ItemWindow.SetText(Theirs.Title, cart.Kind switch { CartKind.Golf => "Golf cart", CartKind.Cargo => "Cargo cart", _ => "What was in the cart" });
        Fill(Mine, null);
        Fill(Theirs, cart);
        ItemWindow.SetActive(_hitch.Back.gameObject, cart.Kind == CartKind.Cargo);
        ItemWindow.SetText(_hitch.Text, cart.PulledBy != 0 ? "Unhitch" : "Hitch");
    }

    private static List<(int Item, int Count)> InTab(List<(int Item, int Count)> things) => _tab == 0 ? things : things.Where(t => (int)CartItems.GroupOf(t.Item) == _tab).ToList();

    private static void Fill(Side side, Cart cart)
    {
        side.Row = Math.Min(side.Row, LastRow(side));
        for (var i = 0; i < side.Slots.Count; i++)
        {
            var at = side.Row * Columns + i;
            var (item, count) = at < side.Things.Count ? side.Things[at] : (0, 0);
            ItemWindow.Fill(side.Slots[i], item, cart == null || cart.Kind == CartKind.Pile ? $"{count}" : $"{count}/{CartItems.MostOf(cart.Kind, item)}");
        }

        ItemWindow.SetText(side.More, side.Things.Count == 0 ? "nothing here" : LastRow(side) > 0 ? $"{side.Row + 1} of {LastRow(side) + 1}, scroll for more" : "");
    }

    private static void Draw() => _window.Draw("A: one, hold for more   X: all of it   LB RB: kind   LT RT: scroll   B: close",
        "Click: one, hold for more   Right click: all of it   Wheel: scroll   E or Esc: close");

    // ---- tests: they go through the same code as a player's hands ----

    public static string Describe() => $"{(IsOpen ? "open" : "closed")}, left {Mine.Things.Count}, right {Theirs.Things.Count}, says \"{(IsOpen ? _window.Hint : "")}\"";

    /// <summary>Puts the cursor onto something and presses. "mine ITEM", "theirs ITEM", or the name of a button.</summary>
    public static string Press(string what, bool all)
    {
        if (_window == null)
            return "FAIL the window is not built yet";
        return what.Split(' ', 2) is [("mine" or "theirs") and var side, var item]
            ? ItemWindow.Find((side == "mine" ? Mine : Theirs).Slots, item) is { } slot ? _window.Press(what, slot, all) : $"FAIL no \"{what}\" in the window"
            : _window.Press(what, null, all);
    }
}
