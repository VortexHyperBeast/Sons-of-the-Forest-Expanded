using ExpandedCore;
using Xunit;

public sealed class TradeTests
{
    private const int Meat = 433, Pills = 437, Grenade = 381, Skin = 592;
    private const int Stick = 392, Tape = 419, Wire = 418, Resin = 390;
    // Tribe 0 are hunters, 1 craftsmen, 2 collectors of machine parts.
    private const int Hunters = 0, Collectors = 2;

    private static TradeOffer Offer(TradeBook book, int tribe = Hunters, Bond bond = Bond.Friendly, float hours = 0f) => book.OfferOf(tribe, "The tribe", bond, hours, _ => true);

    private static Deal Make(string give, string get) => new() { Give = TradeTalk.Things(give), Get = TradeTalk.Things(get) };

    [Fact]
    public void Nothing_is_bought_and_sold_and_all_numbers_make_sense()
    {
        Assert.Empty(TradeGoods.Goods.Select(g => g.Item).Intersect(TradeGoods.Wants.Select(w => w.Item)));
        Assert.All(TradeGoods.Goods, g => Assert.True(g.Price > 0 && g.Most > 0 && (g.Ware == Ware.Rare) == (g.From == Bond.Allied)));
        Assert.All(TradeGoods.Wants, w => Assert.True(w.Worth > 0 && w.Most > 0));
        // Every kind of good can be paid with what they take.
        foreach (var ware in Enum.GetValues<Ware>())
            Assert.True(TradeGoods.Wants.Where(w => w.For >= ware).Sum(w => w.Worth * w.Most) >= TradeGoods.Goods.Where(g => g.Ware == ware).Max(g => g.Price));
        // The knife, the axe and the keys stay with the players.
        Assert.All(new[] { 380, 356, 431, 566, 567, 568, 572, 435 }, i => Assert.Null(TradeGoods.Want(i)));
    }

    [Theory]
    [InlineData("419:1,405:4", 494)] // Tape and bones: bone armour.
    [InlineData("415:1,414:1", 388)] // Cloth and vodka, which they would take themselves: a molotov.
    [InlineData("553:1,527:1,418:1,416:1", 554)] // Tech mesh, batteries, wire, circuit board: tech armour.
    [InlineData("472:2,403:1", 519)] // Hides and rope: hide armour.
    [InlineData("392:3,419:1", 474)] // Sticks and tape: a spear.
    public void Crafting_from_goods_brings_nothing(string parts, int made)
    {
        // As cheap as it can be.
        int Cost(int item) => TradeGoods.Good(item) is { } good ? Enumerable.Range(0, 6).Min(t => TradeRules.PriceOf(good, t, Bond.Allied)) : TradeGoods.Want(item).Worth;
        Assert.True(TradeGoods.Want(made).Worth < TradeTalk.Things(parts).Sum(p => Cost(p.Key) * p.Value));
    }

    [Fact]
    public void Friends_and_allies_see_different_goods_and_prices()
    {
        var book = new TradeBook();
        Assert.False(Offer(book).Goods.ContainsKey(Resin));
        Assert.True(Offer(book, bond: Bond.Allied).Goods.ContainsKey(Resin));
        Assert.True(Offer(book).Goods.ContainsKey(Tape) && Offer(book).Goods.ContainsKey(Wire));
        var wire = TradeGoods.Good(Wire);
        Assert.Equal(6, TradeRules.PriceOf(wire, Hunters, Bond.Friendly));
        Assert.Equal(5, TradeRules.PriceOf(wire, Collectors, Bond.Friendly));
        Assert.Equal(5, TradeRules.PriceOf(wire, Collectors, Bond.Allied));
        Assert.Equal(1, TradeRules.PriceOf(TradeGoods.Good(Stick), Hunters, Bond.Allied));
        Assert.Equal(2 * TradeRules.MostOf(wire, Hunters), TradeRules.MostOf(wire, Collectors));
    }

    [Fact]
    public void Prices_fall_with_the_bond_and_never_below_one()
    {
        foreach (var good in TradeGoods.Goods)
        {
            for (var tribe = 0; tribe < 6; tribe++)
            {
                var (friend, ally) = (TradeRules.PriceOf(good, tribe, Bond.Friendly), TradeRules.PriceOf(good, tribe, Bond.Allied));
                Assert.InRange(ally, 1, friend);
                Assert.InRange(friend, 1, good.Price);
            }
        }
    }

