using HarmonyLib;
using Sons.Save;

namespace ExpandedTestConsole;

/// <summary>
/// This console never works without the save lock of Expanded Proof: real worlds stay out of reach.
/// Expanded Core also has patches on loading and saving, but it is the players' mod and opens real worlds.
/// </summary>
internal static class SaveGuard
{
    public static void Require()
    {
        if (!Locked(nameof(SaveGameManager.Load), typeof(string), typeof(SaveGameType)) ||
            !Locked(nameof(SaveGameManager.Save), typeof(string), typeof(string), typeof(bool)))
            throw new CommandFailed("the save lock is not active, nothing was done (is Expanded Proof installed?)");
    }

    private static bool Locked(string method, params Type[] parameters)
    {
        var patches = HarmonyLib.Harmony.GetPatchInfo(AccessTools.Method(typeof(SaveGameManager), method, parameters));
        return patches != null && patches.Prefixes.Any(p =>
            p.PatchMethod.DeclaringType?.Assembly.GetName().Name == "ExpandedProof");
    }
}
