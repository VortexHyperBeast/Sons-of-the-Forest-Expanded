namespace ExpandedProof;

/// <summary>
/// Decides which save folders this mod may touch: only folders that did not exist before it made them.
/// Every other world is somebody's real save.
/// </summary>
public sealed class SaveLock
{
    private readonly string _listFile;
    private readonly HashSet<string> _testWorlds = new(StringComparer.OrdinalIgnoreCase);

    public SaveLock(string listFile)
    {
        _listFile = listFile;
        if (File.Exists(listFile))
            foreach (var line in File.ReadAllLines(listFile))
                if (line.Trim() != "")
                    _testWorlds.Add(line.Trim());
    }

    /// <summary>May the game write here? A new folder is remembered as a test world.</summary>
    public bool MayWrite(string dir)
    {
        if (!TryNormalize(dir, out var path))
            return false;
        if (_testWorlds.Contains(path))
            return true;
        if (HasFiles(path))
            return false;

        // Remember it on disk first: if that fails, nothing is written.
        File.AppendAllText(_listFile, path + Environment.NewLine);
        _testWorlds.Add(path);
        return true;
    }

    /// <summary>May the game load, delete or replace this? A folder without files holds nothing to protect.</summary>
    public bool MayTouch(string dir) =>
        TryNormalize(dir, out var path) && (_testWorlds.Contains(path) || !HasFiles(path));

    public static bool TryNormalize(string dir, out string path)
    {
        path = null;
        if (string.IsNullOrWhiteSpace(dir) || !Path.IsPathRooted(dir))
            return false;
        path = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return true;
    }

    private static bool HasFiles(string path) =>
        File.Exists(path) ||
        (Directory.Exists(path) && Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Any());
}
