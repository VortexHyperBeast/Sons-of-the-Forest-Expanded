using ExpandedCore;
using Xunit;

public sealed class StorageTests
{
    private const int Stick = 392, Tape = 419, Rope = 403, Axe = 356;

    private static Func<int, int> Has(params (int Item, int Count)[] things) => i => things.Where(t => t.Item == i).Sum(t => t.Count);

    private static List<StorageRules.Offer> Offers(Func<int, int> mat, Func<int, int> bag, Func<int, int> storage, params Things[][] recipes) =>
        StorageRules.Offers(recipes, mat, bag, storage, i => i != Axe);

    private static readonly Things[] Spear = { new(Stick, 3), new(Tape, 1) };

    [Fact]
    public void The_bag_comes_first()
    {
        var offer = Assert.Single(Offers(Has((Stick, 1)), Has((Stick, 1)), Has((Stick, 9), (Tape, 9)), Spear));
        Assert.Equal(new Things[] { new(Stick, 2), new(Tape, 1) }, offer.ToMat);
        Assert.Equal(new Things[] { new(Stick, 1), new(Tape, 1) }, offer.FromStorage);
    }

    [Fact]
    public void No_offer_without_need_or_without_enough()
    {
        Assert.Empty(Offers(Has((Stick, 3)), Has((Tape, 1)), Has((Tape, 5)), Spear)); // All in the bag.
        Assert.Empty(Offers(Has((Stick, 1)), Has(), Has((Stick, 1), (Tape, 1)), Spear)); // One stick is missing.
        Assert.Empty(Offers(Has((Stick, 3), (Tape, 1)), Has(), Has((Stick, 9)), Spear)); // Everything lies on the mat.
    }

    [Fact]
    public void Weapons_are_laid_down_by_the_player()
    {
        Things[] better = { new(Axe, 1), new(Rope, 2) };
        Assert.Empty(Offers(Has((Rope, 1)), Has((Axe, 1)), Has((Rope, 5)), better));
        var offer = Assert.Single(Offers(Has((Axe, 1)), Has(), Has((Rope, 5)), Spear, better));
        Assert.Equal(1, offer.Recipe);
    }

    [Fact]
    public void The_same_thing_twice_in_a_recipe_counts_together()
    {
        var offer = Assert.Single(Offers(Has((Stick, 1)), Has(), Has((Stick, 9)), new Things[] { new(Stick, 2), new(Stick, 2) }));
        Assert.Equal(new Things[] { new(Stick, 3) }, offer.FromStorage);
        Assert.Empty(Offers(Has((Stick, 1)), Has(), Has((Stick, 2)), new Things[] { new(Stick, 2), new(Stick, 2) }));
    }

    [Theory]
    [InlineData(6, 0, 2, 50, 2)] // Two fit on the shoulder.
    [InlineData(6, 0, 20, 4, 4)]
    [InlineData(6, 0, 20, 50, 6)]
    [InlineData(6, 1, 20, 50, 0)] // The bag first.
    [InlineData(500, 0, int.MaxValue, 500, StorageRules.MostOfOne)]
    [InlineData(6, 0, 0, 50, 0)]
    public void Blueprints_get_what_fits(int remaining, int bag, int room, int storage, int fetched) =>
        Assert.Equal(fetched, StorageRules.ForBuilding(remaining, bag, room, storage));

    [Theory]
    [InlineData(true, 0, 4, 9, 4)]
    [InlineData(true, 0, 4, 3, 3)]
    [InlineData(true, 0, 0, 9, 0)]
    [InlineData(false, 0, int.MaxValue, 50, StorageRules.NextPieces)]
    [InlineData(false, 0, 2, 50, 2)]
    [InlineData(false, 0, 9, 0, 0)]
    public void Free_building_gets_an_armful(bool inArms, int bag, int room, int storage, int fetched) =>
        Assert.Equal(fetched, StorageRules.ForFreeBuilding(inArms, bag, room, storage));

