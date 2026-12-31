using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliQueries;
using Sons.Weapon;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// A leg shot brings a living enemy to the ground for a moment. Host only, guests see it like everything he does.
/// Big ones do not fall, they stagger.
/// Never a ragdoll: that is death for somebody living.
/// </summary>
internal static class LegShots
{
    private const float StartAfter = 0.1f; // All pellets of a blast have to be in first, each one starts an action of its own.
    private const float FallTime = 3f;
    private const float WatchTime = 12f;
    private const float Low = 0.45f; // Of the height of his head before. Crouching is higher.
    private const float BetweenTries = 4f;

    /// <summary>
    /// The hardest thing a cannibal knows is being hit by an explosion: Blast lets his own mind choose it, BlastDirect starts it.
    /// Both bring normal cannibals to the ground (run in the game: down after 1.7 s, up again 9.7 s later) and make big ones stagger.
    /// The actions with "fall" in their name, the knock down status and the staggers of the game do not (run).
    /// </summary>
    private enum Way { Blast, BlastDirect }

    private static readonly Way[] Ways = Enum.GetValues<Way>();

    public static readonly Type[] GameTypes = { typeof(ImpactStimuli), typeof(ExplosionImpactStimuli), typeof(ImpactExplosionType), typeof(ImpactMeleeType) };

    private sealed class Fall
    {
        public VailActor Actor;
        public IntPtr Pointer; // Still there when his body is not.
        public DamageNode Head;
        public string Name;
        public float Standing;
        public float Lowest = 1f;
        public float Since;
        public bool Started;
        public Thought Thought;
        public bool Ran;
        public float DownAt;
        public float UpAt;
        public bool HeadLow;
        public float Prone;
        public Animator Animator;
        public AnimatorCullingMode Culling;
        public Way Way;
        public string Did;
        public bool Trial;
    }

    private static readonly List<Fall> Falls = new();
    private static readonly List<string> TrialResults = new();
    private static IntPtr _latest; // Who was hit last. What an earlier one still does is not his result.
    private static VailActor _trial;
    private static int _trialNext;
    private static float _trialAt;
    private static bool _trialWorked;

    /// <summary>What became of the last one, for tests.</summary>
    public static string Last { get; private set; } = "nobody was hit in the leg";
    public static bool LastFell { get; private set; }
    public static bool LastReacted { get; private set; }

    private static readonly List<(Animator Animator, AnimatorCullingMode Before)> Seen = new();

    public static void Reset()
    {
        Falls.Clear();
        _trial = null;
        ForgetLast();
    }

    public static void ForgetLast()
    {
        foreach (var (animator, before) in Seen)
        {
            if (animator != null)
                animator.cullingMode = before;
        }

        Seen.Clear();
        Last = "nobody was hit in the leg";
        LastFell = LastReacted = false;
    }

    public static bool IsBusy => Falls.Count > 0 || _trial != null || _trialNext > 0;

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
        if (actor.IsDead() || actor.GetHealth() <= 0f || Falls.Any(f => f.Actor != null && f.Actor.Pointer == actor.Pointer))
            return;
        var state = actor.GetState()._name;
        if (!GunRules.CanFall(state))
        {
            _latest = actor.Pointer;
            ForgetLast();
            Last = $"{actor.TypeId} {actor.UniqueId}: left to the game, state {state}";
            return;
        }

