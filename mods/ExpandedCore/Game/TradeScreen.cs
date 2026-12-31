using TheForest.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>
/// Trading: what the player has and they want on the left, what they have on the right. Below lies what each side puts down;
/// nothing changes hands before both agree.
/// </summary>
internal static class TradeScreen
{
    private const float BodyWidth = 1560f, BodyHeight = 940f;
    private const int Columns = Deal.MostKinds, Rows = 3;
    private const float SideX = 385f, TopY = 252f, DownY = -215f;
    private const float CloseAfter = 6.5f;
    private const float RefreshEvery = 0.5f;

    private sealed class Side
    {
        public readonly List<ItemWindow.Slot> Slots = new(), Down = new();
        public List<(int Item, int Count)> Things = new();
        public Dictionary<int, int> Laid = new();
        public Text Title, More, DownTitle;
        public int Row;
        public float X;
    }

    private static readonly Side Mine = new() { X = -SideX }, Theirs = new() { X = SideX };
    private static ItemWindow _window;
    private static Text _title, _about, _verdict;
    private static DealerNews _dealer;
    private static TradeOffer _offer;
    private static string _problem;
    private static bool _dirty;
    private static float _nextRefresh;

    public static bool IsOpen => _window is { IsOpen: true };
    public static bool IsBusy => _window is { IsBusy: true };

    public static void Build()
    {
        if (_window != null || Server.IsDedicated)
            return;
        _window = new ItemWindow("Expanded trade window", BodyWidth, BodyHeight, 891);
        _title = MapArt.Words(_window.Body, "title", "", 32, ItemWindow.Words, 0f, 430f, BodyWidth - 60f, 44f, TextAnchor.MiddleCenter);
        _about = MapArt.Words(_window.Body, "about", "", 20, ItemWindow.Quiet, 0f, 394f, BodyWidth - 60f, 30f, TextAnchor.MiddleCenter);
        MapArt.Picture(_window.Body, "line", MapArt.Plain, ItemWindow.Edge, 0f, 40f, 3f, 660f);
        BuildSide(Mine);
        BuildSide(Theirs);
        _verdict = MapArt.Words(_window.Body, "verdict", "", 24, ItemWindow.Gold, 0f, -310f, BodyWidth - 60f, 34f, TextAnchor.MiddleCenter);
        _window.AddButton("back", "Take back", -300f, -365f, 220f, Clear);
        _window.AddButton("agree", "Agree", 0f, -365f, 300f, Agree, () => _problem == null);
        _window.AddButton("close", "Close", 300f, -365f, 220f, Close);
        _window.Finish();
    }

    private static void BuildSide(Side side)
    {
        const float wide = Columns * ItemWindow.Step;
        side.Title = MapArt.Words(_window.Body, "side", "", 26, ItemWindow.Words, side.X, 346f, wide, 40f, TextAnchor.MiddleLeft);
        side.More = MapArt.Words(_window.Body, "more", "", 20, ItemWindow.Quiet, side.X, 346f, wide, 40f, TextAnchor.MiddleRight);
        side.DownTitle = MapArt.Words(_window.Body, "down", "", 24, ItemWindow.Words, side.X, -126f, wide, 34f, TextAnchor.MiddleLeft);
        for (var i = 0; i < Columns * Rows; i++)
            side.Slots.Add(_window.AddSlot(X(i % Columns), TopY - i / Columns * ItemWindow.Step));
        for (var i = 0; i < Columns; i++)
            side.Down.Add(_window.AddSlot(X(i), DownY));
        float X(int column) => side.X + (column - (Columns - 1) / 2f) * ItemWindow.Step;
    }

    // ---- opening and closing ----

    /// <returns>For the tests: begins with PASS or FAIL.</returns>
    public static string Open(DealerNews dealer)
    {
        if (_window == null)
            return "FAIL the window is not built yet";
        if (Trading.OfferOf(dealer.Tribe) == null)
            return "FAIL this tribe offers nothing";
        _dealer = dealer;
        Mine.Row = Theirs.Row = 0;
        Mine.Laid.Clear();
        Theirs.Laid.Clear();
        Fill();
        _window.Open(Theirs.Slots[0].Area.center);
        Draw();
        return "PASS open";
    }

