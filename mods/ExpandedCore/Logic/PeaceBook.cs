using System.Globalization;
using System.Text;

namespace ExpandedCore;

/// <summary>Somebody of a friendly tribe who died and whose place is still empty.</summary>
/// <param name="Type">The game's number of what he was.</param>
/// <param name="At">Hours of the world.</param>
public sealed record Fallen(int Tribe, float X, float Z, int Type, float At);

/// <summary>
/// What each tribe thinks of the players as a group: respect, who is the ally, which camps were found. The fear and hatred of single
/// players are in <see cref="TribeBook"/>, whose numbers of the tribes are used here. Kept in the world as text.
/// </summary>
public sealed class PeaceBook
{
    private const string Format = "1";
    private const int MostStrangers = 40;
    private const float SameCamp = 5f;

    private sealed class Entry
    {
        public float Respect;
        public float Hours;
        public float ClosedUntil;
        public bool Met;
        public float NextGift;
        /// <summary>When somebody new came last.</summary>
        public float Joined;
    }

    private readonly Entry[] _tribes;
    private readonly int[] _rivals;
    private readonly List<(float X, float Z)> _camps = new();
    private readonly List<(int Id, int Tribe, float Until, bool Guard)> _strangers = new();
    private readonly List<Fallen> _fallen = new();

    /// <param name="centres">Where the tribes live, in their order.</param>
    public PeaceBook(IReadOnlyList<(float X, float Z)> centres)
    {
        _tribes = centres.Select(_ => new Entry()).ToArray();
        _rivals = Rivals(centres);
    }

    public int Count => _tribes.Length;

    /// <summary>-1 when there is none.</summary>
    public int Ally { get; private set; } = -1;

    /// <summary>From when on the ally can send guards again.</summary>
    public float NextGuards { get; set; }

    /// <summary>From when on the players can call the ally again.</summary>
    public float NextCall { get; set; }

    /// <summary>From when on the ally may ask for help.</summary>
    public float NextPlea { get; set; }

    /// <summary>Null while nobody asks for help.</summary>
    public Plea Plea { get; set; }

    /// <summary>The tribe that attacks the ally: the rivals, or others who do not like the players either. -1 for none.</summary>
    public int EnemyOfAlly(float hours)
    {
        if (Ally < 0)
            return -1;
        return _rivals[Ally] is >= 0 and var rival ? rival : Enumerable.Range(0, Count).Where(t => t != Ally && BondOf(t, hours) <= Bond.Wary).Append(-1).First();
    }

    public IReadOnlyList<(float X, float Z)> Camps => _camps;

    /// <summary>Neighbours are rivals, always two of each other. With an odd number the last one has none.</summary>
    private static int[] Rivals(IReadOnlyList<(float X, float Z)> centres)
    {
        var rivals = Enumerable.Repeat(-1, centres.Count).ToArray();
        var pairs = from a in Enumerable.Range(0, centres.Count)
                    from b in Enumerable.Range(a + 1, centres.Count - a - 1)
                    orderby Tactics.Distance(centres[a].X, centres[a].Z, centres[b].X, centres[b].Z)
                    select (a, b);
        foreach (var (a, b) in pairs)
        {
            if (rivals[a] < 0 && rivals[b] < 0)
                (rivals[a], rivals[b]) = (b, a);
        }

        return rivals;
    }

    private bool Knows(int tribe) => tribe >= 0 && tribe < _tribes.Length;

    public int RivalOf(int tribe) => Knows(tribe) ? _rivals[tribe] : -1;

    /// <summary>Grows slowly while the players leave them alone.</summary>
    public float RespectOf(int tribe, float hours)
    {
        if (!Knows(tribe))
            return 0f;
        var entry = _tribes[tribe];
        var quiet = hours - Math.Max(entry.Hours, entry.ClosedUntil);
        if (!entry.Met || quiet <= 0f || entry.Respect >= PeaceRules.QuietEnds)
            return entry.Respect;
        return Math.Min(PeaceRules.QuietEnds, entry.Respect + quiet * PeaceRules.QuietPerDay / 24f);
    }