    [Theory]
    [InlineData("", "392:1", "Lay down something for it.")]
    [InlineData("433:1", "", "Choose something of theirs.")]
    [InlineData("433:1", "392:3", "They want more for it.")]
    [InlineData("433:1", "392:2", null)]
    [InlineData("433:3", "419:1", "For this they want medicine, drinks or better as well.")]
    [InlineData("437:1", "419:1", null)]
    [InlineData("437:2", "418:1", "For this they want weapons, ammunition or armour as well.")]
    [InlineData("381:1", "418:1", null)]
    [InlineData("433:2,381:1", "418:1,419:1", "They want more for it.")]
    [InlineData("437:1,381:1", "418:1,419:1", null)]
    [InlineData("381:1", "390:1", "They do not have that many any more.")]
    [InlineData("419:1", "392:1", "They do not want that many.")]
    [InlineData("433:9", "392:1", "They do not want that many.")]
    [InlineData("433:8", "392:99", "They do not have that many any more.")]
    public void A_deal_is_judged(string give, string get, string problem) => Assert.Equal(problem, TradeRules.Problem(Offer(new TradeBook()), Make(give, get)));

    [Fact]
    public void Rare_things_need_rare_things_and_an_ally()
    {
        var offer = Offer(new TradeBook(), bond: Bond.Allied);
        Assert.Equal("For this they want rare things, such as parts of mutants.", TradeRules.Problem(offer, Make("381:2", "390:1")));
        Assert.Null(TradeRules.Problem(offer, Make("592:1,381:1", "390:1")));
        Assert.Equal("They do not trade with you any more.", TradeRules.Problem(Offer(new TradeBook(), bond: Bond.Tolerated), Make("433:1", "392:1")));
    }

    [Fact]
    public void Two_players_cannot_buy_the_same_thing()
    {
        var book = new TradeBook();
        var offer = Offer(book);
        // Both saw the same offer: the second one is judged by what is left.
        Assert.Null(book.Do(offer, Make("437:3", "419:3"), 10f));
        Assert.Equal(1, book.LeftOf(TradeGoods.Good(Tape), Hunters, 10f));
        Assert.Equal("They do not have that many any more.", book.Do(Offer(book, hours: 10f), Make("437:2", "419:2"), 10f));
        Assert.Equal(1, book.LeftOf(TradeGoods.Good(Tape), Hunters, 10f));
        Assert.Equal(2, book.WantedOf(TradeGoods.Want(Pills), Hunters, 10f));
        // Another tribe has its own.
        Assert.Equal(4, book.LeftOf(TradeGoods.Good(Tape), Collectors, 10f));
    }

    [Fact]
    public void Stock_and_hunger_come_back_slowly()
    {
        var book = new TradeBook();
        Assert.Null(book.Do(Offer(book), Make("437:4", "419:4"), 0f));
        var tape = TradeGoods.Good(Tape);
        Assert.Equal(0, book.LeftOf(tape, Hunters, 0f));
        Assert.False(Offer(book).Goods.ContainsKey(Tape));
        Assert.Equal(0, book.LeftOf(tape, Hunters, 23f));
        Assert.Equal(1, book.LeftOf(tape, Hunters, 24f));
        Assert.Equal(4, book.LeftOf(tape, Hunters, 96f));
        Assert.Equal(4, book.LeftOf(tape, Hunters, 900f));
        // The clock of a world never goes back, but a damaged one must not make more of it.
        Assert.Equal(0, book.LeftOf(tape, Hunters, -500f));
        book.Refill(Hunters);
        Assert.Equal(4, book.LeftOf(tape, Hunters, 0f));
        book.Leave(1, Tape, 3, 0f); // Craftsmen have eight.
        Assert.Equal(3, book.LeftOf(tape, 1, 0f));
    }

    [Fact]
    public void Thanks_once_a_day()
    {
        var book = new TradeBook();
        Assert.True(book.Thanks(0, 5f));
        Assert.False(book.Thanks(0, 20f));
        Assert.True(book.Thanks(1, 20f));
        Assert.True(book.Thanks(0, 29f));
        Assert.True(PeaceRules.Worth(Deed.Traded) > 0f);
    }

    [Fact]
    public void Visits_come_by_day()
    {
        Assert.False(TradeRules.VisitIsDue(10f, 11f, 12f));
        Assert.False(TradeRules.VisitIsDue(12f, 11f, 3f));
        Assert.False(TradeRules.VisitIsDue(12f, 11f, 20f));
        Assert.True(TradeRules.VisitIsDue(12f, 11f, 9f));
    }

