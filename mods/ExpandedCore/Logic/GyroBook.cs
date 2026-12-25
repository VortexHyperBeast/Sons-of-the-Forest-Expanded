using System.Globalization;
using System.Numerics;

namespace ExpandedCore;

/// <summary>A material of the building site. The number is the item's in the game.</summary>
public sealed record GyroMaterial(int Item, string Name, int Count);

/// <summary>Who sits where. Net names the player's body, who is the guest who asked.</summary>
public sealed record GyroRider(string Net, string Who);

public sealed class Gyro
{
    public const int Pilot = 0, Passenger = 1;

    public int Id;
    public bool Built;

    /// <summary>In the air, or rolling. Then its place comes many times a second by <see cref="GyroPacket"/>.</summary>
    public bool Moving;
    public Vector3 Position;
    public float Yaw, Nose, Bank;
    public float Health = GyroFlight.FullHealth;
    public int[] Have = new int[GyroBook.Materials.Count];
    public readonly GyroRider[] Seats = new GyroRider[2];

    public bool Empty => Seats[Pilot] == null && Seats[Passenger] == null;
    public bool Complete => !Have.Where((have, i) => have < GyroBook.Materials[i].Count).Any();

    public int Missing(int material) => Math.Max(0, GyroBook.Materials[material].Count - Have[material]);

    /// <summary>0 to 1, for how much of it stands already.</summary>
    public float Progress => (float)Have.Sum() / GyroBook.Materials.Sum(m => m.Count);

    public int SeatOf(string net) => Array.FindIndex(Seats, s => s != null && s.Net == net);

    public string Write(bool withRiders) => string.Join(';',
        Built ? "built" : "site", GyroBook.Number(Position.X), GyroBook.Number(Position.Y), GyroBook.Number(Position.Z), GyroBook.Number(Yaw), GyroBook.Number(Health),
        string.Join(',', Have), withRiders && Moving ? "moves" : "rests", withRiders ? Seats[0]?.Net ?? "" : "", withRiders ? Seats[1]?.Net ?? "" : "", GyroBook.Number(Nose), GyroBook.Number(Bank));

    /// <returns>Null if it is not one.</returns>
    public static Gyro Read(int id, string text)
    {
        var parts = (text ?? "").Split(';');
        if (parts.Length != 12 || parts[0] is not ("built" or "site"))
            return null;
        if (!GyroBook.TryPlace(parts, 1, out var position, out var yaw) || !GyroBook.TryNumber(parts[5], 0f, GyroFlight.FullHealth, out var health))
            return null;
        if (!GyroBook.TryNumber(parts[10], -90f, 90f, out var nose) || !GyroBook.TryNumber(parts[11], -90f, 90f, out var bank))
            return null;
        var have = parts[6].Split(',');
        if (have.Length != GyroBook.Materials.Count)
            return null;
        var gyro = new Gyro { Id = id, Built = parts[0] == "built", Position = position, Yaw = yaw, Nose = nose, Bank = bank, Health = health, Moving = parts[7] == "moves" };
        for (var i = 0; i < have.Length; i++)
        {
            if (!int.TryParse(have[i], NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count > GyroBook.Materials[i].Count)
                return null;
            gyro.Have[i] = count;
        }

        for (var seat = 0; seat < 2; seat++)
        {
            if (parts[8 + seat] != "")
                gyro.Seats[seat] = new GyroRider(parts[8 + seat], "");
        }

        return gyro;
    }
}

/// <summary>
/// All gyrocopters of the world, and the blueprint. Lives on the host. Players change it only by asking with a line of text,
/// and everything in that line is checked.
/// </summary>
public sealed class GyroBook
{
    public const int Most = 4;
    public const int TapeItem = 419;
    public const float HealthPerTape = 25f;

    /// <summary>In the order in which they are used.</summary>
    public static readonly IReadOnlyList<GyroMaterial> Materials = new GyroMaterial[]
    {
        new(392, "Stick", 20),
        new(403, "Rope", 5),
        new(TapeItem, "Duct Tape", 5),
        new(418, "Wire", 5),
        new(416, "Circuit Board", 2),
        new(553, "Tech Mesh", 4),
        new(504, "Tarp", 2),
    };

    private const float Farthest = 2600f;
    private const string BlueprintLine = "blueprint";
    private readonly SortedDictionary<int, Gyro> _gyros = new();

    public IReadOnlyDictionary<int, Gyro> Gyros => _gyros;
    public bool BlueprintFound { get; private set; }

    /// <summary>Where the blueprint lies, null until somebody was near its place.</summary>
    public (Vector3 Position, float Yaw)? Spot { get; private set; }

    /// <summary>A gyrocopter was changed, or is gone (null).</summary>
    public event Action<int, Gyro> Changed;

