namespace ExpandedCore;

/// <summary>What a player lays down and what he wants for it. Item and how many.</summary>
public sealed class Deal
{
    /// <summary>As many as the window has places for.</summary>
    public const int MostKinds = 5;

    public Dictionary<int, int> Give { get; init; } = new();
    public Dictionary<int, int> Get { get; init; } = new();
    public bool IsEmpty => Give.Count == 0 && Get.Count == 0;
}

/// <summary>What a tribe sells and buys right now: item and how many.</summary>
/// <param name="Name">Such as "The tribe in the north": only the host knows where they live.</param>
public sealed record TradeOffer(int Tribe, string Name, Bond Bond, IReadOnlyDictionary<int, int> Goods, IReadOnlyDictionary<int, int> Wants);

/// <summary>Prices and conditions of trading. Times are hours of the game. The same on every PC, only the host's word counts.</summary>
public static class TradeRules
{
    /// <summary>An empty stock is full again after this time.</summary>
    public const float RefillHours = 96f;
    public const float ThanksEvery = 24f;
    public const float VisitEvery = 72f;
    public const float VisitLasts = 10f;
    /// <summary>He comes by day, and early enough to be home before the night.</summary>
    public const float VisitsFrom = 7f, VisitsUntil = 15f;

    /// <summary>What a tribe is good at: it has twice as much of it, and cheaper.</summary>
    public static Ware SpecialtyOf(int tribe) => (tribe % 3) switch { 0 => Ware.Nature, 1 => Ware.Materials, _ => Ware.Electronics };

    public static string NameOf(Ware ware) => ware switch
    {
        Ware.Nature => "hunters",
        Ware.Materials => "craftsmen",
        _ => "collectors of machine parts",
    };

    public static int MostOf(Good good, int tribe) => good.Most * (good.Ware == SpecialtyOf(tribe) ? 2 : 1);

    public static int PriceOf(Good good, int tribe, Bond bond) =>
        Math.Max(1, (int)MathF.Ceiling(good.Price * (good.Ware == SpecialtyOf(tribe) ? 0.8f : 1f) * (bond == Bond.Allied ? 0.85f : 1f) - 0.001f));

    /// <summary>What the player's side is worth.</summary>
    public static int WorthOf(Deal deal) => deal.Give.Sum(g => (TradeGoods.Want(g.Key)?.Worth ?? 0) * g.Value);

    /// <summary>What the tribe's side costs.</summary>
    public static int CostOf(TradeOffer offer, Deal deal) => deal.Get.Sum(g => TradeGoods.Good(g.Key) is { } good ? PriceOf(good, offer.Tribe, offer.Bond) * g.Value : 0);

    /// <summary>Good things are not sold for a heap of berries: half of what they cost has to be paid with something as good.</summary>
    /// <returns>What is missing, null when it is fine.</returns>
    private static Ware? Lacks(TradeOffer offer, Deal deal)
    {
        foreach (var ware in new[] { Ware.Rare, Ware.Electronics, Ware.Materials })
        {
            var cost = deal.Get.Where(g => TradeGoods.Good(g.Key).Ware >= ware).Sum(g => PriceOf(TradeGoods.Good(g.Key), offer.Tribe, offer.Bond) * g.Value);
            var paid = deal.Give.Where(g => TradeGoods.Want(g.Key).For >= ware).Sum(g => TradeGoods.Want(g.Key).Worth * g.Value);
            if (cost > 0 && paid * 2 < cost)
                return ware;
        }

        return null;
    }

    /// <summary>A deal they surely agree to: all they take of one precious thing, for their cheapest one. Null when they have nothing.</summary>
    public static Deal Sample(TradeOffer offer)
    {
        var want = TradeGoods.Wants.Where(w => offer.Wants.ContainsKey(w.Item)).MaxBy(w => w.For);
        var good = TradeGoods.Goods.Where(g => offer.Goods.ContainsKey(g.Item)).MinBy(g => PriceOf(g, offer.Tribe, offer.Bond));
        return want == null || good == null ? null : new Deal { Give = new Dictionary<int, int> { [want.Item] = offer.Wants[want.Item] }, Get = new Dictionary<int, int> { [good.Item] = 1 } };
    }

    /// <returns>Null when the tribe agrees, otherwise why not, for the player.</returns>
    public static string Problem(TradeOffer offer, Deal deal)
    {
        if (offer.Bond < Bond.Friendly)
            return "They do not trade with you any more.";
        if (deal.Get.Count == 0)
            return "Choose something of theirs.";
        if (deal.Give.Count == 0)
            return "Lay down something for it.";
        if (deal.Give.Count > Deal.MostKinds || deal.Get.Count > Deal.MostKinds || deal.Give.Concat(deal.Get).Any(t => t.Value <= 0))
            return "This is not possible.";
        foreach (var (item, count) in deal.Get)
        {
            if (TradeGoods.Good(item) == null || count > offer.Goods.GetValueOrDefault(item))
                return "They do not have that many any more.";
        }

        foreach (var (item, count) in deal.Give)
        {
            if (TradeGoods.Want(item) == null || count > offer.Wants.GetValueOrDefault(item))
                return "They do not want that many.";
        }

        if (WorthOf(deal) < CostOf(offer, deal))
            return "They want more for it.";
        return Lacks(offer, deal) switch
        {
            Ware.Rare => "For this they want rare things, such as parts of mutants.",
            Ware.Electronics => "For this they want weapons, ammunition or armour as well.",
            Ware.Materials => "For this they want medicine, drinks or better as well.",
            _ => null,
        };
    }

    /// <summary>May a trader set out to the players now?</summary>
    /// <param name="clock">Hour of the day.</param>
    public static bool VisitIsDue(float hours, float next, float clock) => hours >= next && clock is >= VisitsFrom and < VisitsUntil;
}
