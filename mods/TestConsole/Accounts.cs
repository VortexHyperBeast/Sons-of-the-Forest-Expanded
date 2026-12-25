namespace ExpandedTestConsole;

/// <summary>The one Steam account this PC plays its tests with, from the list the save lock mod uses too.</summary>
public static class Accounts
{
    public static ulong ReadPartner(string allowFile)
    {
        var ids = (File.Exists(allowFile) ? File.ReadAllLines(allowFile) : Array.Empty<string>())
            .Select(line => ulong.TryParse(line.Split('#')[0].Trim(), out var id) ? id : 0)
            .Where(id => id != 0).Distinct().ToList();
        if (ids.Count != 1)
            throw new CommandFailed($"allow.txt must hold exactly one Steam account, it holds {ids.Count}: use \"console.ps1 partner\"");
        return ids[0];
    }
}