    public event Action BlueprintChanged;

    /// <summary>These materials go to that player: the site was taken down, or somebody else was faster.</summary>
    public event Action<string, IReadOnlyList<(int Item, int Count)>> Returned;

    // ---- what players ask ----

    public static string AskSpot(Vector3 at, float yaw) => Line("spot", at.X, at.Y, at.Z, yaw);
    public static string AskFound() => "found";
    public static string AskPlace(Vector3 at, float yaw) => Line("place", at.X, at.Y, at.Z, yaw);
    public static string AskAdd(int id, int material, string net) => $"add|{id}|{material}|{net}";
    public static string AskRepair(int id, string net) => $"repair|{id}|{net}";
    public static string AskSit(int id, int seat, string net) => $"sit|{id}|{seat}|{net}";
    public static string AskLeave(int id) => $"leave|{id}";
    public static string AskRemove(int id, string net) => $"remove|{id}|{net}";

    /// <returns>Null when it was done, otherwise why not.</returns>
    public string Do(string who, string request)
    {
        var words = (request ?? "").Split('|');
        switch (words[0])
        {
            case "spot" when words.Length == 5:
                if (Spot != null)
                    return null; // Two players saw it at the same time.
                if (!TryPlace(words, 1, out var spot, out var spotYaw))
                    return "no place";
                Spot = (spot, spotYaw);
                BlueprintChanged?.Invoke();
                return null;
            case "found" when words.Length == 1:
                if (BlueprintFound)
                    return null;
                if (Spot == null)
                    return "nobody has seen the blueprint yet";
                BlueprintFound = true;
                BlueprintChanged?.Invoke();
                return null;
            case "place" when words.Length == 5:
                if (!BlueprintFound)
                    return "the blueprint was not found yet";
                if (_gyros.Count >= Most)
                    return $"there are {Most} already";
                if (!TryPlace(words, 1, out var at, out var yaw))
                    return "no place";
                var id = _gyros.Count == 0 ? 1 : _gyros.Keys.Max() + 1;
                _gyros[id] = new Gyro { Id = id, Position = at, Yaw = yaw };
                Tell(id);
                return null;
        }

        if (words.Length < 2 || !int.TryParse(words[1], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return "not understood";
        if (!_gyros.TryGetValue(number, out var gyro))
        {
            // Somebody took it down while the material was on its way.
            if (words[0] == "add" && words.Length == 4 && TryMaterial(words[2], out var late))
                GiveBack(words[3], Materials[late].Item, 1);
            if (words[0] == "repair" && words.Length == 3)
                GiveBack(words[2], TapeItem, 1);
            return "it is gone";
        }

        return words[0] switch
        {
            "add" when words.Length == 4 && TryMaterial(words[2], out var material) => Add(gyro, material, words[3]),
            "repair" when words.Length == 3 => Repair(gyro, words[2]),
            "sit" when words.Length == 4 && words[2] is "0" or "1" => Sit(gyro, words[2] == "0" ? Gyro.Pilot : Gyro.Passenger, new GyroRider(words[3], who)),
            "leave" when words.Length == 2 => Leave(gyro, who),
            "remove" when words.Length == 3 => Remove(gyro, words[2]),
            _ => "not understood",
        };
    }

    private string Add(Gyro gyro, int material, string net)
    {
        if (gyro.Built || gyro.Missing(material) == 0)
        {
            GiveBack(net, Materials[material].Item, 1);
            return "enough of that is there";
        }

        gyro.Have[material]++;
        gyro.Built = gyro.Complete;
        Tell(gyro.Id);
        return null;
    }

    private string Repair(Gyro gyro, string net)
    {
        if (!gyro.Built || gyro.Health >= GyroFlight.FullHealth || gyro.Moving)
        {
            GiveBack(net, TapeItem, 1);
            return "nothing to repair";
        }

        gyro.Health = Math.Min(GyroFlight.FullHealth, gyro.Health + HealthPerTape);
        Tell(gyro.Id);
        return null;
    }

    private string Sit(Gyro gyro, int seat, GyroRider rider)
    {
        if (!IsNet(rider.Net))
            return "who?";
        if (!gyro.Built)
            return "it is not finished";
        if (gyro.Seats[seat] != null)
            return "somebody sits there";
        if (_gyros.Values.Any(g => g.SeatOf(rider.Net) >= 0))
            return "sits already";
        if (gyro.Moving && gyro.Seats[Gyro.Pilot] == null)
            return "it is still moving";
        gyro.Seats[seat] = rider;
        Tell(gyro.Id);
        return null;
    }

    private string Leave(Gyro gyro, string who)
    {
        var seat = Array.FindIndex(gyro.Seats, s => s != null && s.Who == who);
        if (seat < 0)
            return "does not sit there";
        gyro.Seats[seat] = null;
        Tell(gyro.Id);
        return null;
    }

    private string Remove(Gyro gyro, string net)
    {
        if (!gyro.Empty || gyro.Moving)
            return "somebody uses it";
        _gyros.Remove(gyro.Id);
        var back = gyro.Have.Select((count, i) => (Materials[i].Item, count)).Where(b => b.count > 0).ToList();
        if (IsNet(net) && back.Count > 0)
            Returned?.Invoke(net, back);
        Changed?.Invoke(gyro.Id, null);
        return null;
    }

    private void GiveBack(string net, int item, int count)
    {
        if (IsNet(net))
            Returned?.Invoke(net, new[] { (item, count) });
    }

    // ---- what the host itself does ----

    /// <summary>From the pilot's messages or the host's own flight. Everybody is told only when it starts or comes to rest.</summary>
    public void Moved(Gyro gyro, GyroPose pose, float health, bool moving)
    {
        (gyro.Position, gyro.Yaw, gyro.Nose, gyro.Bank) = (pose.Position, pose.Yaw, pose.Nose, pose.Bank);
        gyro.Health = Math.Clamp(health, 0f, GyroFlight.FullHealth);
        if (gyro.Moving == moving)
            return;
        gyro.Moving = moving;
        Tell(gyro.Id);
    }

    /// <summary>Somebody left the game or died.</summary>
    public void FreeSeats(Func<GyroRider, bool> isGone)
    {
        foreach (var gyro in _gyros.Values)
        {
            for (var seat = 0; seat < 2; seat++)
            {
                if (gyro.Seats[seat] == null || !isGone(gyro.Seats[seat]))
                    continue;
                gyro.Seats[seat] = null;
                Tell(gyro.Id);
            }
        }
    }

    private void Tell(int id) => Changed?.Invoke(id, _gyros[id]);

    // ---- blueprint and world as text ----

    public string WriteBlueprint() => Spot is { } spot ? string.Join(';', BlueprintFound ? "found" : "lies", Number(spot.Position.X), Number(spot.Position.Y), Number(spot.Position.Z), Number(spot.Yaw)) : "";

    public static bool TryReadBlueprint(string text, out bool found, out Vector3 at, out float yaw)
    {
        var parts = (text ?? "").Split(';');
        found = parts[0] == "found";
        (at, yaw) = (default, 0f);
        return parts.Length == 5 && (found || parts[0] == "lies") && TryPlace(parts, 1, out at, out yaw);
    }

    public string Save()
    {
        var lines = _gyros.Values.Select(g => g.Write(withRiders: false)).ToList();
        if (Spot != null)
            lines.Insert(0, $"{BlueprintLine};{WriteBlueprint()}");
        return string.Join('\n', lines);
    }

    /// <returns>How many lines could not be read.</returns>
    public int Load(string text)
    {
        Clear();
        var bad = 0;
        foreach (var line in (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith(BlueprintLine + ";"))
            {
                if (TryReadBlueprint(line[(BlueprintLine.Length + 1)..], out var found, out var at, out var yaw))
                    (BlueprintFound, Spot) = (found, (at, yaw));
                else
                    bad++;
                continue;
            }

            var gyro = _gyros.Count < Most ? Gyro.Read(_gyros.Count + 1, line) : null;
            if (gyro == null)
                bad++;
            else
                _gyros[gyro.Id] = gyro;
        }

        BlueprintChanged?.Invoke();
        foreach (var id in _gyros.Keys.ToList())
            Tell(id);
        return bad;
    }

    public void Clear()
    {
        var ids = _gyros.Keys.ToList();
        _gyros.Clear();
        (BlueprintFound, Spot) = (false, null);
        foreach (var id in ids)
            Changed?.Invoke(id, null);
    }

    // ---- text ----

    internal static string Number(float value) => MathF.Round(value, 2).ToString(CultureInfo.InvariantCulture);
    private static string Line(string what, params float[] numbers) => $"{what}|{string.Join('|', numbers.Select(Number))}";
    private static bool IsNet(string net) => net.Length is > 0 and <= 20 && net.All(char.IsAsciiHexDigit);

    private static bool TryMaterial(string text, out int material) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out material) && material < Materials.Count;

    internal static bool TryNumber(string text, float least, float most, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= least && value <= most;

    internal static bool TryPlace(string[] parts, int from, out Vector3 position, out float yaw)
    {
        yaw = 0f;
        var good = TryNumber(parts[from], -Farthest, Farthest, out var x) & TryNumber(parts[from + 1], -Farthest, Farthest, out var y)
            & TryNumber(parts[from + 2], -Farthest, Farthest, out var z) && TryNumber(parts[from + 3], -360f, 360f, out yaw);
        position = new Vector3(x, y, z);
        return good;
    }
}
