using System.Numerics;
using System.Text;

namespace ExpandedCore;

/// <summary>What the rifle and both hands do at one moment, everything seen from the rifle itself (metres, z along the barrel, y up, x right).</summary>
public sealed class AkPose
{
    public const int Size = 146;
    public const int Bolt = 1, Trigger = 2, Safety = 3, Magazine = 4, Spare = 5;
    private const int Hands = 42, HandSize = 52;
    private const float SeatedWithin = 0.02f, HeldWithin = 0.075f, ParkedBehind = -0.1f;

    /// <summary>The middle of a magazine that sits in the rifle.</summary>
    private static readonly Vector3 MagazineMiddle = new(0f, -0.02f, 0.17f);

    public readonly float[] Values = new float[Size];

    /// <summary>0 = how far the rifle is from where it is held, 1 to 5 = a part from its place in the rifle.</summary>
    public Vector3 Place(int part) => Point(part * 7);
    public Quaternion Turn(int part) => Rotation(part * 7 + 3);

    /// <summary>Hand 0 is the left one. The knuckle of the middle finger.</summary>
    public Vector3 Knuckle(int hand) => Point(Hands + hand * HandSize);

    /// <summary>Forward from the wrist to that knuckle, up from the little finger to the index finger.</summary>
    public Quaternion Palm(int hand) => Rotation(Hands + hand * HandSize + 3);

    /// <summary>Which way a bone of a finger points, seen from the palm. Fingers: thumb, index, middle, ring, little.</summary>
    public Vector3 Finger(int hand, int finger, int bone)
    {
        var at = Hands + hand * HandSize + 7 + (finger * 3 + bone) * 3;
        return new Vector3(Values[at], Values[at + 1], Values[at + 2]);
    }

    /// <summary>The animations put a magazine that is not needed somewhere behind the rifle.</summary>
    public bool Shows(int magazine)
    {
        var middle = Vector3.Transform(MagazineMiddle, Turn(magazine)) + Place(magazine);
        if ((middle - MagazineMiddle).Length() < SeatedWithin)
            return magazine == Magazine || Place(Magazine).Length() > SeatedWithin; // Two in the same place would flicker.
        return magazine == Magazine ? middle.Z > ParkedBehind : (middle - Knuckle(0)).Length() < HeldWithin;
    }

    /// <summary>From this one towards another.</summary>
    public void Mix(AkPose to, float share)
    {
        if (share <= 0f)
            return;
        var sign = 1f;
        for (var i = 0; i < Size; i++)
        {
            // Once per rotation: its first numbers are already changed when the next ones come.
            if (StartOfTurn(i) is var start && (start < 0 || start == i))
                sign = Sign(Values, to.Values, i);
            Values[i] += (sign * to.Values[i] - Values[i]) * share;
        }
    }

    /// <summary>The same rotation can be written in two ways that must not be mixed.</summary>
    internal static float Sign(float[] a, float[] b, int i)
    {
        var start = StartOfTurn(i);
        return start < 0 || a[start] * b[start] + a[start + 1] * b[start + 1] + a[start + 2] * b[start + 2] + a[start + 3] * b[start + 3] >= 0f ? 1f : -1f;
    }

    private static int StartOfTurn(int i)
    {
        var (at, size) = i < Hands ? (i % 7, 7) : ((i - Hands) % HandSize, HandSize);
        return at is >= 3 and < 7 && size > 0 ? i - at + 3 : -1;
    }

    private Vector3 Point(int at) => new Vector3(Values[at], Values[at + 1], Values[at + 2]) * 2f;
    private Quaternion Rotation(int at) => Quaternion.Normalize(new Quaternion(Values[at], Values[at + 1], Values[at + 2], Values[at + 3]));
}

public sealed class AkClip
{
    public string Name;
    public float Length;
    public int Count;
    public short[] Frames;

    public void Sample(float time, AkPose into)
    {
        var at = Count < 2 ? 0f : Math.Clamp(time / Length, 0f, 1f) * (Count - 1);
        var first = Math.Min((int)at, Math.Max(0, Count - 2));
        Fill(first, into.Values);
        if (Count < 2)
            return;
        var next = Next;
        Fill(first + 1, next.Values);
        into.Mix(next, at - first);
    }

    private static readonly AkPose Next = new();

    private void Fill(int frame, float[] into)
    {
        for (var i = 0; i < AkPose.Size; i++)
            into[i] = Frames[frame * AkPose.Size + i] / 32767f;
    }
}

public sealed class AkMesh
{
    public float[] Points, Normals, Tangents, Uv;
    public int[] Triangles;
    public int Count => Points.Length / 3;
}

/// <summary>Reads <c>ak.bin</c>, which <c>tools/ak/make.py</c> writes.</summary>
public sealed class AkShape
{
    public AkMesh[] Parts;
    public Dictionary<string, AkClip> Clips = new();

    public static AkShape Read(Stream stream)
    {
        using var read = new BinaryReader(stream, Encoding.ASCII);
        if (Encoding.ASCII.GetString(read.ReadBytes(4)) != "AK74")
            throw new InvalidDataException("not a rifle");
        var shape = new AkShape { Parts = new AkMesh[read.ReadInt32()] };
        for (var i = 0; i < shape.Parts.Length; i++)
        {
            var (points, corners) = (read.ReadInt32(), read.ReadInt32());
            shape.Parts[i] = new AkMesh
            {
                Points = Numbers(points * 3, () => read.ReadInt16() / 32767f), Normals = Numbers(points * 3, () => read.ReadSByte() / 127f),
                Tangents = Numbers(points * 4, () => read.ReadSByte() / 127f), Uv = Numbers(points * 2, () => read.ReadUInt16() / 65535f),
                Triangles = new int[corners],
            };
            for (var k = 0; k < corners; k++)
                shape.Parts[i].Triangles[k] = read.ReadUInt16();
        }

        var (clips, size) = (read.ReadInt32(), read.ReadInt32());
        if (size != AkPose.Size)
            throw new InvalidDataException($"{size} numbers per frame");
        for (var i = 0; i < clips; i++)
        {
            var clip = new AkClip { Name = Encoding.ASCII.GetString(read.ReadBytes(16)).TrimEnd('\0'), Count = read.ReadInt32(), Length = read.ReadSingle() };
            var bytes = read.ReadBytes(clip.Count * size * 2);
            clip.Frames = new short[bytes.Length / 2];
            Buffer.BlockCopy(bytes, 0, clip.Frames, 0, bytes.Length);
            shape.Clips[clip.Name] = clip;
        }

        return shape;
    }

    private static float[] Numbers(int count, Func<float> next)
    {
        var numbers = new float[count];
        for (var i = 0; i < count; i++)
            numbers[i] = next();
        return numbers;
    }
}