    /// <summary>Hours until good deeds count again, 0 when they do.</summary>
    public float ClosedFor(int tribe, float hours) => Knows(tribe) ? Math.Max(0f, _tribes[tribe].ClosedUntil - hours) : 0f;

    public Bond BondOf(int tribe, float hours)
    {
        if (!Knows(tribe) || ClosedFor(tribe, hours) > 0f)
            return Bond.Hostile;
        if (tribe == Ally)
            return Bond.Allied;
        var bond = PeaceRules.Of(RespectOf(tribe, hours));
        // The friend of my rival is no friend of mine.
        return Ally >= 0 && _rivals[tribe] == Ally && bond > Bond.Wary ? Bond.Wary : bond;
    }

    /// <summary>They would like to be allies.</summary>
    public bool Offers(int tribe, float hours) => Knows(tribe) && tribe != Ally && BondOf(tribe, hours) == Bond.Friendly && RespectOf(tribe, hours) >= PeaceRules.OffersFrom;

    /// <summary>Players came near them: from now on being left alone counts.</summary>
    /// <returns>True the first time.</returns>
    public bool Meet(int tribe, float hours)
    {
        if (!Knows(tribe) || _tribes[tribe].Met)
            return false;
        _tribes[tribe].Met = true;
        _tribes[tribe].Hours = hours;
        return true;
    }

    /// <returns>The bond before and after.</returns>
    public (Bond Before, Bond After) Do(int tribe, Deed deed, float hours)
    {
        if (!Knows(tribe))
            return default;
        var before = BondOf(tribe, hours);
        var worth = PeaceRules.Worth(deed);
        var closed = ClosedFor(tribe, hours);
        if (closed > 0f && worth > 0f)
        {
            // Only food helps now.
            if (deed == Deed.Food)
                _tribes[tribe].ClosedUntil -= Math.Min(closed, PeaceRules.FoodShortens);
            return (before, BondOf(tribe, hours));
        }

        Put(tribe, RespectOf(tribe, hours) + worth, hours);
        var entry = _tribes[tribe];
        entry.Met = true;
        if (PeaceRules.Closes(deed) is > 0f and var closes)
            entry.ClosedUntil = Math.Max(entry.ClosedUntil, hours + closes);
        if (tribe == Ally && (entry.Respect < PeaceRules.FriendlyFrom || entry.ClosedUntil > hours))
            (Ally, Plea) = (-1, null);
        ForgetTheDead(tribe, hours);
        return (before, BondOf(tribe, hours));
    }

    private void Put(int tribe, float respect, float hours) => (_tribes[tribe].Respect, _tribes[tribe].Hours) = (Math.Clamp(respect, 0f, 100f), hours);

    /// <summary>The players take the offer. The ally before stays on good terms at most, the rival takes it badly.</summary>
    /// <returns>The ally before, -1 when there was none.</returns>
    public int Accept(int tribe, float hours)
    {
        if (!Offers(tribe, hours))
            return -1;
        var old = Ally;
        Ally = tribe;
        (Plea, NextCall, NextPlea) = (null, 0f, hours + PleaRules.FirstAfter);
        if (old >= 0)
            Put(old, Math.Min(RespectOf(old, hours), PeaceRules.LeftAlly), hours);
        if (_rivals[tribe] is >= 0 and var rival)
            Put(rival, RespectOf(rival, hours) - PeaceRules.RivalLoses, hours);
        for (var other = 0; other < Count; other++)
            ForgetTheDead(other, hours);
        return old;
    }

