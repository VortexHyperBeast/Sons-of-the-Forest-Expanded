using ExpandedCore;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>"frames 30": the frame times of the next 30 seconds.</summary>
internal static class Frames
{
    private static FrameStats _running;

    public static void Update() => _running?.Add(Time.unscaledDeltaTime);

    private static (int Sync, int Limit)? _usual;

    /// <summary>With VSync or a limit every frame takes equally long, and nothing can be compared. Not saved, only until the game is closed.</summary>
    public static void Limit(bool on)
    {
        _usual ??= (QualitySettings.vSyncCount, Application.targetFrameRate);
        (QualitySettings.vSyncCount, Application.targetFrameRate) = on ? _usual.Value : (0, -1);
        ConsoleLog.Info($"VSync {QualitySettings.vSyncCount}, frame limit {Application.targetFrameRate}");
    }

    public static IEnumerable<Step> Measure(float seconds)
    {
        var stats = new FrameStats();
        _running = stats;
        try
        {
            yield return Step.Wait(seconds);
        }
        finally
        {
            _running = null;
        }

        ConsoleLog.Info($"frames: {stats.Describe()}");
    }
}
