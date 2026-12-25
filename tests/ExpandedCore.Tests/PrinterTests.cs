using ExpandedCore;
using Xunit;

public sealed class PrinterTests
{
    [Fact]
    public void A_world_remembers_everything_about_printers()
    {
        var book = new PrinterBook();
        book.Devices.Add(new HomeDevice { Place = new Spot(1.25f, -2.5f, 1000.125f), Yaw = 90f, Resin = 423.5f, Job = 8390751, Seconds = 12.5f, Done = true });
        book.Devices.Add(new HomeDevice { IsLaptop = true, Place = new Spot(3f, 4f, 5f) });
        book.Items.Add(new LooseItem(8390, new Spot(7f, 8f, 9f)));
        book.Plans.Add(new HalfBuilt(true, new Spot(-1f, 0f, 1f), 45f, 3));
        var again = PrinterBook.Read(book.Write());
        Assert.Equal(book.Write(), again.Write());
        var printer = again.Devices[0];
        Assert.Equal((false, new Spot(1.25f, -2.5f, 1000.125f), 90f, 423.5f, 8390751, 12.5f, true),
            (printer.IsLaptop, printer.Place, printer.Yaw, printer.Resin, printer.Job, printer.Seconds, printer.Done));
        Assert.True(again.Devices[1].IsLaptop);
        Assert.Equal(book.Items, again.Items);
        Assert.Equal(book.Plans, again.Plans);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("99\ndevice 0 1 2 3 0 0 0 0 0")]
    public void Unknown_text_is_an_empty_book(string text) => Assert.Empty(PrinterBook.Read(text).Devices);

    [Fact]
    public void A_damaged_line_does_not_take_the_others_along()
    {
        var book = PrinterBook.Read("1\ndevice 0 1 2\ndevice 0 NaN 2 3 0 0 0 0 0\nitem x\nwhat 1\ndevice 0 1 2 3 0 -5 0 -1 0\nitem 8391 1 2 3");
        Assert.Equal(0f, Assert.Single(book.Devices).Resin);
        Assert.Equal(0f, book.Devices[0].Seconds);
        Assert.Equal(8391, Assert.Single(book.Items).Item);
    }

    [Fact]
    public void Guests_learn_which_printers_are_broken()
    {
        var broken = new[] { new Broken(new Spot(1f, 2f, 3f), true, false), new Broken(new Spot(-4.5f, 5f, 6f), true, true) };
        Assert.Equal(broken, PrinterBook.ReadBroken(PrinterBook.WriteBroken(broken)));
        Assert.Empty(PrinterBook.ReadBroken(""));
        Assert.Empty(PrinterBook.ReadBroken(null));
    }

    [Fact]
    public void Requests_come_through()
    {
        var one = PrinterBook.ReadRequest(PrinterBook.WriteRequest("break", new Spot(1.5f, 2f, 3f)));
        Assert.Equal("break", one?.What);
        Assert.Equal(new[] { new Spot(1.5f, 2f, 3f) }, one?.Places);
        Assert.Equal(2, PrinterBook.ReadRequest(PrinterBook.WriteRequest("next", new Spot(1f, 2f, 3f), new Spot(4f, 5f, 6f)))?.Places.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("break")]
    [InlineData("break 1 2")]
    [InlineData("break 1 2 x")]
    [InlineData("break 1 2 NaN")]
    [InlineData("break 1 2 1e30")]
    [InlineData("break 1 2 3 4 5 6 7 8 9")]
    public void Nonsense_from_a_guest_is_no_request(string text) => Assert.Null(PrinterBook.ReadRequest(text));

    /// <summary>Wires as pairs; what begins with a capital letter is a device.</summary>
    private static List<string> Reached(string from, params string[] wires) => PrinterLinks.Reached(from,
        at => wires.Select(w => w.Split('-')).Where(w => w.Contains(at)).Select(w => w[0] == at ? w[1] : w[0]), w => char.IsUpper(w[0]));

    [Fact]
    public void Wires_are_followed_up_to_the_next_device()
    {
        Assert.Equal(new[] { "P1", "P2" }, Reached("L", "L-a", "a-b", "b-P1", "a-P2").OrderBy(p => p));
        Assert.Equal(new[] { "Lamp" }, Reached("L", "L-Lamp", "Lamp-P1"));
        Assert.Equal(new[] { "P1" }, Reached("L", "L-a", "a-b", "b-L", "b-P1"));
        Assert.Empty(Reached("L"));
    }

    [Fact]
    public void Two_laptops_on_the_same_wires_disturb_each_other()
    {
        var shares = PrinterLinks.Share(new Dictionary<string, List<string>> { ["L1"] = new() { "P1" }, ["L2"] = new() { "P1", "P2" }, ["L3"] = new() { "P3" }, ["L4"] = new() { "L5" }, ["L5"] = new() });
        Assert.Null(shares["L1"]);
        Assert.Null(shares["L2"]);
        Assert.Equal(new[] { "P3" }, shares["L3"]);
        Assert.Null(shares["L4"]);
        Assert.Null(shares["L5"]);
    }

    [Theory]
    [InlineData("A", "", true, "A")] // Stays.
    [InlineData("A", "A", true, "B")] // Turns to a free one.
    [InlineData("A", "A", false, "A")] // Not while somebody looks at it.
    [InlineData("A", "AB", true, "A")]
    [InlineData("C", "A", false, "B")] // The old one is not wired any more.
    [InlineData(null, "AB", true, "A")]
    public void A_laptop_picks_a_printer(string current, string busy, bool mayTurn, string expected) =>
        Assert.Equal(expected, PrinterLinks.Pick(new[] { "A", "B" }, current, busy.Contains, mayTurn));

    [Fact]
    public void Without_printers_there_is_none() => Assert.Null(PrinterLinks.Pick(Array.Empty<string>(), "A", _ => false, true));
}