    /// <summary>For tests.</summary>
    public void Force(int tribe, float respect, float hours)
    {
        if (!Knows(tribe))
            return;
        if (tribe == Ally)
            (Ally, Plea) = (-1, null);
        Put(tribe, respect, hours);
        _tribes[tribe].ClosedUntil = 0f;
        _tribes[tribe].NextGift = 0f;
        _tribes[tribe].Met = true;
        _tribes[tribe].Joined = 0f;
        ForgetTheDead(tribe, hours);
    }

    public bool GiftIsDue(int tribe, float hours) => BondOf(tribe, hours) >= Bond.Friendly && hours >= _tribes[tribe].NextGift;

    public void Gave(int tribe, float hours) => _tribes[tribe].NextGift = hours + PeaceRules.GiftEvery;

    // ---- camps ----

    public bool IsFound(float x, float z) => _camps.Any(c => Tactics.Distance(c.X, c.Z, x, z) < SameCamp);

    /// <returns>True when it is new.</returns>
    public bool Find(float x, float z)
    {
        if (IsFound(x, z))
            return false;
        _camps.Add((x, z));
        return true;
    }

    // ---- new members ----

    /// <summary>Those whose place is empty, the first who died first.</summary>
    public IReadOnlyList<Fallen> Dead => _fallen;

    /// <summary>Somebody of the tribe died. Only friends of the players find somebody new for him.</summary>
    /// <returns>True when somebody will come for him.</returns>
    public bool Fell(int tribe, float x, float z, int type, float hours)
    {
        if (BondOf(tribe, hours) < Bond.Friendly || _fallen.Count(f => f.Tribe == tribe) >= PeaceRules.MostFallen)
            return false;
        _fallen.Add(new Fallen(tribe, x, z, type, hours));
        return true;
    }

    /// <summary>For whom somebody new can come now, null when it is too early. One at a time in each tribe.</summary>
    public Fallen Due(float hours)
    {
        for (var i = 0; i < _fallen.Count; i++)
        {
            var dead = _fallen[i];
            var isFirst = true;
            for (var j = 0; j < i; j++)
                isFirst &= _fallen[j].Tribe != dead.Tribe;
            if (isFirst && hours >= Math.Max(dead.At, _tribes[dead.Tribe].Joined) + PeaceRules.JoinsAfter(BondOf(dead.Tribe, hours)))
                return dead;
        }

        return null;
    }

    /// <summary>His place is taken, or there is none any more.</summary>
    public void Replaced(Fallen dead, float hours)
    {
        if (_fallen.Remove(dead))
            _tribes[dead.Tribe].Joined = hours;
    }

    /// <summary>The players do not have to fight the same enemies again.</summary>
    private void ForgetTheDead(int tribe, float hours)
    {
        if (_fallen.Count > 0 && BondOf(tribe, hours) == Bond.Hostile)
            _fallen.RemoveAll(f => f.Tribe == tribe);
    }

    // ---- people away from home ----

    /// <summary>Somebody who is on the land of others, such as a raid or guards: the place says nothing about his tribe.</summary>
    /// <param name="until">Hours of the world when he is forgotten.</param>
    /// <param name="guard">Sent by the ally: goes away again when the time is over.</param>
    public void Sent(int id, int tribe, float until, bool guard = false)
    {
        _strangers.RemoveAll(s => s.Id == id);
        _strangers.Add((id, tribe, until, guard));
        if (_strangers.Count > MostStrangers)
            _strangers.RemoveAt(0);
    }

    /// <summary>Nobody is away from home.</summary>
    public bool AllAtHome => _strangers.Count == 0;

    public int? TribeOf(int id)
    {
        foreach (var stranger in _strangers)
        {
            if (stranger.Id == id)
                return stranger.Tribe;
        }

        return null;
    }

    public void Forget(int id) => _strangers.RemoveAll(s => s.Id == id);

    public IReadOnlyList<int> Guards => _strangers.Where(s => s.Guard).Select(s => s.Id).ToList();

