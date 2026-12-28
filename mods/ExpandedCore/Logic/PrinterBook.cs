using System.Globalization;

namespace ExpandedCore;

public readonly record struct Spot(float X, float Y, float Z)
{
    public bool Near(Spot other, float distance) =>
        MathF.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y) + (Z - other.Z) * (Z - other.Z)) < distance;
}

/// <summary>A rebuilt printer or its laptop. Only a printer has resin and a print job.</summary>
public sealed class HomeDevice
{
    public bool IsLaptop;
    public Spot Place;
    public float Yaw;
    public float Resin;
    public int Job; // The game's number of what is printed, 0 for nothing.
    public float Seconds; // How long it has been printing.
    public bool Done; // Finished, but still on the plate.
}

public readonly record struct LooseItem(int Item, Spot Place);

public readonly record struct HalfBuilt(bool IsLaptop, Spot Place, float Yaw, int Added);

/// <summary>A bunker's printer that is not complete at the moment. Everybody finds it by its place, because the guests' copies share one name.</summary>
public readonly record struct Broken(Spot Place, bool PrinterGone, bool LaptopGone);

/// <summary>What the world remembers of the printers the players rebuilt, and the texts host and guests send each other about printers.</summary>
public sealed class PrinterBook
{
    private const string Format = "1";
    private const float Furthest = 20000f;

    public List<HomeDevice> Devices { get; } = new();
    public List<LooseItem> Items { get; } = new();
    public List<HalfBuilt> Plans { get; } = new();

    public string Write()
    {
        var lines = new List<string> { Format };
        lines.AddRange(Devices.Select(d => Join("device", Bit(d.IsLaptop), Text(d.Place), d.Yaw, d.Resin, d.Job, d.Seconds, Bit(d.Done))));
        lines.AddRange(Items.Select(i => Join("item", i.Item, Text(i.Place))));
        lines.AddRange(Plans.Select(p => Join("plan", Bit(p.IsLaptop), Text(p.Place), p.Yaw, p.Added)));
        return string.Join('\n', lines);
    }

    /// <summary>A line that cannot be read is left out, the rest still counts.</summary>
    public static PrinterBook Read(string text)
    {
        var book = new PrinterBook();
        var lines = (text ?? "").Split('\n');
        if (lines[0] != Format)
            return book;
        foreach (var line in lines.Skip(1))
        {
            var words = line.Split(' ');
            if (!Numbers(words.Skip(1), out var n))
                continue;
            switch (words[0])
            {
                case "device" when n.Length == 9 && Place(n, 1) is { } place:
                    book.Devices.Add(new HomeDevice { IsLaptop = n[0] != 0, Place = place, Yaw = n[4], Resin = Math.Max(0f, n[5]), Job = (int)n[6], Seconds = Math.Max(0f, n[7]), Done = n[8] != 0 });
                    break;
                case "item" when n.Length == 4 && Place(n, 1) is { } place:
                    book.Items.Add(new LooseItem((int)n[0], place));
                    break;
                case "plan" when n.Length == 6 && Place(n, 1) is { } place:
                    book.Plans.Add(new HalfBuilt(n[0] != 0, place, n[4], Math.Max(0, (int)n[5])));
                    break;
            }
        }

        return book;
    }

    public static string WriteBroken(IEnumerable<Broken> stations) =>
        string.Join('\n', stations.Select(s => Join(Text(s.Place), Bit(s.PrinterGone), Bit(s.LaptopGone))));

    public static List<Broken> ReadBroken(string text)
    {
        var found = new List<Broken>();
        foreach (var line in (text ?? "").Split('\n'))
        {
            if (Numbers(line.Split(' '), out var n) && n.Length == 5 && Place(n, 0) is { } place)
                found.Add(new Broken(place, n[3] != 0, n[4] != 0));
        }

        return found;
    }

    /// <summary>What a guest asks the host for: a word and one or two places.</summary>
    public static string WriteRequest(string what, params Spot[] places) => Join(places.Select(p => (object)Text(p)).Prepend(what).ToArray());

    /// <summary>Null for anything that is not a request. It comes from another PC, so nothing in it is trusted.</summary>
    public static (string What, Spot[] Places)? ReadRequest(string text)
    {
        var words = (text ?? "").Split(' ');
        if (words.Length is not (4 or 7) || !Numbers(words.Skip(1), out var n))
            return null;
        var places = Enumerable.Range(0, n.Length / 3).Select(i => Place(n, i * 3)).ToList();
        return places.All(p => p != null) ? (words[0], places.Select(p => p.Value).ToArray()) : null;
    }

    private static Spot? Place(float[] n, int at) =>
        Math.Abs(n[at]) < Furthest && Math.Abs(n[at + 1]) < Furthest && Math.Abs(n[at + 2]) < Furthest ? new Spot(n[at], n[at + 1], n[at + 2]) : null;

    private static bool Numbers(IEnumerable<string> words, out float[] numbers)
    {
        var all = new List<float>();
        numbers = null;
        foreach (var word in words)
        {
            if (!float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !float.IsFinite(number))
                return false;
            all.Add(number);
        }

        numbers = all.ToArray();
        return true;
    }

    private static int Bit(bool value) => value ? 1 : 0;
    private static string Text(Spot place) => Join(place.X, place.Y, place.Z);
    private static string Join(params object[] parts) => string.Join(' ', parts.Select(p => Convert.ToString(p, CultureInfo.InvariantCulture)));
}
