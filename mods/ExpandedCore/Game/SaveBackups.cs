using System.Collections.Concurrent;
using HarmonyLib;
using Sons.Gui;
using Sons.Save;
using SotfExpanded.Shared;

namespace ExpandedCore;

/// <summary>
/// After every save a copy of the world is made, beside the game so that nobody waits for it, and in the main menu a copy can be brought back.
/// That always makes a new save. No save is ever changed or written over. The copying itself: <see cref="Backups"/>.
/// </summary>
internal sealed class SaveBackups : IFeature
{
    private const float Rest = 4f, LookEvery = 0.5f;

    private static readonly ConcurrentQueue<string> Results = new();
    private static readonly HashSet<string> Waiting = new();
    private static float _copyAt;
    private static bool _busy;
    private static int _made;
    private static string _last = "", _saved = "";
    private float _nextLook;

    public string Name => "save backups";
    float IFeature.Rest => 0.1f;
    public string Doing { get; private set; } = "";

    /// <summary>Starting the first thread kept the game waiting for 39 ms at the first copy.</summary>
    public bool Prepare()
    {
        ThreadPool.QueueUserWorkItem(_ => Backups.Look("-"));
        return true;
    }

    public void Reset()
    {
        // What was saved while leaving the game is still copied: see Update.
        _nextLook = 0f;
    }

