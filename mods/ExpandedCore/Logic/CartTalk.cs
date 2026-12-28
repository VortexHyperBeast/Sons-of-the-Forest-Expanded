using System.Globalization;

namespace ExpandedCore;

/// <summary>What a player asks the host for: put|cart|key|count, take|cart|key|count, back|cart|key|count, hitch|cart|puller, free|cart.</summary>
public static class CartTalk
{
    /// <param name="Text">What the player is told, null for nothing.</param>
    /// <param name="Key">What the player gets into the bag, null for nothing.</param>
    public readonly record struct Answer(string Text, string Key = null, int Count = 0, bool Refund = false, int Cart = 0)
    {
        public override string ToString() => string.Join('|', Whole(Cart), Refund ? "1" : "0", Key ?? "", Whole(Count), Text ?? "");

        public static Answer? Read(string text)
        {
            var parts = (text ?? "").Split('|', 5);
            if (parts.Length != 5 || !Number(parts[0], out var cart) || !Number(parts[3], out var count) || (parts[2] != "" && (count <= 0 || !ExpandedCore.Cart.GoodKey(parts[2]))))
                return null;
            return new Answer(parts[4] == "" ? null : parts[4], parts[2] == "" ? null : parts[2], count, parts[1] == "1", cart);
        }
    }

    public static string Put(int cart, string key, int count) => $"put|{Whole(cart)}|{key}|{Whole(count)}";
    public static string Take(int cart, string key, int count) => $"take|{Whole(cart)}|{key}|{Whole(count)}";
    public static string Back(int cart, string key, int count) => $"back|{Whole(cart)}|{key}|{Whole(count)}";
    public static string Hitch(int cart, int puller) => $"hitch|{Whole(cart)}|{Whole(puller)}";
    public static string Free(int cart) => $"free|{Whole(cart)}";

    /// <param name="mostOf">How many of an item this kind of cart holds; 0 if it may not go in at all.</param>
    /// <param name="near">Are these two close enough to be hitched?</param>
    public static Answer Do(CartBook book, string request, Func<CartKind, int, int> mostOf, Func<int, int, bool> near)
    {
        var parts = (request ?? "").Split('|');
        if (parts.Length < 2 || !Number(parts[1], out var id))
            return new Answer("The host did not understand this.");
        var cart = book.Carts.GetValueOrDefault(id);
        switch (parts[0])
        {
            case "put" when parts.Length == 4 && ExpandedCore.Cart.GoodKey(parts[2]) && Number(parts[3], out var count) && count > 0:
                var most = cart == null ? 0 : mostOf(cart.Kind, ExpandedCore.Cart.ItemOf(parts[2]));
                var fits = most <= 0 ? 0 : book.Put(id, parts[2], count, most);
                // The things have left the player's bag already.
                return fits == count ? new Answer(null, Cart: id) : new Answer(cart == null ? "This cart is gone." : most <= 0 ? "This cannot go in there." : "It is full.", parts[2], count - fits, true, id);
            case "take" when parts.Length == 4 && Number(parts[3], out var wanted) && wanted > 0:
                var got = book.Take(id, parts[2], wanted);
                return got > 0 ? new Answer(null, parts[2], got, false, id) : new Answer("Somebody was faster.", Cart: id);
            case "back" when parts.Length == 4 && Number(parts[3], out var extra) && extra > 0:
                return book.PutBack(id, parts[2], extra) ? new Answer(null, Cart: id) : new Answer("There is no room for all of it.", Cart: id);
            case "hitch" when parts.Length == 3 && Number(parts[2], out var puller):
                if (cart == null || !book.Carts.ContainsKey(puller))
                    return new Answer("This cart is gone.");
                return new Answer(near(id, puller) ? book.Hitch(id, puller) ?? "Hitched." : "They are too far apart.", Cart: id);
            case "free" when parts.Length == 2:
                return new Answer(book.Unhitch(id) ? "Unhitched." : null, Cart: id);
            default:
                return new Answer("The host did not understand this.");
        }
    }

    private static bool Number(string text, out int number) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    private static string Whole(int number) => number.ToString(CultureInfo.InvariantCulture);
}