        Begin(actor, Way.Blast, false);
    }

    private static void Begin(VailActor actor, Way way, bool trial)
    {
        _latest = actor.Pointer;
        ForgetLast();
        Last = $"{actor.TypeId} {actor.UniqueId}: hit, nothing happened yet";
        var head = HeadOf(actor);
        var fall = new Fall { Actor = actor, Pointer = actor.Pointer, Head = head, Name = $"{actor.TypeId} {actor.UniqueId}", Standing = HeadHeight(actor, head), Since = Time.realtimeSinceStartup, Way = way, Trial = trial };
        // Unity does not move the bones of somebody who is on no screen, then his head seems to stay where it was. Only tests look at it.
        if ((trial || Guns.Watching) && actor.GetAnimator() is { } animator && animator != null)
        {
            fall.Animator = animator;
            fall.Culling = animator.cullingMode;
        }

        Falls.Add(fall);
    }

    /// <returns>What was done, for the log.</returns>
    private static string Do(Fall fall)
    {
        var actor = fall.Actor;
        var blast = VailActor.CreateStimuli(fall.Head, actor.transform.forward, ImpactType.Explosion, ImpactProjectileType.None, ImpactMeleeType.None, ImpactExplosionType.Bomb,
            -actor.transform.forward * 5f, 1f, true, null, false);
        if (blast == null)
            return " (no blast)";
        actor.ClearImmediateStimuli();
        var (hit, reaction) = Find(actor, GunRules.SoundsLikeBlast);
        fall.Thought = reaction;
        if (fall.Way == Way.Blast)
        {
            Orders.Told(actor, "leg shot", "blast");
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
        Orders.Told(fall.Actor, "leg shot", group._name);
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
            var fall = Falls[i];
            var finished = Finished(fall, now);
            // Every frame, because the game sets it too.
            if (fall.Animator != null)
                fall.Animator.cullingMode = finished ? fall.Culling : AnimatorCullingMode.AlwaysAnimate;
            if (finished)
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
                Tell(fall, fall.HeadLow, FormattableString.Invariant($"down after {fall.DownAt - fall.Since:0.0} s and died there, head down to {fall.Lowest * 100f:0} %"));
            return true;
        }

        if (!fall.Started)
        {
            if (now < fall.Since + StartAfter)
                return false;
            fall.Started = true;
            fall.Standing = Math.Max(fall.Standing, HeadHeight(actor, fall.Head));
            fall.Did = Do(fall);
            return false;
        }

        var acts = fall.Thought != null && actor._activeThought != null && actor._activeThought.Pointer == fall.Thought.Pointer;
        fall.Ran |= acts;
        if (acts && fall.Pointer == _latest)
            LastReacted = true;
        var height = fall.Standing <= 0.1f ? 1f : HeadHeight(actor, fall.Head) / fall.Standing;
        fall.Lowest = Math.Min(fall.Lowest, height);
        // The game's own flag says which animation runs, only the head shows that he is really down.
        var prone = actor.IsProne();
        if (prone)
            fall.Prone += Time.unscaledDeltaTime;
        var low = height < Low || prone;
        if (height < Low && !fall.HeadLow)
        {
            fall.HeadLow = true;
            if (actor.Pointer == _latest)
            {
                LastFell = LastReacted = true;
                Last = $"{fall.Name}, by {fall.Way}{fall.Did}: is on the ground";
            }
        }

        // Until the whole reaction is over nobody else may give him something to do, that would cut off his getting up. On a host
        // who does not look at him the head tells nothing, and the lying flag ends long before he stands.
        var over = now >= fall.Since + WatchTime;
        if (fall.DownAt > 0f)
        {
            if (low)
                fall.UpAt = 0f;
            else if (fall.UpAt <= 0f)
                fall.UpAt = now;
            if ((low || acts) && !over)
                return false;
            Tell(fall, fall.HeadLow, FormattableString.Invariant($"{(fall.HeadLow ? "fell" : "lies for the game, but his head stayed up,")} after {fall.DownAt - fall.Since:0.0} s, {(low ? "still down" : "up again")} after {(low ? now : fall.UpAt) - fall.DownAt:0.0} s, head down to {fall.Lowest * 100f:0} % of {fall.Standing:0.00} m, lying for the game {fall.Prone:0.0} s{(fall.Animator == null ? "" : $", bones were {fall.Culling}")}"));
            return true;
        }

        if (low)
        {
            fall.DownAt = now;
            return false;
        }

        if (now < fall.Since + FallTime || (acts && !over))
            return false;
        Tell(fall, false, FormattableString.Invariant($"stayed on the feet, head down to {fall.Lowest * 100f:0} % of its height, the action {(fall.Ran ? "ran" : "did NOT run")}, state {actor.GetState()._name}, now \"{actor.GetActiveGroup()?._name}\""));
        return true;
    }

    private static void Tell(Fall fall, bool fell, string text)
    {
        var result = $"{fall.Name}, by {fall.Way}{fall.Did}: {text}";
        if (fall.Pointer == _latest)
        {
            LastFell = fell;
            LastReacted = fell || fall.Ran;
            Last = result;
        }

        Guns.Note(result);
        if (!fall.Trial)
            return;
        TrialResults.Add($"{fall.Way}{fall.Did} {(fell ? "FELL" : fall.Ran ? "staggered" : "no")}");
        _trialWorked |= fell || (fall.Ran && GunRules.IsBig(fall.Actor.TypeId.ToString()));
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

    /// <summary>The height of his head as this PC shows it, on a guest too. The bones have to move for that, see Begin.</summary>
    public static float SeenHead(VailActor actor)
    {
        var animator = actor.GetAnimator();
        if (animator != null && animator.cullingMode != AnimatorCullingMode.AlwaysAnimate)
        {
            if (!Seen.Any(s => s.Animator != null && s.Animator.Pointer == animator.Pointer))
                Seen.Add((animator, animator.cullingMode));
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        var head = HeadOf(actor);
        return head == null ? float.MaxValue : HeadHeight(actor, head);
    }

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
