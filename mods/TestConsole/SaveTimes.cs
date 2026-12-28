using System.Diagnostics;
using HarmonyLib;
using Sons.Save;

namespace ExpandedTestConsole;

/// <summary>Where the time goes while the game writes a world. Everybody stands still meanwhile, with or without the mod.</summary>
internal static class SaveTimes
{
    private static double _file, _copy, _picture;

    private static double Since(long start) => (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.Save), typeof(string), typeof(string), typeof(bool))]
    internal static class WholePatch
    {
        private static void Prefix(out long __state)
        {
            _file = _copy = _picture = 0;
            __state = Stopwatch.GetTimestamp();
        }

        private static void Postfix(long __state)
        {
            if (Since(__state) is var all and > 1)
                ConsoleLog.Info($"the game wrote a world in {all:0} ms: data and file {_file - _copy:0}, copy of the old save {_copy:0}, picture {_picture:0}, the rest {all - _file - _picture:0}");
        }
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.WriteJsonZip))]
    internal static class FilePatch
    {
        private static void Prefix(out long __state) => __state = Stopwatch.GetTimestamp();
        private static void Postfix(long __state) => _file += Since(__state);
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.BackupPreviousSave))]
    internal static class CopyPatch
    {
        private static void Prefix(out long __state) => __state = Stopwatch.GetTimestamp();
        private static void Postfix(long __state) => _copy += Since(__state);
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.CaptureFromCamera))]
    internal static class PicturePatch
    {
        private static void Prefix(out long __state) => __state = Stopwatch.GetTimestamp();
        private static void Postfix(long __state) => _picture += Since(__state);
    }
}
