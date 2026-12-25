using RedLoader;

namespace ExpandedProof;

/// <summary>Writes every line to the RedLoader log and to UserData/ExpandedProof/proof.log, which is kept between starts.</summary>
internal static class ProofLog
{
    private static string _file;

    public static void Open(string file) => _file = file;

    public static void Info(string text) => Write("INFO", text);
    public static void Pass(string text) => Write("PASS", text);
    public static void Fail(string text) => Write("FAIL", text);

    private static void Write(string kind, string text)
    {
        RLog.Msg($"[Proof] {kind} {text}");
        if (_file == null)
            return;
        try
        {
            File.AppendAllText(_file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {kind} {text}{Environment.NewLine}");
        }
        catch (IOException e)
        {
            RLog.Error($"[Proof] could not write {_file}: {e.Message}");
        }
    }
}
