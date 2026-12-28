namespace ExpandedCore;

/// <summary>UserData/ExpandedCore/off.txt: names of features that must not even start, one per line. "all but X" leaves only X. For finding out which one makes trouble.</summary>
public sealed class PartList
{
    private const string AllBut = "all but ";
    private readonly HashSet<string> _off = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _only = new(StringComparer.OrdinalIgnoreCase);
    private readonly bool _allBut;

    public PartList(IEnumerable<string> lines)
    {
        foreach (var line in lines.Select(l => l.Trim()).Where(l => l != "" && !l.StartsWith('#')))
        {
            if (line.StartsWith(AllBut, StringComparison.OrdinalIgnoreCase))
            {
                _allBut = true;
                _only.UnionWith(line[AllBut.Length..].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            }
            else
            {
                _off.Add(line);
            }
        }
    }

    public bool IsOff(string name) => _off.Contains(name) || (_allBut && !_only.Contains(name));
}
