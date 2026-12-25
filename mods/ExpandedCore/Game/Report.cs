using System.Text;
using SonsSdk;

namespace ExpandedCore;

/// <summary>A small text file that a player can send with a bug.</summary>
internal static class Report
{
    private const int OwnLines = 150;
    private const int LoaderErrors = 40;

    private static string _folder;
    private static string _loaderLog;

    public static void Init(string folder, string gameFolder)
    {
        _folder = Path.Combine(folder, "reports");
        _loaderLog = Path.Combine(gameFolder, "_Redloader", "Latest.log");
    }

    /// <returns>The name of the file.</returns>
    public static string Make()
    {
        var text = new StringBuilder();
        text.AppendLine($"Sons of the Forest Expanded {Session.Version}, {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        text.AppendLine($"Game {UnityEngine.Application.version}, {Session.Describe()}, {(CoreMod.AtTitle ? "main menu" : "in a world")}");
        text.AppendLine().AppendLine("--- time per frame").AppendLine(CoreMod.Features.Describe());
        text.AppendLine().AppendLine("--- log of the mod");
        foreach (var line in CoreLog.LastLines(OwnLines))
            text.AppendLine(line);
        text.AppendLine().AppendLine("--- errors of all mods");
        foreach (var line in Errors())
            text.AppendLine(line);

        Directory.CreateDirectory(_folder);
        var name = $"report-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
        File.WriteAllText(Path.Combine(_folder, name), Redact.Text(text.ToString()));
        CoreLog.Info($"report: {name} written");
        return name;
    }

    public static void FromKey()
    {
        try
        {
            SonsTools.ShowMessage($"Expanded: saved UserData/ExpandedCore/reports/{Make()}", 8f);
        }
        catch (Exception e)
        {
            CoreLog.Fail($"report: {e.Message}");
        }
    }

    private static IEnumerable<string> Errors()
    {
        if (!File.Exists(_loaderLog))
            return Array.Empty<string>();
        // The loader has it open.
        using var stream = new FileStream(_loaderLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd())
            .Where(l => l.Contains("error", StringComparison.OrdinalIgnoreCase) || l.Contains("exception", StringComparison.OrdinalIgnoreCase))
            .TakeLast(LoaderErrors).ToList();
    }
}
