using System.Globalization;

namespace ExpandedCore;

public enum CartKind
{
    /// <summary>A golf cart of the game with our roof rack.</summary>
    Golf = 0,

    /// <summary>A log sled of the game with our crates.</summary>
    Cargo = 1,

    /// <summary>What was in a cart that is gone, on the ground. Things can only be taken out.</summary>
    Pile = 2,
}

/// <summary>
/// One cart and what is in it. The things are counted by a key: the number of the item, and behind a "~" what is special about this one
/// (how fresh the meat is, what is mounted on the gun), as the game itself writes it.
/// </summary>
public sealed class Cart
{
    private const int MostKeyLetters = 1400;
    private readonly SortedDictionary<string, int> _things = new(StringComparer.Ordinal);

    public int Id { get; init; }
    public CartKind Kind { get; internal set; }

    /// <summary>Where it was last. Only piles stay there, for the others it is needed to find them again after loading.</summary>
    public (float X, float Y, float Z) Place { get; set; }

    /// <summary>The game's number of the object in the network, the same on every PC. Empty when playing alone.</summary>
    public string Net { get; internal set; } = "";

    /// <summary>The cart that pulls this one, 0 for none.</summary>
    public int PulledBy { get; internal set; }

    public IReadOnlyDictionary<string, int> Things => _things;
    public bool Empty => _things.Count == 0;
    public int Total => _things.Values.Sum();

    public static string Key(int item, string special = "") => special == "" ? Text(item) : $"{Text(item)}~{special}";

    public static int ItemOf(string key)
    {
        var end = key.IndexOf('~');
        return int.TryParse(end < 0 ? key : key[..end], NumberStyles.None, CultureInfo.InvariantCulture, out var item) ? item : 0;
    }

    public static string SpecialOf(string key) => key.IndexOf('~') is var at and >= 0 ? key[(at + 1)..] : "";

