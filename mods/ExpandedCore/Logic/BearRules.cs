using System.Globalization;

namespace ExpandedCore;

public enum BearMood
{
    Calm,
    /// <summary>Stands up and roars: the last chance to walk away.</summary>
    Warns,
    Attacks,
    /// <summary>Has had enough and walks home.</summary>
    GoesHome,
}

/// <summary>What everybody sees of a bear, sent by the host.</summary>
public enum BearAct
{
    None,
    Roars,
    Swipes,
    Growls,
    /// <summary>Was hit.</summary>
    Flinches,
}

public readonly record struct BearSees(float Nearest, bool WasHurt, float FromHome, float MoodSeconds, float SinceContact, float Health);

/// <summary>How bears behave. Only numbers, no game types.</summary>
public static class BearRules
{
    public const int Most = 6;
    public const float FullHealth = 380f;
    public const float Scale = 0.72f; // Of the moose whose bones it uses.
    public const float FromVillages = 150f;
    public const float FromPlayers = 200f;
    public const float FromBears = 250f;
    public const float Range = 110f; // It lives within this around its home.
    public const float SwipeReach = 3.4f;
    public const float SwipeHits = 0.35f; // Seconds into the swipe.
    public const float SwipeEvery = 1.7f;
    public const float SwipeSeconds = 1.1f;
    public const float RoarSeconds = 3.2f;
    public const float SwipePlayer = 26f;
    public const float SwipeOther = 45f;
    public const float ChargeFrom = 6f;
    public const float ScaresWithin = 22f;
    public const float ReplacedAfterHours = 96f;
    public const float SwipeRises = 0.45f; // Of the way up when it roars.
    public const int HidesLeast = 4;
    public const int HidesMost = 6;
    private const float LosesAt = 48f;
    private const float Patience = 25f;

    /// <summary>0 = shy, 1 = angry at everything. The same bear always is the same.</summary>
    public static float Temper(int seed) => (uint)(seed * 2654435761L >> 7) % 1000 / 999f;

    public static float WarnsAt(float temper) => 14f + 12f * temper;

    public static BearMood Next(BearMood mood, float temper, BearSees sees)
    {
        // Shot at from far away it runs home.
        if (sees.WasHurt && mood != BearMood.Attacks)
            return sees.Nearest < LosesAt ? BearMood.Attacks : BearMood.GoesHome;
        switch (mood)
        {
            case BearMood.Calm:
                return sees.Nearest < 7f ? BearMood.Attacks : sees.Nearest < WarnsAt(temper) ? BearMood.Warns : BearMood.Calm;
            case BearMood.Warns:
                if (sees.Nearest < 7f)
                    return BearMood.Attacks;
                if (sees.MoodSeconds < RoarSeconds)
                    return BearMood.Warns;
                return sees.Nearest < WarnsAt(temper) * 0.9f ? BearMood.Attacks : sees.Nearest < WarnsAt(temper) + 6f && sees.MoodSeconds < 8f ? BearMood.Warns : BearMood.Calm;
            case BearMood.Attacks:
                return sees.Nearest > LosesAt || sees.FromHome > Range * 1.6f || sees.SinceContact > Patience ? BearMood.GoesHome : BearMood.Attacks;
            default:
                return sees.Nearest < 5f ? BearMood.Attacks : sees.MoodSeconds > 20f ? BearMood.Calm : BearMood.GoesHome;
        }
    }

    /// <summary>Does it go for a cannibal it meets?</summary>
    public static float Hunts(float temper) => 0.25f + 0.5f * temper;

    /// <summary>Do cannibals dare to fight a bear? Small ones only in a group.</summary>
    public static float Dare(bool big, int friends) => big ? 0.75f : friends >= 3 ? 0.45f : 0f;

    /// <summary>How far the front of the body is raised, 0 to 1.</summary>
    public static float Rises(BearAct act, float seconds) => act switch
    {
        BearAct.Roars => Smooth(seconds / 0.7f) * (1f - Smooth((seconds - RoarSeconds + 0.6f) / 0.6f)),
        BearAct.Swipes => SwipeRises * Smooth(seconds / 0.25f) * (1f - Smooth((seconds - 0.45f) / 0.45f)),
        _ => 0f,
    };

    /// <summary>The paw: 1 = far back, -1 = has hit.</summary>
    public static float Paw(float seconds) => seconds < 0.25f ? Smooth(seconds / 0.25f) : seconds < 0.4f ? 1f - 2f * Smooth((seconds - 0.25f) / 0.15f) : -1f + Smooth((seconds - 0.4f) / (SwipeSeconds - 0.4f));

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}

/// <summary>One bear of the world, with or without a body.</summary>
public sealed class BearRecord
{
    public int Id; // Of the character in the game, 0 while there is none.
    public float X, Z;
    public float Health = 1f; // Part of the full health.
    public float BackAt; // Hours. Dead until then.
    public float LookAgain; // No ground there right now. Not saved.

    public static string Save(IEnumerable<BearRecord> bears) => "1|" + string.Join(';', bears.Select(b => string.Create(CultureInfo.InvariantCulture, $"{b.Id},{b.X:0.#},{b.Z:0.#},{b.Health:0.###},{b.BackAt:0.##}")));