    /// <summary>Guards whose time is over. Others whose time is over are forgotten.</summary>
    public IReadOnlyList<int> Over(float hours)
    {
        _strangers.RemoveAll(s => !s.Guard && hours >= s.Until);
        return _strangers.Where(s => hours >= s.Until).Select(s => s.Id).ToList();
    }

    // ---- the world ----

    public string Save()
    {
        var text = new StringBuilder(Format);
        foreach (var t in _tribes)
            text.Append(Line("B", t.Respect, t.Hours, t.ClosedUntil, t.Met ? 1 : 0, t.NextGift, t.Joined));
        text.Append(Line("A", Ally, NextGuards, NextCall, NextPlea));
        if (Plea != null)
            text.Append('\n').Append("P|").Append(Plea.Save());
        foreach (var (x, z) in _camps)
            text.Append(Line("C", x, z));
        foreach (var (id, tribe, until, guard) in _strangers)
            text.Append(Line("S", id, tribe, until, guard ? 1 : 0));
        foreach (var dead in _fallen)
            text.Append(Line("F", dead.Tribe, dead.X, dead.Z, dead.Type, dead.At));
        return text.ToString();
    }

    private static string Line(params object[] cells) => "\n" + string.Join("|", cells.Select(c => c is float f ? f.ToString("0.##", CultureInfo.InvariantCulture) : c));

    /// <returns>False when the text is damaged or for other tribes: then nothing is changed.</returns>
    public bool Load(string text)
    {
        var lines = (text ?? "").Split('\n');
        if (lines[0] != Format)
            return false;
        var tribes = new List<Entry>();
        var camps = new List<(float, float)>();
        var strangers = new List<(int, int, float, bool)>();
        var fallen = new List<Fallen>();
        var (ally, guards, call, ask) = (-1, 0f, 0f, 0f);
        Plea plea = null;
        try
        {
            foreach (var cells in lines.Skip(1).Select(l => l.Split('|')))
            {
                float Number(int i) => float.Parse(cells[i], CultureInfo.InvariantCulture) is var n && float.IsFinite(n) ? n : throw new FormatException();
                int Whole(int i) => int.Parse(cells[i], CultureInfo.InvariantCulture);
                switch (cells[0])
                {
                    case "B":
                        tribes.Add(new Entry { Respect = Math.Clamp(Number(1), 0f, 100f), Hours = Number(2), ClosedUntil = Number(3), Met = Whole(4) == 1, NextGift = Number(5), Joined = cells.Length > 6 ? Number(6) : 0f });
                        break;
                    case "A":
                        (ally, guards) = (Whole(1), Number(2));
                        // Worlds of older versions do not have these.
                        if (cells.Length > 4)
                            (call, ask) = (Number(3), Number(4));
                        break;
                    case "P":
                        plea = Plea.Read(cells.Skip(1).ToList());
                        break;
                    case "C":
                        camps.Add((Number(1), Number(2)));
                        break;
                    case "S":
                        strangers.Add((Whole(1), Whole(2), Number(3), Whole(4) == 1));
                        break;
                    case "F":
                        fallen.Add(new Fallen(Whole(1), Number(2), Number(3), Whole(4), Number(5)));
                        break;
                }
            }
        }
        catch (Exception e) when (e is FormatException or OverflowException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return false;
        }

        if (tribes.Count != _tribes.Length || ally < -1 || ally >= _tribes.Length)
            return false;
        tribes.CopyTo(_tribes);
        (Ally, NextGuards, NextCall, NextPlea) = (ally, guards, call, ask);
        Plea = ally >= 0 && plea != null && Knows(plea.Enemy) ? plea : null;
        _camps.Clear();
        _camps.AddRange(camps);
        _strangers.Clear();
        _strangers.AddRange(strangers.Where(s => Knows(s.Item2)));
        _fallen.Clear();
        _fallen.AddRange(fallen.Where(f => Knows(f.Tribe)));
        return true;
    }
}
