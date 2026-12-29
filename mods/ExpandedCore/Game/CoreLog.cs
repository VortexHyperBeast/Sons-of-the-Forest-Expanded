using System.Collections.Concurrent;
using RedLoader;

namespace ExpandedCore;

/// <summary>Writes to UserData/ExpandedCore/core.log, results also to the RedLoader log, without accounts or names.</summary>
internal static class CoreLog
{
    private const long MaxSize = 2 * 1024 * 1024;
    private static readonly object Lock = new();
    private static readonly BlockingCollection<string> Waiting = new();
    private static string _file;

    public static void Open(string file)
    {
        if (File.Exists(file) && new FileInfo(file).Length > MaxSize)
            File.Move(file, Path.ChangeExtension(file, ".old.log"), true);
        _file = file;
        new Thread(WriteWaiting) { IsBackground = true, Name = "Expanded log" }.Start();
    }

    public static void Info(string text) => Write("INFO", text);

    public static void Pass(string text)
    {
        RLog.Msg($"[Expanded] {Redact.Text(text)}");
        Write("PASS", text);
    }

    public static void Fail(string text)
    {
        RLog.Error($"[Expanded] {Redact.Text(text)}");
        Write("FAIL", text);
    }

    /// <summary>The disk is slow, so another thread writes. Safe from any thread.</summary>
    private static void Write(string kind, string text) => Waiting.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {kind} {Redact.Text(text)}{Environment.NewLine}");

    /// <summary>While the game closes: it does not wait for the other thread, so this one writes everything itself.</summary>
    public static void Last(string text)
    {
        if (_file == null)
            return;
        Info(text);
        while (Waiting.TryTake(out var line))
            Append(line);
    }

    private static void WriteWaiting()
    {
        foreach (var line in Waiting.GetConsumingEnumerable())
            Append(line);
    }

    private static void Append(string line)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                lock (Lock)
                    File.AppendAllText(_file, line);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(50); // Somebody is reading it.
            }
        }
    }

    public static IEnumerable<string> LastLines(int count) =>
        _file != null && File.Exists(_file) ? File.ReadAllLines(_file).TakeLast(count) : Array.Empty<string>();
}
