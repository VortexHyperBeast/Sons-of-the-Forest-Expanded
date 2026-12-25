using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliQueries;
using Sons.Weapon;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// A leg shot brings a living enemy to the ground for a moment. Host only, guests see it like everything he does.
/// Big ones do not know how to fall; they are staggered as hard as the game can.
/// Never a ragdoll: that is death for somebody living.
/// </summary>
internal static class LegShots
{
    private const float StartAfter = 0.1f; // All pellets of a blast have to be in first, each one starts an action of its own.
    private const float FallTime = 2f;
    private const float WatchTime = 12f;
    private const float Low = 0.45f; // Of the height of his head before. Crouching is higher.
    private const float BetweenTries = 4f;

    /// <summary>
    /// In the order they are tried. Slip: the action "Slip And Fall" that normal cannibals have. Big ones do not have it; the hardest
    /// thing they know is being hit by an explosion: Blast lets their own mind choose it, BlastDirect starts it.
    /// The knock down status and the staggers of the game do nothing to cannibals (run in the game).
    /// </summary>
    private enum Way { Slip, Blast, BlastDirect }

    private static readonly Way[] Ways = Enum.GetValues<Way>();

    public static readonly Type[] GameTypes = { typeof(ImpactStimuli), typeof(ExplosionImpactStimuli), typeof(ImpactExplosionType), typeof(ImpactMeleeType) };

    private sealed class Fall
    {
        public VailActor Actor;
        public DamageNode Head;
        public string Name;
        public float Standing;
        public float Lowest = 1f;
        public float Since;
        public bool Started;
        public Thought Thought;
        public bool Ran;
        public float DownAt;
        public Way Way;
        public string Did;
        public bool Trial;
    }

    private static readonly List<Fall> Falls = new();
    private static readonly Dictionary<VailActorTypeId, int> BestWay = new();
    private static readonly List<string> TrialResults = new();
    private static VailActor _trial;
    private static int _trialNext;
    private static float _trialAt;
    private static bool _trialWorked;

    /// <summary>What became of the last one, for tests.</summary>
    public static string Last { get; private set; } = "nobody was hit in the leg";
    public static bool LastFell { get; private set; }

    public static void Reset()
    {
        Falls.Clear();
        BestWay.Clear();
        _trial = null;
        ForgetLast();
    }

    public static void ForgetLast()
    {
        Last = "nobody was hit in the leg";
        LastFell = false;
    }

    /// <summary>A leg shot brings him to the ground right now, nothing else should be asked of him.</summary>
    public static bool IsFalling(VailActor actor)
    {
        foreach (var fall in Falls)
        {
            if (fall.Actor is not null && fall.Actor.Pointer == actor.Pointer)
                return true;
        }

        return false;
    }

    public static void Hit(VailActor actor)
    {
        // Not from a tree or a wall, in the water or already on the way down: the game has its own answer there.
        if (actor.IsDead() || actor.GetHealth() <= 0f || !GunRules.CanFall(actor.GetState()._name) || Falls.Any(f => f.Actor != null && f.Actor.Pointer == actor.Pointer))
            return;
        var way = Ways[Math.Min(BestWay.GetValueOrDefault(actor.TypeId), Ways.Length - 1)];
        Begin(actor, way, false);
    }

    private static void Begin(VailActor actor, Way way, bool trial)
    {
        var head = HeadOf(actor);
        Falls.Add(new Fall { Actor = actor, Head = head, Name = $"{actor.TypeId} {actor.UniqueId}", Standing = HeadHeight(actor, head), Since = Time.realtimeSinceStartup, Way = way, Trial = trial });
    }

    /// <returns>What was done, for the log.</returns>
    private static string Do(Fall fall)
    {
        var actor = fall.Actor;
        if (fall.Way == Way.Slip)
        {
            var (group, thought) = Find(actor, GunRules.SoundsLikeFalling);
            if (thought == null)
            {
                if (fall.Trial)
                    return " (no such action)";
                fall.Way = Way.Blast;
                BestWay[actor.TypeId] = (int)Way.Blast;
                return Do(fall);
            }

            // The bullet would start the usual twitch in the middle of the fall.
            actor.ClearImmediateStimuli();
            Perform(fall, group, thought, actor.ActorStimuli?.Cast<IStimuli>());
            return $" \"{group._name}\"";
        }

        var blast = VailActor.CreateStimuli(fall.Head, actor.transform.forward, ImpactType.Explosion, ImpactProjectileType.None, ImpactMeleeType.None, ImpactExplosionType.Bomb,
            -actor.transform.forward * 5f, 1f, true, null, false);
        if (blast == null)
            return " (no blast)";
        actor.ClearImmediateStimuli();
        var (hit, reaction) = Find(actor, GunRules.SoundsLikeBlast);
        fall.Thought = reaction;
        if (fall.Way == Way.Blast)
        {
            actor.AddImmediateStimuli(blast);
            return "";
        }

        if (reaction == null)
            return " (no such action)";
        Perform(fall, hit, reaction, blast.Cast<IStimuli>());
        return $" \"{hit._name}\"";
    }

    private static void Perform(Fall fall, Group group, Thought thought, IStimuli stimuli)
    {
        fall.Thought = thought;
        fall.Actor.PerformAction(group, stimuli, thought, false);
    }