    public static void Close()
    {
        _window?.Close();
        _dealer = null;
    }

    public static void CloseNow()
    {
        _window?.CloseNow();
        _dealer = null;
    }

    public static void Say(string message)
    {
        if (IsOpen)
            _window.Say(message);
        else
            SonsSdk.SonsTools.ShowMessage(message, 4f);
        _dirty = true;
    }

    public static void Update()
    {
        if (IsOpen && (_dealer == null || TraderLook.PlaceOf(_dealer.Id) is not { } place || Vector3.Distance(place, LocalPlayer.Transform.position) > CloseAfter || Trading.OfferOf(_dealer.Tribe) == null))
        {
            Close();
            SonsSdk.SonsTools.ShowMessage("The trader does not want to trade any more.", 3f);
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

        var side = hands.Cursor.x < 0f ? Mine : Theirs;
        if (hands.Scroll != 0)
        {
            side.Row = Mathf.Clamp(side.Row - hands.Scroll, 0, LastRow(side));
            _dirty = true;
        }

        if (_window.Pick(hands) is not var (slot, count))
            return;
        if (side.Down.Contains(slot))
            TakeUp(side, slot.Item, count);
        else
            LayDown(side, slot.Item, count);
        // Before the next press, which may come in the next frame.
        Fill();
    }

    private static int LastRow(Side side) => Math.Max(0, (side.Things.Count + Columns - 1) / Columns - Rows);

    private static void LayDown(Side side, int item, int count)
    {
        var there = side.Things.FirstOrDefault(t => t.Item == item).Count;
        if (!side.Laid.ContainsKey(item) && side.Laid.Count == Deal.MostKinds)
            _window.Say($"Only {Deal.MostKinds} different things at once.");
        else if (Math.Min(count, there) is var some and > 0)
            side.Laid[item] = side.Laid.GetValueOrDefault(item) + some;
    }

    private static void TakeUp(Side side, int item, int count)
    {
        var left = side.Laid.GetValueOrDefault(item) - Math.Min(count, side.Laid.GetValueOrDefault(item));
        if (left > 0)
            side.Laid[item] = left;
        else
            side.Laid.Remove(item);
    }

    private static void Clear()
    {
        Mine.Laid.Clear();
        Theirs.Laid.Clear();
        _dirty = true;
    }

    private static Deal Laid => new() { Give = new Dictionary<int, int>(Mine.Laid), Get = new Dictionary<int, int>(Theirs.Laid) };

    private static void Agree()
    {
        if ((_problem ?? Trading.Agree(_dealer.Id, Laid)) is { } problem)
            _window.Say(problem);
        else
            Clear();
    }

    // ---- drawing ----

    private static void Fill()
    {
        _dirty = false;
        _nextRefresh = Time.unscaledTime + RefreshEvery;
        _offer = Trading.OfferOf(_dealer.Tribe) ?? _offer;
        var mine = CartItems.Bag().Where(t => _offer.Wants.ContainsKey(t.Item)).Select(t => (t.Item, Count: Math.Min(t.Count, _offer.Wants[t.Item]))).ToList();
        // Somebody else may have been quicker, or the player ate it.
        Limit(Mine.Laid, mine.ToDictionary(t => t.Item, t => t.Count));
        Limit(Theirs.Laid, _offer.Goods);
        Mine.Things = Rest(mine.OrderByDescending(t => TradeGoods.Want(t.Item).Worth), Mine.Laid);
        Theirs.Things = Rest(TradeGoods.Goods.Where(g => _offer.Goods.ContainsKey(g.Item)).OrderByDescending(g => g.From).Select(g => (g.Item, _offer.Goods[g.Item])), Theirs.Laid);
        var deal = Laid;
        var allied = _offer.Bond == Bond.Allied;
        ItemWindow.SetText(_title, _offer.Name);
        ItemWindow.SetText(_about, $"They are {TradeRules.NameOf(TradeRules.SpecialtyOf(_dealer.Tribe))}. {(allied ? "Allies pay less and get rare things." : "Allies pay less and also get rare things.")}");
        ItemWindow.SetText(Mine.Title, "You have, and they want");
        ItemWindow.SetText(Theirs.Title, "They have");
        ItemWindow.SetText(Mine.DownTitle, $"You put down: worth {TradeRules.WorthOf(deal)}");
        ItemWindow.SetText(Theirs.DownTitle, $"They put down: {TradeRules.CostOf(_offer, deal)}");
        Fill(Mine, item => TradeGoods.Want(item)?.Worth ?? 0);
        Fill(Theirs, item => TradeGoods.Good(item) is { } good ? TradeRules.PriceOf(good, _offer.Tribe, _offer.Bond) : 0);
        _problem = TradeRules.Problem(_offer, deal);
        ItemWindow.SetText(_verdict, _problem ?? "They agree.");
    }

    private static void Limit(Dictionary<int, int> laid, IReadOnlyDictionary<int, int> there)
    {
        foreach (var (item, count) in laid.ToList())
        {
            var most = there.GetValueOrDefault(item);
            if (most <= 0)
                laid.Remove(item);
            else if (count > most)
                laid[item] = most;
        }
    }

    private static List<(int Item, int Count)> Rest(IEnumerable<(int Item, int Count)> things, Dictionary<int, int> laid) =>
        things.Select(t => (t.Item, Count: t.Count - laid.GetValueOrDefault(t.Item))).Where(t => t.Count > 0).ToList();

    private static void Fill(Side side, Func<int, int> price)
    {
        side.Row = Math.Min(side.Row, LastRow(side));
        Show(side.Slots, side.Things.Skip(side.Row * Columns).ToList(), price);
        Show(side.Down, side.Laid.Select(t => (t.Key, t.Value)).ToList(), price);
        ItemWindow.SetText(side.More, side.Things.Count == 0 ? "nothing" : LastRow(side) > 0 ? $"{side.Row + 1} of {LastRow(side) + 1}, scroll for more" : "");
    }

    private static void Show(List<ItemWindow.Slot> slots, List<(int Item, int Count)> things, Func<int, int> price)
    {
        for (var i = 0; i < slots.Count; i++)
        {
            var (item, count) = i < things.Count ? things[i] : (0, 0);
            ItemWindow.Fill(slots[i], item, $"x{count}", item == 0 ? "" : $"{price(item)}");
        }
    }

    private static void Draw() => _window.Draw("A: one, hold for more   X: all of it   LT RT: scroll   B: close   Orange: what one is worth",
        "Click: one, hold for more   Right click: all of it   Wheel: scroll   E or Esc: close   Orange: what one is worth");

    // ---- tests ----

    public static string Describe() => IsOpen
        ? $"open, {Mine.Things.Count} kinds to give, {Theirs.Things.Count} to get, down {TradeTalk.Pack(Mine.Laid)} for {TradeTalk.Pack(Theirs.Laid)}, \"{_verdict.text}\", says \"{_window.Hint}\""
        : "closed";

    /// <summary>"mine ITEM", "theirs ITEM", "mydown ITEM", "theirdown ITEM", or the name of a button.</summary>
    public static string Press(string what, bool all)
    {
        if (!IsOpen)
            return "FAIL the window is closed";
        var words = what.Split(' ', 2);
        var slots = words[0] switch { "mine" => Mine.Slots, "theirs" => Theirs.Slots, "mydown" => Mine.Down, "theirdown" => Theirs.Down, _ => null };
        if (slots == null || words.Length < 2)
            return _window.Press(what, null, all);
        // Further down in the list: the wheel would bring it up.
        var side = words[0] == "mine" ? Mine : Theirs;
        var item = Trading.ItemOf(words[1]);
        if (words[0] is "mine" or "theirs" && side.Things.FindIndex(t => t.Item == item) is var at and >= 0)
        {
            side.Row = Mathf.Clamp(side.Row, at / Columns - Rows + 1, at / Columns);
            Fill();
        }

        var slot = words[1] == "hint" ? slots.FirstOrDefault(s => s.Item == TradeGoods.Hint) : ItemWindow.Find(slots, words[1]);
        return slot == null ? $"FAIL no \"{what}\" in the window" : _window.Press(what, slot, all);
    }
}
