using System.Text.RegularExpressions;

namespace ExpandedCore;

/// <summary>Takes accounts and names out of texts, so that logs and reports can be shared.</summary>
public static class Redact
{
    private static readonly Regex SteamIds = new(@"\b7656119\d{6}(\d{4})\b");
    private static readonly Regex UserFolder = new(@"([\\/]+Users[\\/]+)[^\\/\r\n]+", RegexOptions.IgnoreCase);

    public static string Text(string text) => UserFolder.Replace(SteamIds.Replace(text, "...$1"), "$1<user>");

    /// <summary>Only the last four digits.</summary>
    public static string Id(ulong steamId) => steamId == 0 ? "unknown" : "..." + (steamId % 10000).ToString("0000");
}
