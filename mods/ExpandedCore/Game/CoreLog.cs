using RedLoader;

namespace ExpandedCore;

/// <summary>Writes to the RedLoader log and to UserData/ExpandedCore/core.log, without accounts or names.</summary>
internal static class CoreLog
{
    private const long MaxSize = 2 * 1024 * 1024;
    private static readonly object Lock = new();
    private static string _file;

    public static void Open(string file)
    {
        if (File.Exists(file) && new FileInfo(file).Length > MaxSize)
            File.Move(file, Path.ChangeExtension(file, ".old.log"), true);
        _file = file;
    }

    public static void Info(string text) => Write("INFO", text);
    public static void Pass(string text) => Write("PASS", text);
    public static void Fail(string text) => Write("FAIL", text);

    /// <summary>Also for other threads than the game's: only the file.</summary>
    public static void WriteFile(string kind, string text)
    {
        if (_file == null)
            return;
        try
        {
            lock (Lock)
                File.AppendAllText(_file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {kind} {Redact.Text(text)}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Somebody is reading it: the RedLoader log still has the line.
        }
    }

    public static IEnumerable<string> LastLines(int count) =>
        _file != null && File.Exists(_file) ? File.ReadAllLines(_file).TakeLast(count) : Array.Empty<string>();

    private static void Write(string kind, string text)
    {
        RLog.Msg($"[Expanded] {kind} {Redact.Text(text)}");
        WriteFile(kind, text);
    }
}