    public void Update(float now)
    {
        if (now < _nextLook)
            return;
        _nextLook = now + LookEvery;
        while (Results.TryDequeue(out var result))
        {
            _busy = false;
            _last = result;
            if (result.StartsWith('!'))
            {
                CoreLog.Fail($"backup: {result[1..]}");
                continue;
            }

            if (result != "")
                _made++;
            CoreLog.Info(result == "" ? "backup: nothing new to copy" : $"backup: {result} made after saving");
        }

        Worlds.Backups.Keep = Settings.BackupsKept.Value;
        if (Waiting.Count == 0 || _busy || now < _copyAt)
            return;
        Doing = "starts to copy a save";
        var folders = Waiting.ToList();
        Waiting.Clear();
        _busy = true;
        var time = DateTime.UtcNow;
        // Files only, nothing of the game is touched.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var copies = folders.Select(f => Worlds.Backups.Make(f, time)).Where(c => c != null).Select(c => $"{Path.GetFileName(Path.GetDirectoryName(c))}/{Path.GetFileName(c)}");
                Results.Enqueue(string.Join(", ", copies));
            }
            catch (Exception e)
            {
                Results.Enqueue("!" + e.Message);
            }
        });
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.Save), typeof(string), typeof(string), typeof(bool))]
    internal static class SavePatch
    {
        private static void Postfix(string dir)
        {
            if (BlockedLoad.Active || !Settings.Backups.Value || string.IsNullOrEmpty(dir))
                return;
            _saved = dir;
            Waiting.Add(dir);
            _copyAt = UnityEngine.Time.realtimeSinceStartup + Rest;
        }
    }

    // ---- bringing one back ----

    /// <summary>From the mod's page in the main menu: shows the copies one by one, the newest first.</summary>
    public static void Choose()
    {
        if (!CoreMod.AtTitle)
        {
            Box.Show("Bring back a world", "Go to the main menu first.");
            return;
        }

        var copies = Usable();
        if (copies.Count == 0)
            Box.Show("Bring back a world", "There are no copies yet. One is made every time a world is saved or loaded.");
        else
            Page(copies, 0);
    }

    /// <summary>What belongs to a world of somebody else is no use without that world.</summary>
    private static List<WorldCopy> Usable() => Worlds.Backups.All().Where(c => KindOf(c) != null).ToList();

    private static SaveGameType? KindOf(WorldCopy copy) =>
        Enum.TryParse<SaveGameType>(copy.Kind, out var kind) && kind is SaveGameType.Multiplayer or SaveGameType.SinglePlayer ? kind : null;

    private static void Page(IReadOnlyList<WorldCopy> copies, int number)
    {
        var copy = copies[number];
        var (name, day) = Backups.Look(copy.Folder);
        var text = $"{(name == "" ? "World without a name" : $"\"{name}\"")}{(day < 0 ? "" : $", day {day}")}, {(KindOf(copy) == SaveGameType.Multiplayer ? "multiplayer" : "single player")}\n"
                   + $"Copy {number + 1} of {copies.Count}, made on {copy.Utc.ToLocalTime():yyyy-MM-dd} at {copy.Utc.ToLocalTime():HH:mm}\n\nIt comes back as a new save. Your other saves stay as they are.";
        var choices = new List<(string, Action)> { ("Bring this back", () => Report(copy)) };
        if (number + 1 < copies.Count)
            choices.Add(("Older", () => Page(copies, number + 1)));
        if (number > 0)
            choices.Add(("Newer", () => Page(copies, number - 1)));
        Box.Ask("Bring back a world", text, choices);
    }

    private static void Report(WorldCopy copy)
    {
        var (problem, _) = BringBack(copy);
        Box.Show("Bring back a world", problem ?? "Done. It is the newest one in the list of saved games now.");
    }

    /// <returns>What went wrong, or null and the new slot.</returns>
    private static (string Problem, int Slot) BringBack(WorldCopy copy)
    {
        try
        {
            if (KindOf(copy) is not { } kind)
                return ("This copy is not a whole world.", 0);
            SaveGameManager.TryGetSaveGameIds(kind, out var all);
            if (all != null && all.Count >= SaveMenu.MaxNumberOfSaves)
                return ("There is no free save slot. Delete a save you do not need any more in the game's menu.", 0);
            var slot = (int)SaveGameManager.GetNewRandomIndex(kind);
            var folder = slot <= 0 ? null : SaveGameManager.GetSaveFolderForId(kind, slot);
            if (string.IsNullOrEmpty(folder) || (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()))
                return ("No free save slot was found.", 0);
            Backups.BringBack(copy, folder);
            CoreLog.Pass($"backup: {copy.Kind}-{copy.World}/{Path.GetFileName(copy.Folder)} is back as a new save");
            return (null, slot);
        }
        catch (Exception e)
        {
            CoreLog.Fail($"backup: not brought back: {e}");
            return ($"It could not be copied: {e.Message}", 0);
        }
    }

    // ---- tests ----

    public static string Test(string text)
    {
        // Only what this PC saved since the game was started: always a test world.
        var folder = _saved;
        List<WorldCopy> Mine() => Worlds.Backups.All().Where(c => c.Kind == Path.GetFileName(Path.GetDirectoryName(folder)) && c.World == Path.GetFileName(folder)).ToList();
        switch (text)
        {
            case "status":
                return $"INFO {_made} made after saving since the start, last \"{_last}\", {Worlds.Backups.All().Count} copies of all worlds, {(folder == "" ? "nothing saved yet" : $"{Mine().Count} of the last one saved")}";
            case "forget":
                _made = 0;
                return "PASS forgotten";
            case "made":
                return $"{(_made > 0 && !_busy ? "PASS" : "FAIL")} {_made} made after saving, last \"{_last}\"";
            case "look" when folder != "" && Mine() is { Count: > 0 } copies:
                var (name, day) = Backups.Look(copies[0].Folder);
                return $"{(name != "" && day >= 0 ? "PASS" : "FAIL")} the newest copy: {(name == "" ? "no name found" : "name found")}, day {day}";
            // Only ever a copy of this very test world.
            case "back" when folder != "" && Mine() is { Count: > 0 } copies:
                var before = Stamp(folder);
                var (problem, slot) = BringBack(copies[0]);
                if (problem != null)
                    return $"FAIL {problem}";
                var made = SaveGameManager.GetSaveFolderForId(KindOf(copies[0]).Value, slot);
                var same = Directory.GetFiles(made, "*", SearchOption.AllDirectories).Length == Directory.GetFiles(copies[0].Folder, "*", SearchOption.AllDirectories).Length;
                return $"{(same && Path.GetFullPath(made) != Path.GetFullPath(folder) && Stamp(folder) == before ? "PASS" : "FAIL")} back in a new slot, all files {same}, the old save is untouched {Stamp(folder) == before}";
            default:
                return "FAIL core backups status, forget, made, look, back (a saved test world is needed)";
        }
    }

    private static string Stamp(string folder) => string.Join("|", Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
        .OrderBy(f => f, StringComparer.Ordinal).Select(f => $"{f} {new FileInfo(f).Length} {File.GetLastWriteTimeUtc(f).Ticks}"));
}
