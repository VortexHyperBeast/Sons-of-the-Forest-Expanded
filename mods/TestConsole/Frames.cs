using ExpandedCore;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>"frames 30": the frame times of the next 30 seconds.</summary>
internal static class Frames
{
    private static FrameStats _running;

    public static void Update() => _running?.Add(Time.unscaledDeltaTime);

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
