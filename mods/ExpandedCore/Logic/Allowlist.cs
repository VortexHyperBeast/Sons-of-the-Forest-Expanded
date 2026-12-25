namespace ExpandedCore;

/// <summary>The Steam accounts that may join when the host only wants listed players. One number per line, "#" starts a note.</summary>
public sealed class Allowlist
{
    private readonly string _file;
    private readonly HashSet<ulong> _ids = new();
    private DateTime _readTime = DateTime.MinValue;

    public Allowlist(string file) => _file = file;

    public int Count => _ids.Count;

    public bool Allows(ulong steamId) => steamId != 0 && _ids.Contains(steamId);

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

    /// <summary>True if the account was not on the list yet.</summary>
    public bool Add(ulong steamId)
    {
        Refresh();
        if (steamId == 0 || !_ids.Add(steamId))
            return false;
        var text = File.Exists(_file) ? File.ReadAllText(_file) : "";
        if (text != "" && !text.EndsWith('\n'))
            text += Environment.NewLine;
        File.WriteAllText(_file, text + steamId + Environment.NewLine);
        _readTime = File.GetLastWriteTimeUtc(_file);
        return true;
    }
}
