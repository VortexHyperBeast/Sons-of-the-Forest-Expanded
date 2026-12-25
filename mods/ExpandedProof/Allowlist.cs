namespace ExpandedProof;

/// <summary>The Steam accounts that may join. No file or an empty file means nobody.</summary>
public sealed class Allowlist
{
    private readonly string _file;
    private readonly HashSet<ulong> _ids = new();
    private DateTime _readTime = DateTime.MinValue;

    public Allowlist(string file) => _file = file;

    public int Count => _ids.Count;

    /// <summary>Reads the file again if it changed. True if it was read.</summary>
    public bool Refresh()
    {
        var time = File.Exists(_file) ? File.GetLastWriteTimeUtc(_file) : DateTime.MinValue;
        if (time == _readTime)
            return false;

        // Read first, so that a file that is being written keeps the old list for now.
        var lines = time == DateTime.MinValue ? Array.Empty<string>() : File.ReadAllLines(_file);
        _readTime = time;
        _ids.Clear();
        foreach (var line in lines)
        {
            if (ulong.TryParse(line.Split('#')[0].Trim(), out var id) && id != 0)
                _ids.Add(id);
        }

        return true;
    }

    public bool Allows(ulong steamId) => steamId != 0 && _ids.Contains(steamId);

    /// <summary>Only the last four digits, so that logs can be shared.</summary>
    public static string Mask(ulong steamId)
    {
        var text = steamId.ToString();
        return steamId == 0 ? "unknown" : "..." + text.Substring(Math.Max(0, text.Length - 4));
    }
}
