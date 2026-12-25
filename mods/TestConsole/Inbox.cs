namespace ExpandedTestConsole;

/// <summary>
/// Commands from console.ps1: one file per command, "number.cmd". The number comes back in the result line.
/// </summary>
public sealed class Inbox
{
    /// <summary>An old command must not start a game days later. The first start with the loader takes minutes.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(15);

    /// <summary>console.ps1 renews a file "number.alive" while it waits for the result, and deletes it when it stops.</summary>
    public static readonly TimeSpan AliveFor = TimeSpan.FromSeconds(30);

    private readonly string _folder;

    public Inbox(string folder)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
    }

    /// <summary>True when nobody waits for this command any more, also after the script was killed.</summary>
    public bool IsAbandoned(string id, DateTime utcNow)
    {
        var file = Path.Combine(_folder, id + ".alive");
        return !File.Exists(file) || utcNow - File.GetLastWriteTimeUtc(file) > AliveFor;
    }

    /// <summary>Takes the oldest command. False if there is none.</summary>
    public bool TryTake(DateTime utcNow, out string id, out string text, out bool expired)
    {
        id = text = null;
        expired = false;
        var file = Directory.EnumerateFiles(_folder, "*.cmd").OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault();
        if (file == null)
            return false;

        expired = utcNow - File.GetLastWriteTimeUtc(file) > MaxAge;
        text = File.ReadAllText(file).Trim();
        File.Delete(file);
        id = Path.GetFileNameWithoutExtension(file);
        return true;
    }
}