    /// <summary>Keys come over the network, so only what this class would write itself is good.</summary>
    public static bool GoodKey(string key) =>
        key.Length <= MostKeyLetters && ItemOf(key) > 0 && key == Key(ItemOf(key), SpecialOf(key)) &&
        SpecialOf(key).All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '+' or '/' or '=');

    /// <summary>All of this item, special or not.</summary>
    public int CountOf(int item) => _things.Where(t => ItemOf(t.Key) == item).Sum(t => t.Value);

    /// <summary>Those of this item that may be used: how fresh meat is stands in the key.</summary>
    public int CountOf(int item, Func<string, bool> may) => _things.Where(t => ItemOf(t.Key) == item && may(t.Key)).Sum(t => t.Value);

    internal void Add(string key, int count)
    {
        var now = _things.GetValueOrDefault(key) + count;
        if (now > 0)
            _things[key] = now;
        else
            _things.Remove(key);
    }

    internal void MakePile()
    {
        Kind = CartKind.Pile;
        Net = "";
        PulledBy = 0;
    }

    /// <summary>For the guests: kind;net;pulled by;x;y;z;things. Only piles tell their place, or every step would be a message.</summary>
    public string ForGuests() => string.Join(';', (int)Kind, Net, Text(PulledBy), Number(Kind == CartKind.Pile ? Place.X : 0f), Number(Kind == CartKind.Pile ? Place.Y : 0f), Number(Kind == CartKind.Pile ? Place.Z : 0f), ThingsText());

    /// <summary>For the world: the same with its place, which is all there is to find it again.</summary>
    internal string ForWorld() => string.Join(';', Text(Id), (int)Kind, Text(PulledBy), Number(Place.X), Number(Place.Y), Number(Place.Z), ThingsText());

    private string ThingsText() => string.Join(',', _things.Select(t => $"{t.Key}:{Text(t.Value)}"));

    public static Cart FromHost(int id, string text)
    {
        var parts = text?.Split(';');
        return parts is { Length: 7 } && Read(id, parts[0], parts[2], parts[3], parts[4], parts[5], parts[6]) is { } cart ? With(cart, parts[1]) : null;
    }

    private static Cart With(Cart cart, string net)
    {
        cart.Net = net;
        return cart;
    }

    internal static Cart FromWorld(string line)
    {
        var parts = line.Split(';');
        return parts.Length == 7 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? Read(id, parts[1], parts[2], parts[3], parts[4], parts[5], parts[6]) : null;
    }

    private static Cart Read(int id, string kind, string pulledBy, string x, string y, string z, string things)
    {
        if (!int.TryParse(kind, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || !Enum.IsDefined((CartKind)number) ||
            !int.TryParse(pulledBy, NumberStyles.None, CultureInfo.InvariantCulture, out var puller) ||
            !TryNumber(x, out var px) || !TryNumber(y, out var py) || !TryNumber(z, out var pz))
            return null;
        var cart = new Cart { Id = id, Kind = (CartKind)number, PulledBy = puller, Place = (px, py, pz) };
        foreach (var thing in things.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var at = thing.LastIndexOf(':');
            if (at > 0 && int.TryParse(thing.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0 && GoodKey(thing[..at]))
                cart.Add(thing[..at], count);
        }

        return cart;
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
    private static string Number(float number) => number.ToString("0.##", CultureInfo.InvariantCulture);
    private static bool TryNumber(string text, out float number) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number);
}

/// <summary>The host's book of all carts. Every change goes through it, so two players can never take the same thing.</summary>
public sealed class CartBook
{
    /// <summary>Carts one behind the other, without the golf cart.</summary>
    public const int LongestTrain = 3;

    /// <summary>One cart is one message, and those have a limit.</summary>
    private const int MostLetters = 40_000;

    private readonly SortedDictionary<int, Cart> _carts = new();
    private int _nextId = 1;

    /// <summary>The number of the cart that changed, and the cart, or null when it is gone.</summary>
    public event Action<int, Cart> Changed;

    public IReadOnlyDictionary<int, Cart> Carts => _carts;

    public Cart Add(CartKind kind, string net, (float X, float Y, float Z) place)
    {
        var cart = new Cart { Id = _nextId++, Kind = kind, Net = net, Place = place };
        _carts[cart.Id] = cart;
        Changed?.Invoke(cart.Id, cart);
        return cart;
    }

    public void SetNet(Cart cart, string net)
    {
        if (cart.Net == net)
            return;
        cart.Net = net;
        Changed?.Invoke(cart.Id, cart);
    }

    /// <returns>How many of them went in.</returns>
    /// <param name="most">The most of this item the cart holds, special ones counted too.</param>
    public int Put(int id, string key, int count, int most)
    {
        if (count <= 0 || !Cart.GoodKey(key) || !_carts.TryGetValue(id, out var cart) || cart.Kind == CartKind.Pile)
            return 0;
        var fits = Math.Min(count, most - cart.CountOf(Cart.ItemOf(key)));
        if (fits <= 0 || cart.ForGuests().Length + key.Length > MostLetters)
            return 0;
        cart.Add(key, fits);
        Changed?.Invoke(id, cart);
        return fits;
    }

    /// <summary>What did not fit into a player's bag goes back, even when the cart is full or a pile by now.</summary>
    public bool PutBack(int id, string key, int count)
    {
        if (count <= 0 || !Cart.GoodKey(key) || !_carts.TryGetValue(id, out var cart))
            return false;
        cart.Add(key, count);
        Changed?.Invoke(id, cart);
        return true;
    }

    /// <returns>How many the player gets.</returns>
    public int Take(int id, string key, int count)
    {
        if (count <= 0 || !_carts.TryGetValue(id, out var cart))
            return 0;
        var got = Math.Min(count, cart.Things.GetValueOrDefault(key));
        if (got <= 0)
            return 0;
        cart.Add(key, -got);
        if (cart.Empty && cart.Kind == CartKind.Pile)
            Remove(id);
        else
            Changed?.Invoke(id, cart);
        return got;
    }

    /// <summary>For crafting, building and cooking: any of this item that may be used, plain ones first. Piles are for picking up only.</summary>
    /// <returns>How many left the cart.</returns>
    public int TakeAny(int id, int item, int count, Func<string, bool> may)
    {
        if (!_carts.TryGetValue(id, out var cart) || cart.Kind == CartKind.Pile)
            return 0;
        var got = 0;
        foreach (var key in cart.Things.Keys.Where(k => Cart.ItemOf(k) == item && may(k)).OrderBy(k => k.Length).ToList())
        {
            if (got >= count)
                break;
            got += Take(id, key, count - got);
        }

        return got;
    }

    /// <summary>Lets a cart pull another one.</summary>
    /// <returns>Null when it is done, otherwise why not.</returns>
    public string Hitch(int id, int puller)
    {
        if (!_carts.TryGetValue(id, out var cart) || cart.Kind != CartKind.Cargo)
            return "Only a cargo cart can be pulled.";
        if (!_carts.TryGetValue(puller, out var front) || front.Kind == CartKind.Pile || id == puller)
            return "There is nothing to hitch it to.";
        if (cart.PulledBy != 0)
            return "It is hitched already.";
        if (_carts.Values.Any(c => c.PulledBy == puller))
            return "Something is hitched there already.";
        // Everything in front of it: the golf cart does not count.
        var ahead = 0;
        for (var at = front; at != null; at = _carts.GetValueOrDefault(at.PulledBy))
        {
            if (at.Id == id)
                return "These carts already pull each other.";
            ahead += at.Kind == CartKind.Cargo ? 1 : 0;
        }

        if (ahead + 1 + Behind(id) > LongestTrain)
            return $"At most {LongestTrain} carts in a row.";
        cart.PulledBy = puller;
        Changed?.Invoke(id, cart);
        return null;
    }

    private int Behind(int id)
    {
        var count = 0;
        while (count <= LongestTrain && _carts.Values.FirstOrDefault(c => c.PulledBy == id) is { } next)
        {
            id = next.Id;
            count++;
        }

        return count;
    }

    public bool Unhitch(int id)
    {
        if (!_carts.TryGetValue(id, out var cart) || cart.PulledBy == 0)
            return false;
        cart.PulledBy = 0;
        Changed?.Invoke(id, cart);
        return true;
    }

    /// <summary>The cart was destroyed or taken apart. What was in it stays on the ground.</summary>
    public void Wrecked(int id)
    {
        if (!_carts.TryGetValue(id, out var cart))
            return;
        FreeBehind(id);
        if (cart.Empty)
        {
            Remove(id);
            return;
        }

        cart.MakePile();
        Changed?.Invoke(id, cart);
    }

    /// <summary>A player picked the cart up and put it down somewhere else: what was left behind is in it again.</summary>
    public Cart Moved(int id, string net, (float X, float Y, float Z) place)
    {
        if (!_carts.TryGetValue(id, out var cart) || cart.Kind != CartKind.Pile)
            return Add(CartKind.Cargo, net, place);
        cart.Kind = CartKind.Cargo;
        cart.Net = net;
        cart.Place = place;
        Changed?.Invoke(id, cart);
        return cart;
    }

    public void Remove(int id)
    {
        if (!_carts.Remove(id))
            return;
        FreeBehind(id);
        Changed?.Invoke(id, null);
    }

    private void FreeBehind(int id)
    {
        foreach (var behind in _carts.Values.Where(c => c.PulledBy == id).ToList())
            Unhitch(behind.Id);
    }

    public void RemoveAll()
    {
        foreach (var id in _carts.Keys.ToList())
            Remove(id);
        _nextId = 1;
    }

    /// <summary>One line per cart. Golf carts that hold and pull nothing are left out: the game has them anyway.</summary>
    public string Save() => string.Join('\n', _carts.Values.Where(c => c.Kind != CartKind.Golf || !c.Empty || _carts.Values.Any(o => o.PulledBy == c.Id)).Select(c => c.ForWorld()));

    /// <returns>How many lines could not be read.</returns>
    public int Load(string text)
    {
        RemoveAll();
        var bad = 0;
        foreach (var line in (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Cart.FromWorld(line) is { } cart && _carts.TryAdd(cart.Id, cart))
                _nextId = Math.Max(_nextId, cart.Id + 1);
            else
                bad++;
        }

        foreach (var cart in _carts.Values)
        {
            if (cart.PulledBy != 0 && (cart.Kind != CartKind.Cargo || cart.PulledBy == cart.Id || !_carts.ContainsKey(cart.PulledBy)))
                cart.PulledBy = 0;
            Changed?.Invoke(cart.Id, cart);
        }

        return bad;
    }
}
