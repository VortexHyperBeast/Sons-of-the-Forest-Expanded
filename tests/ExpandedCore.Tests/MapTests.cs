using Xunit;

namespace ExpandedCore.Tests;

public class MapTests
{
    private static readonly Mark House = Mark.Symbol(120, -340, Symbols.Find("house"), 3, "Our; base | 1");
    private static readonly Mark River = Mark.Line(new[] { (0, 0), (100, 0), (100, 100) }, 6);

    [Fact]
    public void Marks_come_back_as_they_were()
    {
        foreach (var mark in new[] { House, River, Mark.Words(-5, 7, 0, "Höhle 洞 🙂") })
            Assert.Equal(mark, Mark.Read(mark.ToString()));
        Assert.Equal(new[] { (0, 0), (100, 0), (100, 100) }, River.Path());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0;1;2;3")]
    [InlineData("0;9999;0;0;0;;")]
    [InlineData("0;-2147483648;0;0;0;;")]
    [InlineData("0;0;0;99;0;;")]
    [InlineData("0;0;0;0;99;;")]
    [InlineData("0;0;0;0;0;1,1;")]
    [InlineData("1;0;0;0;0;;")]
    [InlineData("2;0;0;0;0;;")]
    [InlineData("2;0;0;0;0;1,x;")]
    [InlineData("2;0;0;0;0;2147483647,0;")]
    [InlineData("2;2000;0;0;0;600,0;")]
    [InlineData("7;0;0;0;0;;")]
    public void Nonsense_is_no_mark(string text) => Assert.Null(Mark.Read(text));

    [Fact]
    public void Texts_are_short_and_on_one_line()
    {
        Assert.Equal("ab", Mark.Clean(" a\n\u202eb\0 "));
        Assert.True(Mark.Clean(new string('x', 500)).Length == Mark.LongestText);
        Assert.False(char.IsHighSurrogate(Mark.Clean(new string('x', Mark.LongestText - 1) + "🙂")[^1]));
    }

    [Fact]
    public void The_longest_mark_fits_one_packet()
    {
        var line = Mark.Line(Enumerable.Range(0, Mark.MostPoints).Select(i => i % 2 == 0 ? (-Mark.Edge, -Mark.Edge) : (Mark.Edge, Mark.Edge)).ToList(), 1);
        Assert.NotNull(Mark.Read(line.ToString()));
        Assert.True(SharedState.Pack("marks", MarkBook.AskSet(100000, line)).Length < Link.MaxPiece);
    }

    [Fact]
    public void The_host_keeps_the_book_and_a_guest_has_the_same()
    {
        var (host, guest) = (new SharedState(), new SharedState());
        host.Published += (name, value) => guest.Apply(name, value);
        host.Dropped += name => guest.Drop(name);
        var book = new MarkBook();
        book.Changed += (id, mark) =>
        {
            if (mark == null)
                host.Remove($"mark:{id}");
            else
                host.Set($"mark:{id}", mark.ToString());
        };
        Assert.Null(book.Do(MarkBook.AskAdd(House)));
        Assert.Null(book.Do(MarkBook.AskAdd(River)));
        Assert.Null(book.Do(MarkBook.AskSet(1, House with { Color = 5 })));
        Assert.Null(book.Do(MarkBook.AskRemove(2)));
        Assert.Equal(new[] { (House with { Color = 5 }).ToString() }, guest.Values.Values);
        Assert.NotNull(book.Do(MarkBook.AskRemove(2)));
        Assert.NotNull(book.Do(MarkBook.AskSet(1, River)));
        Assert.NotNull(book.Do("clear"));
        Assert.NotNull(book.Do(null));
        Assert.Single(host.Values);
    }

    [Fact]
    public void Nobody_can_flood_the_map()
    {
        var book = new MarkBook();
        var lines = 0;
        for (var i = 0; i < 100; i++)
            lines += book.Do(MarkBook.AskAdd(River)) == null ? 1 : 0;
        Assert.Equal(MarkBook.MostLines, lines);
        for (var i = 0; i < 500; i++)
            book.Do(MarkBook.AskAdd(House));
        Assert.Equal(MarkBook.MostMarks, book.Marks.Count);

        var limit = new RateLimit(10f, 2f);
        Assert.Equal(10, Enumerable.Range(0, 50).Count(_ => limit.Allows(100f)));
        Assert.Equal(2, Enumerable.Range(0, 50).Count(_ => limit.Allows(101f)));
    }

    [Fact]
    public void The_book_comes_back_from_the_save()
    {
        var book = new MarkBook();
        book.Do(MarkBook.AskAdd(House));
        book.Do(MarkBook.AskAdd(River));
        var again = new MarkBook();
        Assert.Equal(0, again.Load(book.Save()));
        Assert.Equal(book.Marks.Values, again.Marks.Values);
        Assert.Equal(1, again.Load(book.Save() + "\nbroken"));
        Assert.Equal(2, again.Marks.Count);
        Assert.Equal(0, again.Load(null));
        Assert.Empty(again.Marks);
    }

    [Fact]
    public void Undo_takes_back_only_what_is_still_ours()
    {
        var book = new MarkBook();
        var undo = new MarkUndo();
        var known = new HashSet<int>();
        book.Changed += (id, mark) =>
        {
            if (mark != null && known.Add(id))
                undo.Seen(id, mark);
        };
        undo.Added(House);
        book.Do(MarkBook.AskAdd(House));
        var red = House with { Color = 1 };
        book.Do(MarkBook.AskSet(1, red));
        undo.Did(1, House, red);
        book.Do(MarkBook.AskRemove(1));
        undo.Did(1, red, null);

        Assert.Null(book.Do(undo.Back(book.Marks)));
        Assert.Equal(red, book.Marks.Values.Single());
        // It came back under another number, so the older steps are over.
        Assert.Null(undo.Back(book.Marks));

        undo.Added(River);
        book.Do(MarkBook.AskAdd(River));
        var id = book.Marks.Keys.Max();
        Assert.Equal(MarkBook.AskRemove(id), undo.Back(book.Marks));
    }

    [Fact]
    public void The_place_under_the_cursor_stays_when_zooming()
    {
        var view = new MapView(1180f, 920f, 4000f, 4000f);
        view.Look(500f, -300f, 4f);
        var before = view.ToWorld(200f, 100f);
        view.ZoomAt(200f, 100f, 1.5f);
        var after = view.ToWorld(200f, 100f);
        Assert.Equal(before.X, after.X, 1);
        Assert.Equal(before.Z, after.Z, 1);
        var (x, y) = view.ToScreen(before.X, before.Z);
        Assert.Equal(200f, x, 1);
        Assert.Equal(100f, y, 1);
        view.ZoomAt(0f, 0f, 1000f);
        Assert.Equal(MapView.MostZoom, view.Zoom);
        view.ZoomAt(0f, 0f, 0.0001f);
        Assert.Equal((0f, 0f, 1f), (view.X, view.Z, view.Zoom));
    }

    [Fact]
    public void Strokes_get_short_but_keep_their_corners()
    {
        var angle = Enumerable.Range(0, 200).Select(i => i < 100 ? (i * 1f, 0f) : (99f, i - 100f)).ToList();
        Assert.Equal(new[] { (0, 0), (99, 0), (99, 99) }, Strokes.Simplify(angle, 1f, 40));
        var random = new Random(3);
        var wild = Enumerable.Range(0, 2000).Select(_ => ((float)random.Next(1000), (float)random.Next(1000))).ToList();
        Assert.InRange(Strokes.Simplify(wild, 0.5f, 40).Count, 2, 40);
        Assert.Single(Strokes.Simplify(new[] { (5f, 5f), (5.1f, 5f) }, 1f, 40));
        Assert.Empty(Strokes.Simplify(Array.Empty<(float, float)>(), 1f, 40));
    }

    [Fact]
    public void The_cursor_finds_what_it_points_at()
    {
        var marks = new Dictionary<int, Mark> { [1] = River, [2] = Mark.Symbol(100, 50, Symbols.Find("dot"), 1), [3] = Mark.Words(500, 500, 1, "a long text") };
        Assert.Equal(1, MarkFinder.At(marks, 50f, 5f, 1f));
        Assert.Equal(2, MarkFinder.At(marks, 100f, 48f, 1f)); // Lies on the line, and is above it.
        Assert.Equal(3, MarkFinder.At(marks, 560f, 505f, 1f));
        Assert.Equal(0, MarkFinder.At(marks, 560f, 540f, 1f));
        Assert.Equal(0, MarkFinder.At(marks, 50f, 40f, 1f));
        Assert.Equal(50f, MarkFinder.Distance(River, 50f, 50f), 1);
    }

    [Fact]
    public void Every_symbol_is_drawn_and_has_its_own_name()
    {
        Assert.Equal(Symbols.Names.Count, Symbols.Names.Distinct().Count());
        Assert.True(Symbols.Names.Count <= Symbols.Columns * Symbols.Rows);
        var picture = Symbols.Picture();
        for (var number = 0; number < Symbols.Names.Count; number++)
        {
            var (left, bottom) = Symbols.Corner(number);
            var seen = 0;
            for (var i = 0; i < Symbols.Cell * Symbols.Cell; i++)
                seen += picture[((bottom + i / Symbols.Cell) * Symbols.Cell * Symbols.Columns + left + i % Symbols.Cell) * 4 + 3] > 128 ? 1 : 0;
            Assert.True(seen > 300, $"{Symbols.Names[number]} has only {seen} pixels");
        }
    }
}
