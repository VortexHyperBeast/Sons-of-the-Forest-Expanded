using System.IO.Compression;
using System.Text.RegularExpressions;

namespace ExpandedCore;

/// <summary>One copy of a saved world.</summary>
/// <param name="Kind">The game's name for the kind of save, such as "Multiplayer".</param>
/// <param name="World">The number of the save slot it was made from.</param>
public sealed record WorldCopy(string Folder, string Kind, string World, DateTime Utc);

/// <summary>
/// Copies saved worlds. It only reads the saves; old copies of the same world are cleaned up: the newest ones stay, and one of each
/// of the last days. Bringing one back always makes a new save, it never writes over anything.
/// </summary>
public sealed class Backups
{
    public const int UsualKeep = 5, LeastKeep = 3, MostKeep = 20, Days = 7;
    private const string TimeFormat = "yyyyMMdd-HHmmss";
    private const string Unfinished = ".part";

    // The game stores a text inside a text, so the quotes are escaped once or more.
    private static readonly Regex NameOf = new(@"GameName(?:[\\""\s]|u0022)*:(?:[\\""\s]|u0022)*([^\\""]*)");
    private static readonly Regex DayOf = new(@"GameDays(?:[\\""\s]|u0022)*:\s*(\d+)");

    private readonly string _root;
    private readonly object _lock = new();

    public Backups(string root) => _root = root;

    /// <summary>How many of the newest copies of each world stay.</summary>
    public int Keep { get; set; } = UsualKeep;

    /// <returns>The new copy, or null if there is nothing to copy or the newest copy is still up to date.</returns>
    public string Make(string saveFolder, DateTime utcNow)
    {
        // The copy after saving is made beside the game.
        lock (_lock)
            return MakeOne(saveFolder, utcNow);
    }

    private string MakeOne(string saveFolder, DateTime utcNow)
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
        // The game was closed in the middle of a copy.
        foreach (var half in Directory.GetDirectories(folder, "*" + Unfinished).Where(d => TimeOf(d[..^Unfinished.Length]) != null))
            Directory.Delete(half, true);
        var copies = Copies(folder);
        var newestChange = files.Max(File.GetLastWriteTimeUtc);
        if (copies.Count > 0 && Directory.GetLastWriteTimeUtc(copies[^1]) == newestChange)
            return null;

        var target = Path.Combine(folder, utcNow.ToString(TimeFormat));
        if (Directory.Exists(target))
            return null; // Two in one second.
        var draft = target + Unfinished;
        CopyAll(saveFolder, files, draft);
        // Written again in the meantime: half old and half new is no copy.
        var after = Directory.GetFiles(saveFolder, "*", SearchOption.AllDirectories);
        if (after.Length != files.Length || after.Max(File.GetLastWriteTimeUtc) != newestChange)
        {
            Directory.Delete(draft, true);
            return null;
        }

        Directory.Move(draft, target);
        Directory.SetLastWriteTimeUtc(target, newestChange);
        foreach (var old in TooMany(Copies(folder), Keep))
            Directory.Delete(old, true);
        return target;
    }

    private static void CopyAll(string from, IEnumerable<string> files, string to)
    {
        foreach (var file in files)
        {
            var copy = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy, true);
        }
    }

    /// <summary>Everything but the newest ones and the last one of each of the last days on which there is any.</summary>
    /// <param name="copies">Oldest first, with their time as the name.</param>
    public static List<string> TooMany(IReadOnlyList<string> copies, int keep)
    {
        var stay = copies.Skip(copies.Count - Math.Max(1, keep)).ToHashSet();
        stay.UnionWith(copies.GroupBy(c => Path.GetFileName(c)[..8]).OrderByDescending(d => d.Key, StringComparer.Ordinal).Take(Days).Select(d => d.Last()));
        return copies.Where(c => !stay.Contains(c)).ToList();
    }

    /// <summary>Only folders this class made, oldest first.</summary>
    private static List<string> Copies(string folder) =>
        Directory.GetDirectories(folder).Where(d => TimeOf(d) != null).OrderBy(d => d, StringComparer.Ordinal).ToList();

    private static DateTime? TimeOf(string copy) =>
        DateTime.TryParseExact(Path.GetFileName(copy), TimeFormat, null, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var time) ? time : null;

    /// <summary>Of all worlds, the newest first.</summary>
    public List<WorldCopy> All()
    {
        var all = new List<WorldCopy>();
        if (!Directory.Exists(_root))
            return all;
        foreach (var folder in Directory.GetDirectories(_root))
        {
            var name = Path.GetFileName(folder).Split('-', 2);
            if (name.Length == 2)
                all.AddRange(Copies(folder).Select(c => new WorldCopy(c, name[0], name[1], TimeOf(c)!.Value)));
        }

        return all.OrderByDescending(c => c.Utc).ToList();
    }

    /// <summary>Makes a new save out of a copy.</summary>
    /// <param name="newFolder">Must be empty or not there.</param>
    public static void BringBack(WorldCopy copy, string newFolder)
    {
        if (Directory.Exists(newFolder) && Directory.EnumerateFileSystemEntries(newFolder).Any())
            throw new IOException("there is already a save in this place");
        CopyAll(copy.Folder, Directory.GetFiles(copy.Folder, "*", SearchOption.AllDirectories), newFolder);
    }

    /// <summary>The name and the day of a saved world, without loading it. Empty and -1 when they cannot be found.</summary>
    public static (string Name, int Day) Look(string folder)
    {
        try
        {
            foreach (var file in Directory.GetFiles(folder, "GameState*.json"))
                return Read(File.ReadAllText(file));
            foreach (var zip in Directory.GetFiles(folder, "*.zip"))
            {
                using var archive = ZipFile.OpenRead(zip);
                foreach (var entry in archive.Entries.Where(e => e.Name.StartsWith("GameState", StringComparison.OrdinalIgnoreCase)))
                {
                    using var reader = new StreamReader(entry.Open());
                    return Read(reader.ReadToEnd());
                }
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // Then it goes without a name.
        }

        return ("", -1);
    }

    /// <summary>The game leaves out what is zero: a world with a name and no day is on its first day.</summary>
    private static (string Name, int Day) Read(string text)
    {
        var (name, day) = (NameOf.Match(text), DayOf.Match(text));
        return (name.Success ? name.Groups[1].Value : "", day.Success ? int.Parse(day.Groups[1].Value) : name.Success ? 0 : -1);
    }
}
