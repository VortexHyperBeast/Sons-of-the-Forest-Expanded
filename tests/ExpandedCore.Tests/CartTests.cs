using Xunit;

namespace ExpandedCore.Tests;

public sealed class CartTests
{
    private const int Meat = 433, Stick = 392;
    private readonly CartBook _book = new();

    private Cart New(CartKind kind = CartKind.Cargo) => _book.Add(kind, "", (1f, 2f, 3f));
    private CartTalk.Answer Ask(string request, bool near = true) => CartTalk.Do(_book, request, (_, item) => item == 999 ? 0 : 20, (_, _) => near);

    [Fact]
    public void PutsOnlyWhatFitsAndGivesTheRestBack()
    {
        var cart = New();
        Assert.Null(Ask(CartTalk.Put(cart.Id, "392", 15)).Key);
        var answer = Ask(CartTalk.Put(cart.Id, "392", 15));
        Assert.Equal(("392", 10, true), (answer.Key, answer.Count, answer.Refund));
        Assert.Equal(20, cart.CountOf(Stick));
        Assert.Equal(answer, CartTalk.Answer.Read(answer.ToString()));
    }

    [Fact]
    public void SpecialOnesCountForTheSameLimitButStayApart()
    {
        var cart = New();
        Ask(CartTalk.Put(cart.Id, Cart.Key(Meat, "AQ=="), 1));
        Ask(CartTalk.Put(cart.Id, Cart.Key(Meat, "Ag/+"), 1));
        Assert.Equal(18, 30 - Ask(CartTalk.Put(cart.Id, Cart.Key(Meat), 30)).Count);
        Assert.Equal(3, cart.Things.Count);
        Assert.Equal(1, _book.Take(cart.Id, Cart.Key(Meat, "AQ=="), 5));
    }

    [Fact]
    public void TwoPlayersNeverGetTheSameThing()
    {
        var cart = New();
        Ask(CartTalk.Put(cart.Id, "392", 5));
        Assert.Equal(5, Ask(CartTalk.Take(cart.Id, "392", 9)).Count);
        Assert.Null(Ask(CartTalk.Take(cart.Id, "392", 9)).Key);
    }

    [Theory]
    [InlineData("")]
    [InlineData("put|1|392|-5")]
    [InlineData("put|1|0|5")]
    [InlineData("put|1|392:7,5|5")]
    [InlineData("put|1|0392|5")]
    [InlineData("put|1|392;1|5")]
    [InlineData("put|1|392~a|b|5")]
    [InlineData("put|1|392~a\n|5")]
    [InlineData("take|1|392|0")]
    [InlineData("take|77|392|1")]
    [InlineData("back|77|392|1")]
    [InlineData("hitch|1|1")]
    [InlineData("free|1|2")]
    public void NonsenseChangesNothing(string request)
    {
        New();
        var before = _book.Save();
        Assert.Null(Ask(request).Key);
        Assert.Equal(before, _book.Save());
    }

    [Fact]
    public void WhatMayNotGoInComesBack()
    {
        var cart = New();
        var answer = Ask(CartTalk.Put(cart.Id, "999", 2));
        Assert.Equal(("999", 2, true), (answer.Key, answer.Count, answer.Refund));
        Assert.Equal(3, Ask(CartTalk.Put(55, "392", 3)).Count);
    }

    [Fact]
    public void AWorldKeepsEverything()
    {
        var golf = New(CartKind.Golf);
        New(CartKind.Golf);
        var cargo = New();
        Ask(CartTalk.Put(cargo.Id, Cart.Key(Meat, "AQ=="), 1));
        Ask(CartTalk.Put(cargo.Id, "392", 7));
        Assert.Equal("Hitched.", Ask(CartTalk.Hitch(cargo.Id, golf.Id)).Text);
        var other = new CartBook();
        Assert.Equal(1, other.Load(_book.Save() + "\nbroken;line"));
        Assert.Equal(2, other.Carts.Count);
        Assert.Equal(golf.Id, other.Carts[cargo.Id].PulledBy);
        Assert.Equal((1f, 2f, 3f), other.Carts[cargo.Id].Place);
        Assert.Equal(cargo.Things, other.Carts[cargo.Id].Things);
        Assert.True(other.Add(CartKind.Cargo, "", default).Id > cargo.Id);
    }

