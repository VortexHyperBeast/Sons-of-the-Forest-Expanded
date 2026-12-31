using Sons.Items.Core;
using SonsSdk;
using SotfExpanded.Shared;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Friendly tribes trade: <see cref="Traders"/> brings somebody to trade with, <see cref="TraderLook"/> shows him, <see cref="TradeScreen"/>
/// is the window. The host keeps the stock of every tribe and decides about each deal, so two players never get the same thing.
/// Prices: <see cref="TradeRules"/>, goods: <see cref="TradeGoods"/>. Built on <see cref="Peace"/>.
/// </summary>
internal sealed class Trading : IFeature
{
    private const string DataName = "trading";
    private const string DealersName = "trade-dealers", OfferName = "trade-offer:", TalkName = "trade";
    private const float LookEvery = 1f, PublishEvery = 1f, TaskEvery = 2f, SaveEvery = 5f;
    private const float VisitAgain = 1f; // Hours, when nobody could come.

    /// <summary>What a player gave out of the bag, until the host has answered.</summary>
    private sealed record Waiting(List<(string Key, int Count)> Given, Deal Deal);

    /// <summary>For tests.</summary>
    private sealed class Counts
    {
        public int Deals, Refused, Given, Got, Dropped, Hints;
        public override string ToString() => $"deals {Deals}, refused {Refused}, things given {Given}, got {Got}, dropped {Dropped}, hints {Hints}";
    }

    private static readonly Dictionary<int, Waiting> Open = new();
    private static readonly Dictionary<int, (string Text, TradeOffer Offer)> Offers = new();
    private static readonly HashSet<int> Published = new();
    private static WorldData _readFrom;
    private static bool _changed, _dealt;
    private static int _number;
    private static Counts _count = new();
    private static string _said = "";
    private static bool _staring;

    private float _nextLook, _nextPublish, _nextTask, _nextSave;
    private bool _visitTask;

    public string Name => "trading";
    public float Rest => TradeScreen.IsBusy || TraderLook.Any || _staring ? 0f : 0.1f;
    public string Doing { get; private set; } = "";
    internal static TradeBook Book { get; } = new();
    private static bool Usable => Settings.Trading.Value && Session.Ready && !BoltNetwork.isClient && PlayerView.IsThere && Peace.Book != null;

    internal static void Init()
    {
        Session.OnRequest(TalkName, OnHost);
        Session.OnAnswer(TalkName, Hear);
    }

    internal static void Changed() => _changed = true;

