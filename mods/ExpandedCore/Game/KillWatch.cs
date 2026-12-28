using HarmonyLib;
using Sons.Ai.Vail;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// After a player kills a cannibal: how do its family and the others nearby feel right away and up to 15 minutes later,
/// and does the anger of the whole island go up?
/// </summary>
internal static class KillWatch
{
    private const float Near = 100f;
    private const int MostAtOnce = 6;
    private static readonly float[] LookAfter = { 2.5f, 10f, 60f, 300f, 900f };

    private sealed class Kill
    {
        public int Number;
        public float Time;
        public int Next;
        public int Family;
        public Dictionary<int, CharacterLog.Mood> Before;
    }

    private static readonly List<Kill> Kills = new();
    private static bool Watching => Settings.CharacterLogOn && !BoltNetwork.isClient;
    private static int _count;

    /// <summary>Somebody was killed a moment ago.</summary>
    public static bool IsWatching => Kills.Count > 0;

    public static void Reset()
    {
        Kills.Clear();
        _count = 0;
    }

    /// <summary>Goes through everything once with made-up characters, so that a real kill finds it compiled.</summary>
    public static void Warm()
    {
        var moods = new Dictionary<int, CharacterLog.Mood> { [1] = new(true, 1, 0f, 0f, Vector3.zero), [2] = new(true, 2, 0f, 0f, Vector3.zero) };
        var kill = new Kill { Family = 1, Before = Around(moods, 0, Vector3.zero) };
        Describe(kill, moods);
    }

    public static void Update(float now, Dictionary<int, CharacterLog.Mood> moods)
    {
        for (var i = Kills.Count - 1; i >= 0; i--)
        {
            var kill = Kills[i];
            if (now < kill.Time + LookAfter[kill.Next])
                continue;
            CoreLog.Info(Describe(kill, moods));
            if (++kill.Next == LookAfter.Length)
                Kills.RemoveAt(i);
        }
    }

    private static string Describe(Kill kill, Dictionary<int, CharacterLog.Mood> moods) =>
        FormattableString.Invariant($"kill {kill.Number}, {LookAfter[kill.Next]:0.#} s later: ") +
        $"family {Compare(kill, moods, true)}, others {Compare(kill, moods, false)}";

    private static Dictionary<int, CharacterLog.Mood> Around(Dictionary<int, CharacterLog.Mood> moods, int except, Vector3 place) =>
        moods.Where(m => m.Value.Cannibal && m.Key != except && Vector3.Distance(m.Value.Position, place) < Near).ToDictionary(m => m.Key, m => m.Value);

    private static string Compare(Kill kill, Dictionary<int, CharacterLog.Mood> moods, bool family)
    {
        var both = kill.Before.Where(b => b.Value.Family == kill.Family == family && moods.ContainsKey(b.Key))
            .Select(b => (Before: b.Value, After: moods[b.Key])).ToList();
        return both.Count == 0
            ? "nobody left near"
            : FormattableString.Invariant($"({both.Count}) anger {both.Average(m => m.Before.Anger):0.#} -> {both.Average(m => m.After.Anger):0.#}, fear {both.Average(m => m.Before.Fear):0.#} -> {both.Average(m => m.After.Fear):0.#}");
    }

    [HarmonyPatch(typeof(VailWorldSimulation), nameof(VailWorldSimulation.OnActorDied))]
    internal static class DiedPatch
    {
        private static void Prefix(VailWorldSimulation __instance, ref float __state) => __state = Watching ? __instance.GetCannibalAngerLevel() : 0f;

        private static void Postfix(VailWorldSimulation __instance, WorldSimActor deadActor, bool killedByPlayer, float __state)
        {
            Virginia.SomebodyDied(deadActor, killedByPlayer);
            // A guest does not know who killed whom, nor the anger.
            if (!Watching || deadActor == null || deadActor.ClassId != VailActorClassId.Cannibal)
                return;
            try
            {
                _count++;
                CoreLog.Info(FormattableString.Invariant($"kill {_count}: {deadActor.TypeId} of family {deadActor.FamilyId}, by a player: {killedByPlayer}, ") +
                             FormattableString.Invariant($"island anger {__state:0.###} -> {__instance.GetCannibalAngerLevel():0.###}, killed by players in all {__instance.GetCannibalsKilledByPlayerCount():0.#}"));
                if (!killedByPlayer || Kills.Count >= MostAtOnce)
                    return;
                Kills.Add(new Kill
                {
                    Number = _count,
                    Time = Time.realtimeSinceStartup,
                    Family = deadActor.FamilyId,
                    Before = Around(CoreMod.Characters.Moods, deadActor.UniqueId, deadActor.Position()),
                });
            }
            catch (Exception e)
            {
                CoreLog.Fail($"kill watch: {e.Message}");
            }
        }
    }
}
