using System.Text;

namespace ExpandedCore;

/// <summary>
/// What the host tells everybody: a named text per subject, such as "settings". Setting a text sends it to all guests,
/// and somebody who joins later gets all of them. Features only call Set on the host and Get everywhere.
/// </summary>
public sealed class SharedState
{
    private readonly Dictionary<string, string> _values = new();

    /// <summary>On the host: a value has to go to the guests.</summary>
    public event Action<string, string> Published;

    /// <summary>On everybody: a value is new.</summary>
    public event Action<string, string> Changed;

    public IReadOnlyDictionary<string, string> Values => _values;

    public string Get(string name) => _values.TryGetValue(name, out var value) ? value : null;

    /// <summary>Only for the host.</summary>
    public void Set(string name, string value)
    {
        if (Apply(name, value))
            Published?.Invoke(name, value);
    }

    /// <summary>Takes over a value that came from the host. False if it was already known.</summary>
    public bool Apply(string name, string value)
    {
        if (Get(name) == value)
            return false;
        _values[name] = value;
        Changed?.Invoke(name, value);
        return true;
    }

    public void Clear() => _values.Clear();

    public static byte[] Pack(params string[] texts)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8))
        {
            foreach (var text in texts)
                writer.Write(text);
        }

        return stream.ToArray();
    }

    public static string[] Unpack(byte[] data, int count)
    {
        using var reader = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
        var texts = new string[count];
        for (var i = 0; i < count; i++)
            texts[i] = reader.ReadString();
        return texts;
    }
}
