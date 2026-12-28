namespace ExpandedCore;

/// <summary>How valuable something is, for goods and for what is paid with. In this order.</summary>
public enum Ware
{
    /// <summary>What lies in the wood. Paid with food.</summary>
    Nature,
    /// <summary>What somebody has made. Paid with medicine and drinks.</summary>
    Materials,
    /// <summary>Parts of machines. Paid with weapons, ammunition and armour.</summary>
    Electronics,
    /// <summary>Only for allies. Paid with parts of mutants and trophies.</summary>
    Rare,
}

/// <param name="Most">How many a tribe has when nobody bought any.</param>
/// <param name="From">What the players have to be for them.</param>
public sealed record Good(int Item, int Price, int Most, Ware Ware, Bond From = Bond.Friendly);

/// <param name="Most">How many they take before they have enough for some days.</param>
/// <param name="For">What this pays for: goods up to this value.</param>
public sealed record Want(int Item, int Worth, int Most, Ware For);

/// <summary>
/// What tribes sell and buy, by the game's numbers of the items. Nothing is in both lists, and nothing that can be crafted from goods is
/// worth more than they cost, or players would get rich by going in circles. Things of the story and tools that exist only once are in
/// neither: nobody can trade them away.
/// </summary>
public static class TradeGoods
{
    /// <summary>No item: a place that the player has not found yet appears on the map.</summary>
    public const int Hint = -1;

    public static readonly IReadOnlyList<Good> Goods = new Good[]
    {
        new(392, 1, 20, Ware.Nature), // Stick
        new(393, 1, 10, Ware.Nature), // Rock
        new(479, 1, 12, Ware.Nature), // Feather
        new(405, 1, 10, Ware.Nature), // Bone
        new(472, 3, 4, Ware.Nature), // Deer hide
        new(415, 2, 6, Ware.Materials), // Cloth
        new(403, 4, 4, Ware.Materials), // Rope
        new(419, 5, 4, Ware.Materials), // Duct tape
        new(504, 6, 2, Ware.Materials), // Tarp
        new(418, 6, 3, Ware.Electronics), // Wire
        new(527, 6, 3, Ware.Electronics), // Batteries
        new(635, 6, 2, Ware.Electronics), // Light bulb
        new(416, 10, 2, Ware.Electronics), // Circuit board
        new(390, 12, 2, Ware.Rare, Bond.Allied), // Printer resin
        new(664, 12, 3, Ware.Rare, Bond.Allied), // Solafite ore
        new(553, 15, 2, Ware.Rare, Bond.Allied), // Tech mesh
        new(Hint, 15, 1, Ware.Rare, Bond.Allied),
    };

    public static readonly IReadOnlyList<Want> Wants = new Want[]
    {
        new(433, 2, 8, Ware.Nature), // Meat
        new(436, 2, 8, Ware.Nature), // Fish
        new(466, 1, 10, Ware.Nature), // Oyster
        new(401, 2, 4, Ware.Nature), // Turtle egg
        new(434, 2, 6, Ware.Nature), // Canned food
        new(464, 1, 4, Ware.Nature), // Cat food
        new(421, 2, 5, Ware.Nature), // Ramen noodles
        new(425, 2, 4, Ware.Nature), // Cereals
        new(441, 2, 5, Ware.Nature), // Energy bar
        new(438, 3, 4, Ware.Nature), // Ready meal
        new(437, 5, 5, Ware.Materials), // Pills
        new(414, 5, 5, Ware.Materials), // Vodka
        new(455, 3, 4, Ware.Materials), // Health mix
        new(456, 5, 3, Ware.Materials), // Health mix plus
        new(461, 3, 4, Ware.Materials), // Energy mix
        new(462, 5, 3, Ware.Materials), // Energy mix plus
        new(439, 3, 5, Ware.Materials), // Energy drink
        new(502, 1, 20, Ware.Materials), // Coins
        new(474, 3, 4, Ware.Electronics), // Spear
        new(477, 5, 2, Ware.Electronics), // Club
        new(381, 6, 4, Ware.Electronics), // Grenade
        new(388, 5, 4, Ware.Electronics), // Molotov
        new(417, 9, 2, Ware.Electronics), // Time bomb
        new(362, 1, 20, Ware.Electronics), // 9 mm
        new(364, 1, 10, Ware.Electronics), // Buckshot
        new(363, 1, 10, Ware.Electronics), // Slugs
        new(387, 1, 10, Ware.Electronics), // Rifle ammunition
        new(368, 1, 10, Ware.Electronics), // Crossbow bolts
        new(519, 4, 3, Ware.Electronics), // Hide armour
        new(494, 5, 4, Ware.Electronics), // Bone armour
        new(554, 12, 2, Ware.Electronics), // Tech armour
        new(592, 6, 6, Ware.Rare), // Creepy skin
        new(593, 8, 3, Ware.Rare), // Creepy armour
        new(651, 4, 2, Ware.Rare), // Deer head
        new(652, 8, 1, Ware.Rare), // Moose head
    };

    private static readonly Dictionary<int, Good> GoodByItem = Goods.ToDictionary(g => g.Item);
    private static readonly Dictionary<int, Want> WantByItem = Wants.ToDictionary(w => w.Item);

    /// <summary>Null when they do not sell it.</summary>
    public static Good Good(int item) => GoodByItem.GetValueOrDefault(item);

    /// <summary>Null when they do not want it.</summary>
    public static Want Want(int item) => WantByItem.GetValueOrDefault(item);
}