    [Fact]
    public void The_book_survives_the_world()
    {
        var book = new TradeBook { NextVisit = 77.5f };
        Assert.Null(book.Do(Offer(book), Make("433:2,437:1", "392:3,419:1"), 30.25f));
        book.Thanks(0, 30.25f);
        book.Dealers.Add(new Dealer(-123, 4, 40f, true, false));
        var text = book.Save(31f);
        var again = new TradeBook();
        Assert.True(again.Load(text));
        Assert.Equal(text, again.Save(31f));
        Assert.Equal(new Dealer(-123, 4, 40f, true, false), Assert.Single(again.Dealers));
        Assert.Equal(77.5f, again.NextVisit);
        Assert.Equal(3, again.LeftOf(TradeGoods.Good(Tape), 0, 30.25f));
        Assert.False(again.Thanks(0, 31f));
        // What is full again needs no place in the world.
        Assert.DoesNotContain("\nU|", book.Save(500f));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2\nV|1")]
    [InlineData("1\nU|1|2")]
    [InlineData("1\nU|1|2|NaN|3")]
    [InlineData("1\nD|x|1|1|1|1")]
    public void A_damaged_book_changes_nothing(string text)
    {
        var book = new TradeBook { NextVisit = 5f };
        Assert.False(book.Load(text));
        Assert.Equal(5f, book.NextVisit);
    }

    [Fact]
    public void Texts_come_back_as_they_were_and_fit_into_a_packet()
    {
        var offer = Offer(new TradeBook(), Collectors, Bond.Allied);
        var text = TradeTalk.PackOffer(offer);
        Assert.InRange(text.Length, 1, 900);
        var read = TradeTalk.Offer(Collectors, text);
        Assert.Equal((offer.Name, offer.Bond), (read.Name, read.Bond));
        Assert.Equal(offer.Goods, read.Goods);
        Assert.Equal(offer.Wants, read.Wants);
        Assert.True(read.Goods.ContainsKey(TradeGoods.Hint));

        var dealers = new[] { new DealerNews(-5, "1f", 2, -100, 250), new DealerNews(7, "", 0, 0, 0) };
        Assert.Equal(dealers, TradeTalk.Dealers(TradeTalk.PackDealers(dealers)));
        Assert.Empty(TradeTalk.Dealers(null));
        Assert.Empty(TradeTalk.Dealers("1,a,99,0,0;1,a,1,999999,0;x"));

        var (number, dealer, deal) = TradeTalk.Asked(TradeTalk.Ask(3, -5, Make("433:2", "392:3,-1:1"))).Value;
        Assert.Equal((3, -5, 2, 1), (number, dealer, deal.Give[Meat], deal.Get[TradeGoods.Hint]));
        Assert.Equal((3, null), TradeTalk.Answered(TradeTalk.Answer(3, null)));
        Assert.Equal((4, "No | no."), TradeTalk.Answered(TradeTalk.Answer(4, "No | no.")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("deal|1|2|433:1")]
    [InlineData("deal|1|2|433:0|392:1")]
    [InlineData("deal|1|2|433:-5|392:1")]
    [InlineData("deal|1|2|433:501|392:1")]
    [InlineData("deal|1|2|433:1,433:1|392:1")]
    [InlineData("deal|1|2|x|392:1")]
    [InlineData("deal|1|2|433:99999999999|392:1")]
    public void Nonsense_is_not_heard(string text) => Assert.Null(TradeTalk.Asked(text));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void The_deal_for_getting_ready_is_agreed_to(int tribe)
    {
        var offer = Offer(new TradeBook(), tribe, Bond.Allied);
        Assert.Null(TradeRules.Problem(offer, TradeRules.Sample(offer)));
        Assert.Null(TradeRules.Sample(new TradeOffer(tribe, "", Bond.Allied, new Dictionary<int, int>(), new Dictionary<int, int>())));
    }

    [Fact]
    public void The_sack_is_a_closed_shape_of_the_right_size()
    {
        var shape = BagShape.Make();
        Assert.All(shape.Points, p => Assert.InRange(p, -0.4f, 0.4f));
        Assert.All(shape.Dark.Concat(shape.Bright), i => Assert.InRange(i, 0, shape.Points.Length / 3 - 1));
        Assert.True(shape.Dark.Length > 0 && shape.Bright.Length > 0);
        Assert.True(Symbols.Find("bag") >= Symbols.ForPlayers && Symbols.Names.Count <= Symbols.Columns * Symbols.Rows);
    }
}