    [Fact]
    public void GuestsGetTheSame()
    {
        var cart = _book.Add(CartKind.Cargo, "1f3", (5f, 5f, 5f));
        Ask(CartTalk.Put(cart.Id, "392", 7));
        var seen = Cart.FromHost(cart.Id, cart.ForGuests());
        Assert.Equal(("1f3", CartKind.Cargo, 7), (seen.Net, seen.Kind, seen.CountOf(Stick)));
        Assert.Equal((0f, 0f, 0f), seen.Place);
        Assert.Null(Cart.FromHost(1, "7;;;"));
        Assert.Null(Cart.FromHost(1, null));
    }

    [Fact]
    public void AWreckedCartLeavesAPileUntilItIsEmpty()
    {
        var golf = New(CartKind.Golf);
        var first = New();
        var second = New();
        _book.Hitch(first.Id, golf.Id);
        _book.Hitch(second.Id, first.Id);
        Ask(CartTalk.Put(first.Id, "392", 4));
        _book.Wrecked(first.Id);
        Assert.Equal((CartKind.Pile, 0, 0), (first.Kind, first.PulledBy, second.PulledBy));
        Assert.Equal(1, Ask(CartTalk.Put(first.Id, "392", 1)).Count);
        Ask(CartTalk.Take(first.Id, "392", 4));
        Assert.False(_book.Carts.ContainsKey(first.Id));
        _book.Wrecked(second.Id);
        Assert.False(_book.Carts.ContainsKey(second.Id));
    }

    [Fact]
    public void ThreeCartsInARowAndNoCircle()
    {
        var golf = New(CartKind.Golf);
        var carts = Enumerable.Range(0, 4).Select(_ => New()).ToList();
        Assert.Null(_book.Hitch(carts[2].Id, carts[1].Id));
        Assert.Null(_book.Hitch(carts[1].Id, carts[0].Id));
        Assert.NotNull(_book.Hitch(carts[0].Id, carts[2].Id));
        Assert.NotNull(_book.Hitch(carts[3].Id, carts[2].Id));
        Assert.NotNull(_book.Hitch(carts[3].Id, carts[0].Id));
        Assert.Null(_book.Hitch(carts[0].Id, golf.Id));
        Assert.NotNull(_book.Hitch(golf.Id, carts[3].Id));
        Assert.Equal("They are too far apart.", Ask(CartTalk.Hitch(carts[3].Id, golf.Id), false).Text);
        Assert.Equal("Unhitched.", Ask(CartTalk.Free(carts[1].Id)).Text);
        Assert.Equal(0, carts[1].PulledBy);
    }

    [Fact]
    public void ATrailerFollowsStraightAndRoundABend()
    {
        var pose = new Trailer.Pose(0.5f, -3f, 0f);
        for (var i = 0; i < 400; i++)
            pose = Trailer.Follow(pose, 0f, i * 0.05f, 2f, 0f);
        Assert.InRange(pose.X, -0.01f, 0.01f);
        Assert.InRange(pose.Yaw, -0.5f, 0.5f);
        // To the right.
        for (var i = 0; i < 400; i++)
            pose = Trailer.Follow(pose, i * 0.05f, 20f, 2f, 90f);
        Assert.InRange(pose.Yaw, 89f, 91f);
        Assert.InRange(pose.Z, 19.95f, 20.05f);
    }

    [Fact]
    public void ATrailerNeverFoldsUpOrJumps()
    {
        var pose = new Trailer.Pose(0.1f, -2f, 0f);
        for (var i = 0; i < 400; i++)
        {
            var (x, z) = (0f, -i * 0.05f);
            var next = Trailer.Follow(pose, x, z, 2f, 0f);
            Assert.InRange(MathF.Abs(Trailer.Turn(0f, next.Yaw)), 0f, Trailer.MostBend + 0.01f);
            Assert.InRange(MathF.Sqrt((x - next.X) * (x - next.X) + (z - next.Z) * (z - next.Z)), 1.99f, 2.01f);
            Assert.InRange(MathF.Abs(next.X - pose.X) + MathF.Abs(next.Z - pose.Z), 0f, 0.6f);
            pose = next;
        }

        Assert.Equal(5f, Trailer.Follow(new Trailer.Pose(0f, 0f, 5f), 0f, 0f, 2f, 5f).Yaw, 3);
    }

