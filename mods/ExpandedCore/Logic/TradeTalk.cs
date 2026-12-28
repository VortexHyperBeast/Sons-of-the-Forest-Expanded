using System.Globalization;

namespace ExpandedCore;

/// <summary>Where a trader is, for every player.</summary>
/// <param name="Net">The network number of his body, empty while he has none.</param>
/// <param name="Id">For the host, and for somebody alone, where there is no network.</param>
public sealed record DealerNews(int Id, string Net, int Tribe, int X, int Z);

/// <summary>What the PCs tell each other about trading, as short texts.</summary>
public static class TradeTalk
{
    public const int MostDealers = 6;
    private const int MostOfOne = 500;
    private const int LongestText = 1500;

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
    private static bool Read(string text, out int number) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);

    public static string Pack(IEnumerable<KeyValuePair<int, int>> things) => string.Join(',', things.OrderBy(t => t.Key).Select(t => $"{Text(t.Key)}:{Text(t.Value)}"));

    /// <returns>Null when something is wrong with it.</returns>
    public static Dictionary<int, int> Things(string text)
    {
        var things = new Dictionary<int, int>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var cells = part.Split(':');
            if (cells.Length != 2 || !Read(cells[0], out var item) || !Read(cells[1], out var count) || count is <= 0 or > MostOfOne || !things.TryAdd(item, count))
                return null;
        }

        return things;
    }

    // ---- to everybody ----

    public static string PackOffer(TradeOffer offer) => $"{(int)offer.Bond}|{Pack(offer.Goods)}|{Pack(offer.Wants)}|{offer.Name}";

    public static TradeOffer Offer(int tribe, string text)
    {
        var cells = (text ?? "").Split('|', 4);
        if (cells.Length != 4 || !Read(cells[0], out var bond) || !Enum.IsDefined((Bond)bond) || Things(cells[1]) is not { } goods || Things(cells[2]) is not { } wants)
            return null;
        return new TradeOffer(tribe, cells[3], (Bond)bond, goods, wants);
    }

    public static string PackDealers(IEnumerable<DealerNews> dealers) => string.Join(';', dealers.Take(MostDealers).Select(d => $"{Text(d.Id)},{d.Net},{Text(d.Tribe)},{Text(d.X)},{Text(d.Z)}"));

    public static List<DealerNews> Dealers(string text)
    {
        var dealers = new List<DealerNews>();
        foreach (var cells in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(',')))
        {
            if (dealers.Count < MostDealers && cells.Length == 5 && Read(cells[0], out var id) && Read(cells[2], out var tribe) && Read(cells[3], out var x) && Read(cells[4], out var z)
                && tribe is >= 0 and < TribeBook.Most && Math.Abs((long)x) <= Mark.Edge && Math.Abs((long)z) <= Mark.Edge)
                dealers.Add(new DealerNews(id, cells[1], tribe, x, z));
        }

        return dealers;
    }

    // ---- one player and the host ----

    /// <param name="number">Counted by the player, so that he knows which deal an answer belongs to.</param>
    public static string Ask(int number, int dealer, Deal deal) => $"deal|{Text(number)}|{Text(dealer)}|{Pack(deal.Give)}|{Pack(deal.Get)}";

    /// <summary>A guest may send anything.</summary>
    public static (int Number, int Dealer, Deal Deal)? Asked(string text)
    {
        if (text == null || text.Length > LongestText)
            return null;
        var cells = text.Split('|');
        if (cells.Length != 5 || cells[0] != "deal" || !Read(cells[1], out var number) || !Read(cells[2], out var dealer) || Things(cells[3]) is not { } give || Things(cells[4]) is not { } get)
            return null;
        return (number, dealer, new Deal { Give = give, Get = get });
    }

    /// <param name="problem">Null: the deal is done.</param>
    public static string Answer(int number, string problem) => problem == null ? $"yes|{Text(number)}|" : $"no|{Text(number)}|{problem}";

    public static (int Number, string Problem)? Answered(string text)
    {
        var cells = (text ?? "").Split('|', 3);
        if (cells.Length != 3 || cells[0] is not ("yes" or "no") || !Read(cells[1], out var number))
            return null;
        return (number, cells[0] == "yes" ? null : cells[2]);
    }
}