    /// <summary>What cannot be read is left out.</summary>
    public static List<BearRecord> Load(string text)
    {
        var bears = new List<BearRecord>();
        if (text == null || !text.StartsWith("1|"))
            return bears;
        foreach (var part in text[2..].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var n = part.Split(',');
            var bear = new BearRecord();
            if (n.Length == 5 && int.TryParse(n[0], out bear.Id) && Number(n[1], out bear.X) && Number(n[2], out bear.Z) && Number(n[3], out bear.Health) && Number(n[4], out bear.BackAt) && bears.Count < 50)
                bears.Add(bear);
        }

        return bears;
    }

    private static bool Number(string text, out float number) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number);
}

/// <summary>What the host tells everybody of a bear near them. The network number is the same on every PC.</summary>
public readonly record struct BearNews(string Net, BearAct Act, int Number, int Look)
{
    public static string Pack(IEnumerable<BearNews> bears) => string.Join(';', bears.Select(b => $"{b.Net},{(int)b.Act},{b.Number},{b.Look}"));

    public static List<BearNews> Unpack(string text)
    {
        var news = new List<BearNews>();
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var n = part.Split(',');
            if (n.Length == 4 && n[0] != "" && int.TryParse(n[1], out var act) && Enum.IsDefined((BearAct)act) && int.TryParse(n[2], out var number) && int.TryParse(n[3], out var look))
                news.Add(new BearNews(n[0], (BearAct)act, number, look));
        }

        return news;
    }
}

/// <summary>How one bear looks. The number of the look goes to everybody, so all players see the same bear.</summary>
/// <param name="File">The model: File.bin, File-colour.jpg and File-bumps.jpg, made by tools/bear/import_bear.py.</param>
/// <param name="Red">What the colours of the picture are multiplied with, as Green and Blue.</param>
/// <param name="Size">Beside the others.</param>
public readonly record struct BearLook(string Name, string File, float Red, float Green, float Blue, float Size)
{
    /// <summary>Metres of the game for one metre of a model: a big brown bear, 1.4 m high at the shoulders.</summary>
    public const float Scale = 0.85f;

    /// <summary>To add a bear, put its three files into the folder Bear and a line here.</summary>
    public static readonly BearLook[] All =
    {
        new("grizzly", "grizzly", 1f, 1f, 1f, 1f),
        new("dark brown bear", "grizzly", 0.62f, 0.5f, 0.42f, 1.08f),
        new("cinnamon bear", "grizzly", 0.85f, 0.65f, 0.5f, 0.9f),
        new("black bear", "grizzly", 0.3f, 0.29f, 0.3f, 0.84f),
    };

    /// <summary>A number from another version is no reason to show a moose.</summary>
    public static BearLook Of(int number) => All[(number % All.Length + All.Length) % All.Length];
}

/// <summary>The shape of a bear as tools/bear/import_bear.py writes it.</summary>
public sealed class BearShape
{
    public string[] Bones;
    public float[] Binds; // 3 rows of 4 numbers for each bone: from the standing bear to the bone.
    public float[] Stretch; // Across, up, along.
    public float[] Points, Normals, Uv;
    public byte[] BoneOf, Weights; // 4 for each point.
    public int[] Triangles;
    public int Count => Points.Length / 3;

    public static BinaryReader Unpack(Stream packed, string kind, int version)
    {
        using var zip = new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionMode.Decompress);
        var memory = new MemoryStream();
        zip.CopyTo(memory);
        memory.Position = 0;
        var reader = new BinaryReader(memory);
        return new string(reader.ReadChars(4)) == kind && reader.ReadUInt16() == version ? reader : throw new InvalidDataException("not a bear");
    }

    public static BearShape Read(Stream packed)
    {
        using var reader = Unpack(packed, "BEAR", 3);
        var bones = reader.ReadUInt16();
        var (points, triangles) = (reader.ReadInt32(), reader.ReadInt32());
        var shape = new BearShape { Bones = new string[bones], Binds = new float[bones * 12], Stretch = Floats(reader, 3) };
        for (var i = 0; i < bones; i++)
        {
            shape.Bones[i] = new string(reader.ReadChars(reader.ReadByte()));
            Floats(reader, 12).CopyTo(shape.Binds, i * 12);
        }

        shape.Points = Floats(reader, points * 3);
        shape.Normals = reader.ReadBytes(points * 3).Select(b => (sbyte)b / 127f).ToArray();
        shape.Uv = new float[points * 2];
        for (var i = 0; i < shape.Uv.Length; i++)
            shape.Uv[i] = reader.ReadUInt16() / 65535f;
        shape.BoneOf = reader.ReadBytes(points * 4);
        shape.Weights = reader.ReadBytes(points * 4);
        shape.Triangles = new int[triangles];
        for (var i = 0; i < triangles; i++)
            shape.Triangles[i] = reader.ReadInt32();
        return shape;
    }

    private static float[] Floats(BinaryReader reader, int count)
    {
        var all = new float[count];
        for (var i = 0; i < count; i++)
            all[i] = reader.ReadSingle();
        return all;
    }
}
