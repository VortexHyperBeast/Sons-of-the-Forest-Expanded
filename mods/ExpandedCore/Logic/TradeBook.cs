using System.Globalization;
using System.Text;

namespace ExpandedCore;

/// <summary>Somebody who trades for his tribe right now.</summary>
/// <param name="Until">Hours of the world when he goes home.</param>
/// <param name="Sent">Made for this by the mod, so he disappears again. The others live in the camp.</param>
/// <param name="Visits">Goes to the players. The others stay at their camp.</param>
public sealed record Dealer(int Id, int Tribe, float Until, bool Sent, bool Visits);

/// <summary>
/// What each tribe has left to sell and still wants to buy, for all players together. Only the host has it, and every deal goes through
/// it, so nobody can buy what somebody else just got. Kept in the world as text.
/// </summary>
public sealed class TradeBook
{
    private const string Format = "1";

    /// <summary>How much of something is gone, at which hour. It comes back by itself.</summary>
    private readonly Dictionary<(int Tribe, int Item), (float Gone, float Hours)> _used = new();
    private readonly Dictionary<int, float> _thanks = new();

    /// <summary>From when on a trader may visit the players again.</summary>
    public float NextVisit { get; set; }

    public List<Dealer> Dealers { get; } = new();

    private float Gone(int tribe, int item, int most, float hours) =>
        _used.TryGetValue((tribe, item), out var used) ? Math.Max(0f, used.Gone - Math.Max(0f, hours - used.Hours) * most / TradeRules.RefillHours) : 0f;

    private int Left(int tribe, int item, int most, float hours) => Math.Max(0, (int)MathF.Floor(most - Gone(tribe, item, most, hours) + 0.001f));

    private void Use(int tribe, int item, int most, int count, float hours) => _used[(tribe, item)] = (Gone(tribe, item, most, hours) + count, hours);

    public int LeftOf(Good good, int tribe, float hours) => Left(tribe, good.Item, TradeRules.MostOf(good, tribe), hours);

    /// <summary>How many of it they still take.</summary>
    public int WantedOf(Want want, int tribe, float hours) => Left(tribe, want.Item, want.Most, hours);

    /// <param name="exists">The game may lose a thing in an update.</param>
    public TradeOffer OfferOf(int tribe, string name, Bond bond, float hours, Func<int, bool> exists) => new(tribe, name, bond,
        TradeGoods.Goods.Where(g => bond >= g.From && exists(g.Item)).Select(g => (g.Item, LeftOf(g, tribe, hours))).Where(g => g.Item2 > 0).ToDictionary(g => g.Item, g => g.Item2),
        TradeGoods.Wants.Where(w => exists(w.Item)).Select(w => (w.Item, WantedOf(w, tribe, hours))).Where(w => w.Item2 > 0).ToDictionary(w => w.Item, w => w.Item2));

    /// <returns>Null when it was done, otherwise why not, for the player.</returns>
    public string Do(TradeOffer offer, Deal deal, float hours)
    {
        if (TradeRules.Problem(offer, deal) is { } problem)
            return problem;
        foreach (var (item, count) in deal.Get)
            Use(offer.Tribe, item, TradeRules.MostOf(TradeGoods.Good(item), offer.Tribe), count, hours);
        foreach (var (item, count) in deal.Give)
            Use(offer.Tribe, item, TradeGoods.Want(item).Most, count, hours);
        return null;
    }

    /// <summary>The first deal of a day is worth some respect.</summary>
    public bool Thanks(int tribe, float hours)
    {
        if (_thanks.TryGetValue(tribe, out var last) && hours - last < TradeRules.ThanksEvery)
            return false;
        _thanks[tribe] = hours;
        return true;
    }

    /// <summary>For tests.</summary>
    public void Refill(int tribe)
    {
        foreach (var key in _used.Keys.Where(k => k.Tribe == tribe).ToList())
            _used.Remove(key);
        _thanks.Remove(tribe);
    }

    /// <summary>For tests: so many are left, whatever the tribe is good at.</summary>
    public void Leave(int tribe, int item, int count, float hours)
    {
        if (TradeGoods.Good(item) is { } good)
            _used[(tribe, item)] = (Math.Max(0, TradeRules.MostOf(good, tribe) - count), hours);
    }

    // ---- the world ----

    public string Save(float hours)
    {
        var text = new StringBuilder(Format);
        text.Append(Line("V", NextVisit));
        foreach (var ((tribe, item), used) in _used.OrderBy(u => u.Key.Tribe).ThenBy(u => u.Key.Item))
        {
            // What came back long ago needs no line.
            if (hours - used.Hours < TradeRules.RefillHours * 2f)
                text.Append(Line("U", tribe, item, used.Gone, used.Hours));
        }

        foreach (var (tribe, last) in _thanks.OrderBy(t => t.Key))
            text.Append(Line("T", tribe, last));
        foreach (var d in Dealers)
            text.Append(Line("D", d.Id, d.Tribe, d.Until, d.Sent ? 1 : 0, d.Visits ? 1 : 0));
        return text.ToString();
    }

    private static string Line(params object[] cells) => "\n" + string.Join('|', cells.Select(c => c is float f ? f.ToString("0.##", CultureInfo.InvariantCulture) : c));

    /// <returns>False when the text is damaged: then nothing is changed.</returns>
    public bool Load(string text)
    {
        var lines = (text ?? "").Split('\n');
        if (lines[0] != Format)
            return false;
        var visit = 0f;
        var used = new Dictionary<(int, int), (float, float)>();
        var thanks = new Dictionary<int, float>();
        var dealers = new List<Dealer>();
        try
        {
            foreach (var cells in lines.Skip(1).Select(l => l.Split('|')))
            {
                float Number(int i) => float.Parse(cells[i], CultureInfo.InvariantCulture) is var n && float.IsFinite(n) ? n : throw new FormatException();
                int Whole(int i) => int.Parse(cells[i], CultureInfo.InvariantCulture);
                switch (cells[0])
                {
                    case "V":
                        visit = Number(1);
                        break;
                    case "U":
                        used[(Whole(1), Whole(2))] = (Math.Clamp(Number(3), 0f, 1000f), Number(4));
                        break;
                    case "T":
                        thanks[Whole(1)] = Number(2);
                        break;
                    case "D":
                        dealers.Add(new Dealer(Whole(1), Whole(2), Number(3), Whole(4) == 1, Whole(5) == 1));
                        break;
                }
            }
        }
        catch (Exception e) when (e is FormatException or OverflowException or IndexOutOfRangeException)
        {
            return false;
        }

        NextVisit = visit;
        _used.Clear();
        foreach (var (key, value) in used)
            _used[key] = value;
        _thanks.Clear();
        foreach (var (key, value) in thanks)
            _thanks[key] = value;
        Dealers.Clear();
        Dealers.AddRange(dealers);
        return true;
    }
}