    [Theory]
    [InlineData(3, 0, 10, 8, 3)] // Only as many as there are free places.
    [InlineData(3, 1, 10, 8, 0)] // Raw food in the bag is laid on by hand.
    [InlineData(3, 0, 1, 8, 1)]
    [InlineData(0, 0, 10, 8, 0)]
    public void A_fire_gets_food_for_its_free_places(int places, int bag, int room, int storage, int fetched) =>
        Assert.Equal(fetched, StorageRules.ForGrill(places, bag, room, storage));

    [Fact]
    public void The_pot_only_offers_what_uses_everything_in_it()
    {
        Assert.True(StorageRules.UsesAll(Spear, new[] { Stick }));
        Assert.True(StorageRules.UsesAll(Spear, new[] { Stick, Tape }));
        Assert.False(StorageRules.UsesAll(Spear, new[] { Stick, Rope }));
    }

    [Fact]
    public void The_nearest_shelf_gives_first_and_all_or_nothing()
    {
        var stores = new[] { Has((Stick, 2)), Has((Tape, 1)), Has((Stick, 5)) };
        Assert.Equal(new[] { (0, new Things(Stick, 2)), (2, new Things(Stick, 1)), (1, new Things(Tape, 1)) }, StorageRules.Plan(Spear, stores));
        Assert.Null(StorageRules.Plan(new Things[] { new(Stick, 3), new(Tape, 2) }, stores));
        Assert.Null(StorageRules.Plan(Spear, Array.Empty<Func<int, int>>()));
    }

    [Fact]
    public void Messages_survive_the_way()
    {
        var (what, number, things) = StorageTalk.Read(StorageTalk.Take(7, Spear)).Value;
        Assert.Equal(("take", 7), (what, number));
        Assert.Equal(Spear, things);
        Assert.Equal(("cook", 7), (StorageTalk.Read(StorageTalk.Cook(7, Spear)).Value.What, StorageTalk.Read(StorageTalk.Cook(7, Spear)).Value.Number));
        Assert.Empty(StorageTalk.Read(StorageTalk.Given(7, Array.Empty<Things>())).Value.Things);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("take|7|")]
    [InlineData("cook|7|")]
    [InlineData("take|0|392:1")]
    [InlineData("take|7|392:-1")]
    [InlineData("take|7|392:0")]
    [InlineData("take|7|392:101")]
    [InlineData("take|7|392:1,392:1")]
    [InlineData("take|7|392")]
    [InlineData("take|7|1:1,2:1,3:1,4:1,5:1,6:1,7:1,8:1,9:1,10:1,11:1,12:1,13:1")]
    [InlineData("steal|7|392:1")]
    public void Nonsense_is_not_read(string text) => Assert.Null(StorageTalk.Read(text));

    [Fact]
    public void Nothing_comes_back_twice_or_more_than_was_given()
    {
        var lent = new Lent<string>();
        Assert.True(lent.Add("guest 1", 1, new List<(string, Things)> { ("near", new(Stick, 2)), ("far", new(Stick, 3)) }));
        Assert.False(lent.Add("guest 1", 1, new List<(string, Things)>()));
        Assert.Empty(lent.Close("guest 2", 1, Spear));
        var back = lent.Close("guest 1", 1, new Things[] { new(Stick, 99), new(Rope, 5) });
        Assert.Equal(new[] { ("near", new Things(Stick, 2)), ("far", new Things(Stick, 3)) }, back);
        Assert.Empty(lent.Close("guest 1", 1, new Things[] { new(Stick, 99) }));
        Assert.Equal(0, lent.Count);
    }

    [Fact]
    public void Whoever_leaves_too_early_gives_everything_back()
    {
        var lent = new Lent<string>();
        lent.Add("guest 1", 1, new List<(string, Things)> { ("shelf", new(Stick, 2)) });
        lent.Add("guest 2", 1, new List<(string, Things)> { ("shelf", new(Rope, 1)) });
        Assert.Equal(new[] { ("shelf", new Things(Stick, 2)) }, lent.TakeBack(w => w == "guest 2"));
        Assert.Empty(lent.TakeBack(w => w == "guest 2"));
        Assert.Equal(1, lent.Count);
    }
}
