using System.IO.Compression;
using System.Text.RegularExpressions;

namespace ExpandedCore;

/// <summary>What the mod keeps in a world. Raise <see cref="Current"/> when older versions of the mod could not read it any more.</summary>
public sealed class WorldData
{
    public int SotfExpandedFormat = SaveFormat.Current;
    public string WorldId = "";
    public string ModVersion = "";
    public int Saves;

    /// <summary>One text per feature. Texts of features this version does not know stay as they are.</summary>
    public Dictionary<string, string> Parts = new();
}

public static class SaveFormat
{
    public const int Current = 1;

    // The game stores our data as a text inside a text, so the quotes are escaped once or more.
    private static readonly Regex Marker = new(nameof(WorldData.SotfExpandedFormat) + @"(?:[\\""\s]|u0022)*:\s*(\d+)");

    /// <summary>The format of a saved world without loading it. 0 if it was never saved with this mod.</summary>
    public static int Read(string saveFolder)
    {
        if (!Directory.Exists(saveFolder))
            return 0;
        // The game packs its files into a zip, but can also read them unpacked.
        foreach (var file in Directory.GetFiles(saveFolder, "Mod*.json"))
        {
            var match = Marker.Match(File.ReadAllText(file));
            if (match.Success)
                return int.Parse(match.Groups[1].Value);
        }

        foreach (var zip in Directory.GetFiles(saveFolder, "*.zip"))
        {
            using var archive = ZipFile.OpenRead(zip);
            foreach (var entry in archive.Entries.Where(e => e.Name.StartsWith("Mod", StringComparison.OrdinalIgnoreCase)))
            {
                using var reader = new StreamReader(entry.Open());
                var match = Marker.Match(reader.ReadToEnd());
                if (match.Success)
                    return int.Parse(match.Groups[1].Value);
            }
        }

        return 0;
    }
}
