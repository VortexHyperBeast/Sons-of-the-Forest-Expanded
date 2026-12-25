using RedLoader;

namespace ExpandedTestConsole;

/// <summary>RedLoader's log and UserData/ExpandedTestConsole/console.log. "#id" says which command a line belongs to.</summary>
internal static class ConsoleLog
{
    private static string _file;

    public static string CommandId { get; set; }

    public static void Open(string file) => _file = file;

    public static void Info(string text) => Write("INFO", text);
    public static void Pass(string text) => Write("PASS", text);
    public static void Fail(string text) => Write("FAIL", text);

    private static void Write(string kind, string text)
    {
        var line = $"{kind} {(CommandId == null ? "" : $"#{CommandId} ")}{text}";
        RLog.Msg($"[Console] {line}");
        if (_file == null)
            return;
        try
        {
            File.AppendAllText(_file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line.Replace("\r", "").Replace('\n', ' ')}{Environment.NewLine}");
        }
        catch (IOException e)
        {
            RLog.Error($"[Console] could not write {_file}: {e.Message}");
        }
    }
}