    /// <summary>An action of his mind, those of his state first.</summary>
    private static (Group Group, Thought Thought) Find(VailActor actor, Func<string, bool> sounds)
    {
        foreach (var state in new[] { actor.GetState(), State.Combat, State.Any })
        foreach (var (group, _) in VirginiaFight.GroupsOf(actor, state))
        {
            if (!sounds(group._name) || group._thoughts == null)
                continue;
            foreach (var thought in group._thoughts)
            {
                if (thought?.GetSequence() != null)
                    return (group, thought);
            }
        }

        return (null, null);
    }

    public static void Update(float now)
    {
        for (var i = Falls.Count - 1; i >= 0; i--)
        {
            if (Finished(Falls[i], now))
                Falls.RemoveAt(i);
        }

        if (_trial != null || _trialNext > 0)
            NextTrial(now);
    }

    private static bool Finished(Fall fall, float now)
    {
        var actor = fall.Actor;
        if (actor == null || !actor.isActiveAndEnabled || actor.IsDead() || actor.GetHealth() <= 0f)
        {
            if (fall.DownAt > 0f)
                Tell(fall, true, FormattableString.Invariant($"fell after {fall.DownAt - fall.Since:0.0} s and died on the ground"));
            return true;
        }

        if (!fall.Started)
        {
            if (now < fall.Since + StartAfter)
                return false;
            fall.Started = true;
            fall.Did = Do(fall);
            return false;
        }

        fall.Ran |= fall.Thought != null && actor._activeThought != null && actor._activeThought.Pointer == fall.Thought.Pointer;
        var height = fall.Standing <= 0.1f ? 1f : HeadHeight(actor, fall.Head) / fall.Standing;
        fall.Lowest = Math.Min(fall.Lowest, height);
        var low = height < Low || actor.IsProne();
        if (fall.DownAt > 0f)
        {
            if (low && now < fall.DownAt + WatchTime)
                return false;
            Tell(fall, true, FormattableString.Invariant($"fell after {fall.DownAt - fall.Since:0.0} s, {(low ? "still down" : "up again")} after {now - fall.DownAt:0.0} s, head down to {fall.Lowest * 100f:0} %"));
            return true;
        }

        if (low)
        {
            fall.DownAt = now;
            LastFell = true;
            Last = $"{fall.Name}, by {fall.Way}{fall.Did}: is on the ground";
            return false;
        }

        if (now < fall.Since + FallTime)
            return false;
        Tell(fall, false, FormattableString.Invariant($"stayed on the feet, head down to {fall.Lowest * 100f:0} % of its height, the action {(fall.Ran ? "ran" : "did NOT run")}, state {actor.GetState()._name}, now \"{actor.GetActiveGroup()?._name}\""));
        var best = BestWay.GetValueOrDefault(actor.TypeId);
        if (Ways[Math.Min(best, Ways.Length - 1)] == fall.Way)
            BestWay[actor.TypeId] = Math.Min(best + 1, (int)Way.Blast);
        return true;
    }

    private static void Tell(Fall fall, bool fell, string text)
    {
        LastFell = fell;
        Last = $"{fall.Name}, by {fall.Way}{fall.Did}: {text}";
        Guns.Note(Last);
        if (!fall.Trial)
            return;
        TrialResults.Add($"{fall.Way}{fall.Did} {(fell ? "FELL" : "no")}");
        if (fell && !_trialWorked)
        {
            _trialWorked = true;
            BestWay[fall.Actor.TypeId] = (int)fall.Way;
        }

        _trialAt = Time.realtimeSinceStartup + BetweenTries;
    }

    private static DamageNode HeadOf(VailActor actor)
    {
        foreach (var node in actor.GetComponentsInChildren<DamageNode>())
        {
            if (!node.IsArmour() && GunRules.ZoneOf(node.GetName(), node.gameObject.name) == Zone.Head)
                return node;
        }

        return null;
    }

    private static float HeadHeight(VailActor actor, DamageNode head) => head == null ? 0f : head.transform.position.y - actor.transform.position.y;

    // ---- tests ----

    /// <summary>Tries every way on one enemy, one after the other.</summary>
    public static string StartTrial(VailActor actor)
    {
        // All names once, in case the ones we look for are called something else.
        foreach (var state in new[] { State.Combat, State.Any, State.Hit })
            CoreLog.Info($"guns: actions of {actor.TypeId} in {state._name}: {string.Join(", ", VirginiaFight.GroupsOf(actor, state).Select(g => $"{g.Group._name} ({string.Join(" ", g.Thoughts)})"))}");
        TrialResults.Clear();
        _trial = actor;
        _trialNext = 0;
        _trialAt = 0f;
        _trialWorked = false;
        return $"PASS trying {Ways.Length} ways on {actor.TypeId} {actor.UniqueId}";
    }

    public static string TrialResult() =>
        $"{(_trial != null ? "FAIL not finished" : _trialWorked ? "PASS" : "FAIL")} {(TrialResults.Count == 0 ? "no result" : string.Join(", ", TrialResults))}";

    private static void NextTrial(float now)
    {
        if (_trial == null || !_trial.isActiveAndEnabled || _trial.IsDead())
        {
            TrialResults.Add("he is gone");
            _trial = null;
            _trialNext = 0;
            return;
        }

        if (now < _trialAt || Falls.Any(f => f.Trial))
            return;
        if (_trialNext >= Ways.Length)
        {
            _trial = null;
            _trialNext = 0;
            return;
        }

        Begin(_trial, Ways[_trialNext++], true);
    }
}