    // ---- every frame ----

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare || !MapArt.Ready())
            return false;
        Doing = "builds the window";
        TradeScreen.Build();
        if (!Server.IsDedicated)
            TraderLook.Prepare();
        foreach (var item in TradeGoods.Goods.Select(g => g.Item).Concat(TradeGoods.Wants.Select(w => w.Item)).Where(i => !Exists(i)))
            CoreLog.Info($"trading: the game has no item {item}, nobody trades it");
        Doing = "looks for hidden places";
        if (!Server.IsDedicated)
            HiddenPlaces.Prepare();
        Doing = "tries a deal";
        WarmDeal();
        return true;
    }

    /// <summary>A whole deal with a tribe that is not there: the first real one took 45 ms, nearly all of it for compiling. Nothing leaves the bag.</summary>
    private static void WarmDeal()
    {
        var book = new TradeBook();
        var offer = book.OfferOf(0, "", Bond.Allied, 0f, Exists);
        if (TradeRules.Sample(offer) is not { } deal)
            return;
        var item = deal.Give.Keys.First();
        book.Dealers.Add(new Dealer(1, 0, 1f, true, true));
        if (TradeTalk.Asked(TradeTalk.Ask(0, 1, deal)) is var (_, _, asked) && book.Do(offer, asked, 0f) is { } problem)
            CoreLog.Info($"trading: the deal for getting ready was refused: {problem}");
        _ = (book.Thanks(0, 0f), new TradeBook().Load(book.Save(1f)), TradeTalk.Answered(TradeTalk.Answer(0, null)));
        _ = (TradeTalk.Offer(0, TradeTalk.PackOffer(offer)), TradeTalk.Dealers(TradeTalk.PackDealers(new[] { new DealerNews(1, "", 0, 0, 0) })));
        // None at all: goes the whole way but moves nothing.
        if (!Server.IsDedicated)
            _ = (CartItems.Room(item), CartItems.Remove(item, 0), CartItems.Add(Cart.Key(item), 0));
        if (Tribes.Book != null)
            _ = new PeaceBook(Tribes.Book.Centres).Do(0, Deed.Traded, 0f);
    }

    private static bool Exists(int item) => item == TradeGoods.Hint || CartItems.Find(item) != null;

    public void Reset()
    {
        TradeScreen.CloseNow();
        TraderLook.Reset();
        Traders.Reset();
        Open.Clear();
        Offers.Clear();
        Published.Clear();
        Book.Load("1");
        _readFrom = null;
        HiddenPlaces.Reset();
        _changed = _staring = _dealt = false;
        _count = new Counts();
        _nextLook = _nextPublish = _nextTask = _nextSave = 0f;
    }

    public void Update(float now)
    {
        if (!Session.Ready || !PlayerView.IsThere)
            return;
        Doing = "sack, map and prompt";
        if (!Server.IsDedicated)
        {
            Stare();
            TraderLook.Update(now, Session.State.Get(DealersName));
        }

        if (TradeScreen.IsBusy)
        {
            Doing = "window";
            TradeScreen.Update();
            if (_dealt)
            {
                // Enough for one frame: saving and all the rest can wait.
                Doing = "a deal";
                _dealt = false;
                return;
            }
        }

        if (BoltNetwork.isClient || Time.timeScale == 0f)
            return;
        if (!Usable)
        {
            if (_readFrom == null)
                return;
            if (_changed && ReferenceEquals(_readFrom, Worlds.Data))
                Write(Tribes.Hours);
            Traders.Reset();
            Hide();
            _readFrom = null;
            return;
        }

        var hours = Tribes.Hours;
        if (!ReferenceEquals(_readFrom, Worlds.Data))
        {
            Doing = "reading";
            Read();
        }
        else if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Doing = "traders";
            Traders.Update(now, hours);
        }
        else if (now >= _nextPublish)
        {
            _nextPublish = now + PublishEvery;
            Doing = "tells the others";
            Publish(hours);
        }
        else if (now >= _nextTask)
        {
            _nextTask = now + TaskEvery;
            _visitTask = !_visitTask;
            Doing = _visitTask ? "visits" : "camps";
            if (!_visitTask)
                Traders.AtCamps(now, hours);
            else if (TradeRules.VisitIsDue(hours, Book.NextVisit, (float)(Repairs.Hours % 24d)))
            {
                Book.NextVisit = hours + (Traders.Visit(hours) ? TradeRules.VisitEvery : VisitAgain);
                _changed = true;
            }
        }
        else if (_changed && now >= _nextSave)
        {
            _nextSave = now + SaveEvery;
            Doing = "saving";
            Write(hours);
        }
    }

    private static void Write(float hours)
    {
        _changed = false;
        Worlds.Data.Parts[DataName] = Book.Save(hours);
    }

    private static void Read()
    {
        _readFrom = Worlds.Data;
        Traders.Reset();
        Book.Load("1");
        var text = Worlds.Data.Parts.GetValueOrDefault(DataName);
        if (!string.IsNullOrEmpty(text) && !Book.Load(text))
            CoreLog.Fail("trading: what the tribes have could not be read, their stock is full again");
    }

    // ---- what everybody knows ----

    private static void Publish(float hours)
    {
        var news = Traders.News(hours).ToList();
        Session.State.Set(DealersName, TradeTalk.PackDealers(news));
        var tribes = news.Select(n => n.Tribe).ToHashSet();
        foreach (var gone in Published.Where(t => !tribes.Contains(t)).ToList())
        {
            Session.State.Remove(OfferName + gone);
            Published.Remove(gone);
        }

        foreach (var tribe in tribes)
        {
            Session.State.Set(OfferName + tribe, TradeTalk.PackOffer(FreshOffer(tribe, hours)));
            Published.Add(tribe);
        }
    }

    private static void Hide()
    {
        Session.State.Set(DealersName, "");
        foreach (var tribe in Published)
            Session.State.Remove(OfferName + tribe);
        Published.Clear();
    }

    private static TradeOffer FreshOffer(int tribe, float hours) => Book.OfferOf(tribe, Peace.NameOf(tribe), Peace.Book.BondOf(tribe, hours), hours, Exists);

    /// <summary>What a tribe offers, on every PC. Null when nobody of it is there to trade.</summary>
    internal static TradeOffer OfferOf(int tribe)
    {
        if (Session.State.Get(OfferName + tribe) is not { } text)
            return null;
        if (!Offers.TryGetValue(tribe, out var known) || known.Text != text)
            Offers[tribe] = known = (text, TradeTalk.Offer(tribe, text));
        return known.Offer;
    }

    // ---- a deal ----

    /// <summary>The player agrees: his things leave the bag, and the host is asked.</summary>
    /// <returns>Null when it was asked, otherwise what to tell the player.</returns>
    internal static string Agree(int dealer, Deal deal)
    {
        if (Open.Count > 0)
            return "Wait a moment.";
        foreach (var (item, count) in deal.Get)
        {
            if (item == TradeGoods.Hint ? !HiddenPlaces.AnyLeft : CartItems.Room(item) < count)
                return item == TradeGoods.Hint ? "You know all the places they could tell you about." : $"You cannot carry that many: {CartItems.NameOf(item)}.";
        }

        _dealt = true;
        var given = new List<(string Key, int Count)>();
        foreach (var (item, count) in deal.Give)
        {
            var gone = CartItems.Remove(item, count);
            given.AddRange(gone);
            if (gone.Sum(g => g.Count) >= count)
                continue;
            GiveBack(given);
            return $"You cannot give that away: {CartItems.NameOf(item)}.";
        }

        var number = ++_number;
        Open[number] = new Waiting(given, deal);
        var request = TradeTalk.Ask(number, dealer, deal);
        if (!BoltNetwork.isClient)
        {
            OnHost(Session.Myself, request);
            return null;
        }

        if (Session.Ask(TalkName, request))
            return null;
        Open.Remove(number);
        GiveBack(given);
        return "No connection to the host.";
    }

    private static void GiveBack(List<(string Key, int Count)> given)
    {
        foreach (var (key, count) in given)
            Receive(key, count);
    }

    /// <summary>Into the bag, and what does not fit in front of the feet.</summary>
    private static void Receive(string key, int count)
    {
        var item = Cart.ItemOf(key);
        var left = count - CartItems.Add(key, count);
        if (left <= 0)
            return;
        _count.Dropped += left;
        CoreLog.Info($"trading: {left} {CartItems.NameOf(item)} did not fit into the bag");
        var prefab = ItemTools.GetPickupPrefab(item);
        var me = LocalPlayer.Transform;
        for (var i = 0; i < left && prefab != null; i++)
            PrinterItems.Spawn(prefab.gameObject, me.position + me.forward + Vector3.up * (1f + 0.1f * i), Quaternion.identity);
    }

    private static void OnHost(string who, string request)
    {
        if (TradeTalk.Asked(request) is not var (number, id, deal))
            return;
        string problem;
        if (!Usable || !ReferenceEquals(_readFrom, Worlds.Data) || Traders.Ready(id) is not { } dealer)
        {
            problem = "The trader does not want to trade now.";
        }
        else
        {
            var hours = Tribes.Hours;
            problem = Book.Do(FreshOffer(dealer.Tribe, hours), deal, hours);
            if (problem == null)
            {
                _changed = true;
                CoreLog.Info($"trading: the {Tribes.Book.NameOf(dealer.Tribe)} got {TradeTalk.Pack(deal.Give)} for {TradeTalk.Pack(deal.Get)}");
                if (Book.Thanks(dealer.Tribe, hours))
                    Peace.Traded(dealer.Tribe);
                // Before the answer, so that the window does not show what is gone.
                Publish(hours);
            }
        }

        Session.Tell(who, TalkName, TradeTalk.Answer(number, problem));
    }

    private static void Hear(string text)
    {
        if (TradeTalk.Answered(text) is not var (number, problem) || !Open.Remove(number, out var waiting))
            return;
        if (problem != null)
        {
            _count.Refused++;
            GiveBack(waiting.Given);
            Say(problem);
            return;
        }

        _count.Deals++;
        _count.Given += waiting.Given.Sum(g => g.Count);
        var said = "A good deal.";
        foreach (var (item, count) in waiting.Deal.Get)
        {
            if (item != TradeGoods.Hint)
            {
                _count.Got += count;
                Receive(Cart.Key(item), count);
                continue;
            }

            for (var i = 0; i < count && HiddenPlaces.Reveal() is { } far; i++)
            {
                _count.Hints++;
                said = $"They tell you about a hidden place about {Math.Max(1, (int)MathF.Round(far / 50f)) * 50} m from here. Look at your map.";
            }
        }

        Say(said);
    }

    private static void Say(string text)
    {
        _said = text;
        TradeScreen.Say(text);
    }

    // ---- tests ----

    /// <summary>A test looks at the trader: the mouse would turn the view back at once, so it is done again every frame.</summary>
    private static void Stare()
    {
        if (_staring && TraderLook.News.Select(n => TraderLook.PlaceOf(n.Id)).FirstOrDefault(p => p != null) is { } place)
            PlayerView.Stare(place);
    }

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var what = words.FirstOrDefault() ?? "";
        var rest = string.Join(' ', words.Skip(1));
        var number = words.Length > 1 && int.TryParse(words[^1], out var n) ? n : 1;
        string Check(bool good, string about = null) => $"{(good ? "PASS" : "FAIL")} {about ?? _count.ToString()}";
        switch (what)
        {
            // These work on a guest too.
            case "status":
                return $"INFO {_count}; window {TradeScreen.Describe()}; {TraderLook.News.Count} trader(s) known, {TraderLook.Sacks} with a sack here; last message \"{_said}\"{(BoltNetwork.isClient || !Usable ? "" : $"; {Traders.Describe()}")}";
            case "count":
                _count = new Counts();
                return "PASS counted from now on";
            case "sack":
                return Check(TraderLook.Sacks >= number, $"{TraderLook.Sacks} sack(s) on traders");
            case "nosack":
                return Check(TraderLook.Sacks == 0, $"{TraderLook.Sacks} sack(s) on traders");
            case "icons":
                TraderLook.ShowIcons();
                return Check(TraderLook.Icons >= number, $"{TraderLook.Icons} bag(s) on the map");
            case "stare":
                _staring = rest != "off";
                return Check(!_staring || TraderLook.News.Any(d => TraderLook.PlaceOf(d.Id) != null), _staring ? $"looks at him; {(BoltNetwork.isClient || !Usable ? "" : Traders.Describe())}" : "looks away");
            case "go":
                // So that the window can be tested when he does not come by himself.
                if (TraderLook.News.Select(n => TraderLook.PlaceOf(n.Id)).FirstOrDefault(p => p != null) is not { } him)
                    return "FAIL no trader is here";
                var side = LocalPlayer.Transform.position - him;
                side.y = 0f;
                LocalPlayer.Transform.position = him + side.normalized * 2f + Vector3.down * 0.4f;
                return "PASS next to him";
            case "prompt":
                return Check(TraderLook.At != null, TraderLook.At == null ? "no prompt right now" : $"E for {TraderLook.At.Id}");
            case "use":
                return TraderLook.At is { } at ? TradeScreen.Open(at) : "FAIL no prompt right now";
            case "open":
                return TraderLook.News.FirstOrDefault(d => TraderLook.PlaceOf(d.Id) != null) is { } dealer ? TradeScreen.Open(dealer) : $"FAIL no trader is here{(BoltNetwork.isClient ? "" : $": {Traders.Describe()}")}";
            case "window":
                return Check(TradeScreen.IsOpen, TradeScreen.Describe());
            case "nowindow":
                return Check(!TradeScreen.IsOpen, TradeScreen.Describe());
            case "close":
                TradeScreen.Close();
                return "PASS closed";
            case "press":
                return TradeScreen.Press(rest, false);
            case "all":
                return TradeScreen.Press(rest, true);
            case "deals":
                return Check(_count.Deals >= number);
            case "refused":
                return Check(_count.Refused >= number);
            case "carry" when words.Length == 3:
                return Check(CartItems.CountOf(ItemOf(words[1])) == number, $"{CartItems.CountOf(ItemOf(words[1]))} in the bag");
            case "give" when words.Length == 3:
                return Check(CartItems.Add(Cart.Key(ItemOf(words[1])), number) == number, $"{CartItems.CountOf(ItemOf(words[1]))} in the bag");
            case "hidden":
                return $"INFO {HiddenPlaces.Describe()}";
            case "hints":
                return Check(_count.Hints >= number);
            case "ask":
                // Past the window: what a dishonest or late guest might send. Nothing leaves the bag for it.
                var request = rest == "" ? "deal|0|1|x|y" : $"deal|0|{(TraderLook.News.Count == 0 ? 0 : TraderLook.News[0].Id)}|{rest.Replace(' ', '|')}";
                if (BoltNetwork.isClient)
                    Session.Ask(TalkName, request);
                else
                    OnHost(Session.Myself, request);
                return "PASS asked";
        }

        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        if (what is "on" or "off")
        {
            Settings.Trading.Value = what == "on";
            return $"PASS trading: {what}";
        }

        if (!Usable)
            return $"FAIL trading is off: setting {Settings.Trading.Value}, peace {Settings.Peace.Value}, tribes {Settings.Tribes.Value}";
        var hours = Tribes.Hours;
        var me = LocalPlayer.Transform.position;
        var here = Tribes.TribeHere(me);
        switch (what)
        {
            case "visit":
                return Check(Traders.Visit(hours), Traders.Describe());
            case "bring":
                return Traders.Bring(me, hours);
            case "home":
                for (var i = 0; i < Book.Dealers.Count; i++)
                    Book.Dealers[i] = Book.Dealers[i] with { Until = hours };
                return "PASS all traders go home";
            case "ready":
                return Check(TraderLook.News.Count(d => Traders.Ready(d.Id) != null) >= number, Traders.Describe());
            case "near":
                return Check(Traders.Nearest() <= number, Traders.Describe());
            case "none":
                return Check(Book.Dealers.Count == 0, Traders.Describe());
            case "refill":
                for (var tribe = 0; tribe < Peace.Book.Count; tribe++)
                    Book.Refill(tribe);
                Changed();
                return "PASS all stocks are full";
            case "leave" when words.Length == 3:
                Book.Leave(here, ItemOf(words[1]), number, hours);
                Changed();
                return $"PASS {number} left";
            case "stock" when words.Length == 3:
                var offer = FreshOffer(here, hours);
                var there = offer.Goods.GetValueOrDefault(ItemOf(words[1]));
                return Check(there == number, $"{there} left, {offer.Bond}");
            case "saved":
                var saved = Book.Save(hours);
                var again = new TradeBook();
                return Check(again.Load(saved) && again.Save(hours) == saved, $"{saved.Length} letters");
            default:
                return "FAIL core trade on, off, status, count, visit, bring, home, ready, near 5, none, sack, nosack, icons, stare, stare off, go, prompt, use, open, window, nowindow, close, press X, all X, deals, refused, carry ITEM N, give ITEM N, stock ITEM N, leave ITEM N, refill, hidden, hints, ask GIVE GET, saved";
        }
    }

    internal static int ItemOf(string text) => text == "hint" ? TradeGoods.Hint : int.TryParse(text, out var id) ? id : ItemDatabaseManager.ItemIdByName(text);
}
