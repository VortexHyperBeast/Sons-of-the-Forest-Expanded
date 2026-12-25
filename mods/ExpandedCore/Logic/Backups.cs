namespace ExpandedCore;

/// <summary>Copies a world before it is loaded with the mod. It only reads the save; old copies of the same world are cleaned up.</summary>
public sealed class Backups
{
    public const int Keep = 3;
    private const string TimeFormat = "yyyyMMdd-HHmmss";
    private const string Unfinished = ".part";

    private readonly string _root;

    public Backups(string root) => _root = root;

    /// <returns>The new copy, or null if there is nothing to copy or the newest copy is still up to date.</returns>
    public string Make(string saveFolder, DateTime utcNow)
    {
        if (!Directory.Exists(saveFolder))
            return null;
        var files = Directory.GetFiles(saveFolder, "*", SearchOption.AllDirectories);
        if (files.Length == 0)
            return null;

        // "Multiplayer-123456": kind of game and number of the world.
        var full = new DirectoryInfo(saveFolder);
        var folder = Path.Combine(_root, $"{full.Parent?.Name}-{full.Name}");
        Directory.CreateDirectory(folder);
        var copies = Copies(folder);
        var newestChange = files.Max(File.GetLastWriteTimeUtc);
        if (copies.Count > 0 && Directory.GetLastWriteTimeUtc(copies[^1]) == newestChange)
            return null;

        var target = Path.Combine(folder, utcNow.ToString(TimeFormat));
        var draft = target + Unfinished;
        foreach (var file in files)
        {
            var copy = Path.Combine(draft, Path.GetRelativePath(saveFolder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy, true);
        }

        if (Directory.Exists(target))
            return null; // Two loads in one second.
        Directory.Move(draft, target);
        Directory.SetLastWriteTimeUtc(target, newestChange);
        copies = Copies(folder);
        foreach (var old in copies.Take(copies.Count - Keep))
            Directory.Delete(old, true);
        return target;
    }

    /// <summary>Only folders this class made, oldest first.</summary>
    private static List<string> Copies(string folder) =>
        Directory.GetDirectories(folder)
            .Where(d => DateTime.TryParseExact(Path.GetFileName(d), TimeFormat, null, System.Globalization.DateTimeStyles.None, out _))
            .OrderBy(d => d, StringComparer.Ordinal).ToList();
}