    [Fact]
    public void ACrateIsClosedAndStaysInItsSize()
    {
        var steps = CrateShape.Build(0.8f, 0.5f, 0.9f);
        Assert.Equal(CrateShape.Pieces, steps.Count);
        Assert.All(steps, s => Assert.NotEmpty(s));
        var corners = CrateShape.All(0.8f, 0.5f, 0.9f).Where(b => b.High == 0.5f).Select(b => (MathF.Sign(b.X), MathF.Sign(b.Z))).ToHashSet();
        Assert.Equal(4, corners.Count);
        Assert.All(steps.SelectMany(s => s), b =>
        {
            Assert.True(b.Wide > 0f && b.High > 0f && b.Long > 0f);
            Assert.InRange(MathF.Abs(b.X) + b.Wide / 2f, 0f, 0.42f);
            Assert.InRange(MathF.Abs(b.Z) + b.Long / 2f, 0f, 0.48f);
            Assert.InRange(b.Y + b.High / 2f, 0f, 0.54f);
        });
    }

    [Fact]
    public void LogsLieInRowsWithoutTouchingTheFloor()
    {
        var places = Enumerable.Range(0, 12).Select(i => CrateShape.LogAt(i, 5, 0.3f)).ToList();
        Assert.Equal(12, places.Distinct().Count());
        Assert.All(places, p => Assert.True(p.Y >= 0.149f));
        for (var i = 0; i < 12; i++)
        {
            for (var j = 0; j < i; j++)
                Assert.True(MathF.Sqrt(MathF.Pow(places[i].X - places[j].X, 2) + MathF.Pow(places[i].Y - places[j].Y, 2)) > 0.295f);
        }
    }

    [Fact]
    public void ACartThatIsMovedKeepsItsThings()
    {
        var book = new CartBook();
        var cart = book.Add(CartKind.Cargo, "a", (0f, 0f, 0f));
        book.Put(cart.Id, "392", 5, 40);
        book.Wrecked(cart.Id);
        Assert.Equal(CartKind.Pile, book.Carts[cart.Id].Kind);
        var moved = book.Moved(cart.Id, "b", (9f, 0f, 0f));
        Assert.Equal((cart.Id, CartKind.Cargo, 5, "b"), (moved.Id, moved.Kind, moved.CountOf(392), moved.Net));
        // An empty one left nothing behind: it is a new cart.
        Assert.Equal(CartKind.Cargo, book.Moved(77, "c", (0f, 0f, 0f)).Kind);
        Assert.Equal(2, book.Carts.Count);
    }

    [Fact]
    public void CraftingTakesPlainOnesFirstAndNeverWhatMayNotBeUsed()
    {
        var book = new CartBook();
        var cart = book.Add(CartKind.Golf, "", (0f, 0f, 0f));
        book.Put(cart.Id, "433", 2, 40);
        book.Put(cart.Id, "433~raw", 2, 40);
        book.Put(cart.Id, "433~rotten", 3, 40);
        book.Put(cart.Id, "43", 5, 40);
        bool Raw(string key) => !key.EndsWith("rotten");
        Assert.Equal(4, cart.CountOf(433, Raw));
        Assert.Equal(1, book.TakeAny(cart.Id, 433, 1, Raw));
        Assert.Equal((1, 2), (cart.Things["433"], cart.Things["433~raw"]));
        Assert.Equal(3, book.TakeAny(cart.Id, 433, 9, Raw));
        Assert.Equal((3, 3, 5), (cart.CountOf(433), cart.Things["433~rotten"], cart.CountOf(43)));
        Assert.Equal(0, book.TakeAny(77, 433, 1, Raw));
    }

    [Fact]
    public void NothingIsCraftedFromAPile()
    {
        var book = new CartBook();
        var cart = book.Add(CartKind.Cargo, "", (0f, 0f, 0f));
        book.Put(cart.Id, "392", 5, 40);
        book.Wrecked(cart.Id);
        Assert.Equal(0, book.TakeAny(cart.Id, 392, 1, _ => true));
        Assert.Equal(5, cart.CountOf(392));
    }
}
