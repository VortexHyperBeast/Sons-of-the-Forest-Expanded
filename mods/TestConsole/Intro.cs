using Sons.Cutscenes;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Gets past cutscenes. The opening one normally waits for the player to look around and use the laptop.</summary>
internal static class Intro
{
    private const float MaxTime = 300f;
    private const float TryEvery = 3f;
    private const float HiddenSceneTime = 20f;

    public static IEnumerable<Step> Skip()
    {
        var start = Time.realtimeSinceStartup;
        var end = start + MaxTime;
        var lastPlaying = start;
        string current = null;
        var attempt = 0;
        var quiet = 0;
        while (quiet < 3)
        {
            if (Time.realtimeSinceStartup > end)
                throw new CommandFailed($"the player was not free within {MaxTime:0} s, cutscene {current ?? "none"}");
            var scene = Playing();
            if (scene == null && !LocalPlayer.IsInWorld && Time.realtimeSinceStartup - lastPlaying > HiddenSceneTime)
                scene = Opening();
            if (scene == null)
            {
                quiet = LocalPlayer.IsInWorld ? quiet + 1 : 0;
                yield return Step.Wait(1f);
                continue;
            }

            quiet = 0;
            lastPlaying = Time.realtimeSinceStartup;
            if (scene.name != current)
            {
                current = scene.name;
                attempt = 0;
            }

            Try(scene, attempt++);
            yield return Step.WaitUpTo(TryEvery, () => Playing() == null || Playing().name != current);
        }

        ConsoleLog.Info($"no cutscene, the player is free after {Time.realtimeSinceStartup - start:0} s");
    }

    public static Cutscene Playing() =>
        CutsceneManager._instance != null && CutsceneManager.IsCutscenePlaying() ? CutsceneManager.GetActiveCutScene() : null;

    private static Cutscene Opening()
    {
        var opening = CutsceneManager._instance == null ? null : CutsceneManager._instance._openingCutsceneInstance;
        return opening != null && opening.gameObject.activeInHierarchy ? opening : null;
    }

    /// <summary>The game's own skip first. What does not react to it is taken to its own ending.</summary>
    internal static void Try(Cutscene scene, int attempt)
    {
        var opening = scene.TryCast<OpeningCutscene>();
        var crash = scene.TryCast<CrashCutsceneBase>();
        // The crash has several parts, each skip only ends one of them.
        var patience = crash != null ? 5 : opening != null ? 1 : 2;
        var (how, action) = attempt < patience
            ? ("skip", (Action)CutsceneManager.SkipActiveCutscene)
            : attempt == patience && opening != null
                ? ("on to the crash", opening.TransitionToCrashCutscene)
                : attempt == patience && crash != null
                    ? ("wake up", crash.CrashWakeUpFinalize)
                    : attempt == patience
                        ? ("skip the scene itself", scene.Skip)
                        : ("end", scene.CutsceneComplete);
        ConsoleLog.Info($"cutscene {scene.name}: {how}");
        try
        {
            action();
        }
        catch (Exception e)
        {
            ConsoleLog.Info($"cutscene {scene.name}: {how} did not work, {e.Message.Split('\n')[0]}");
        }
    }
}
