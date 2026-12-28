using UnityEngine;
using RedLoader;

namespace ExpandedMenus;

/// <summary>What every part of the mod uses: the log, a guard against errors, and whether a world is running.</summary>
public static class Core
{
    private static readonly HashSet<string> Seen = new();
    private static string _file;

    /// <summary>A world is running or loading.</summary>
    public static bool InGame { get; internal set; }

    /// <summary>How many different errors there were, for the check of the test console.</summary>
    public static int Errors => Seen.Count;

    internal static void Open(string folder)
    {
        Directory.CreateDirectory(folder);
        _file = Path.Combine(folder, "menus.log");
        File.WriteAllText(_file, "");
    }

    public static void Log(object text)
    {
        RLog.Msg($"[Menus] {text}");
        Write("INFO", text);
    }

    /// <summary>Each error once, however often it happens.</summary>
    public static void Err(Exception e)
    {
        lock (Seen)
        {
            if (Seen.Count >= 50 || !Seen.Add($"{e.GetType().Name} {e.Message} {e.TargetSite?.Name}"))
                return;
        }
        RLog.Error($"[Menus] {e}");
        Write("FAIL", e.ToString().Replace("\r", "").Replace('\n', ' '));
    }

    public static void Safe(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Err(e);
        }
    }

    private static void Write(string kind, object text)
    {
        try
        {
            if (_file != null)
                File.AppendAllText(_file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {kind} {text}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Only the log.
        }
    }
}
