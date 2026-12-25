using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Weapon;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// A leg shot brings a living enemy to the ground for a moment. Host only, guests see it like everything he does.
/// The game has several ways to do it and not every kind of enemy knows each, so a way that did nothing is not used again for his kind.
/// Never a ragdoll: that is death for somebody living.
/// </summary>
internal static class LegShots
{
    private const float LieFor = 2.5f;
    private const float FallTime = 1.5f;
    private const float WatchTime = 12f;
    private const float Low = 0.6f; // Of the height of his head before.
    private const float BetweenTries = 4f;

    /// <summary>In the order they are tried.</summary>
    private enum Way { Status, StatusDirect, Action, Stagger }

    private static readonly Way[] Ways = Enum.GetValues<Way>();

    public static readonly Type[] GameTypes = { typeof(StatusEffectType), typeof(StatusEffectManager), typeof(StaggerController), typeof(StaggerController.StaggerLocation) };

    private sealed class Fall
    {
        public VailActor Actor;
        public DamageNode Head;
        public string Name;
        public float Standing;
        public float Lowest = 1f;
        public float Since;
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
        var fall = new Fall { Actor = actor, Head = head, Name = $"{actor.TypeId} {actor.UniqueId}", Standing = HeadHeight(actor, head), Since = Time.realtimeSinceStartup, Way = way, Trial = trial };
        fall.Did = Do(actor, way);
        Falls.Add(fall);
    }

    private static string Do(VailActor actor, Way way)
    {
        switch (way)
        {
            case Way.Status:
                actor.AddStatusEffect(StatusEffectType.KnockDown, LieFor);
                return "";
            case Way.StatusDirect:
                // Without the game's factor for his kind, which can be 0.
                actor._statusEffectManager.Add(StatusEffectType.KnockDown, LieFor);
                return "";
            case Way.Action:
                foreach (var (group, _) in KnockGroups(actor))
                {
                    if (actor.TryRunGroup(group))
                        return $" \"{group._name}\"";
                }

                return " (none)";
            default:
                var controller = actor._staggerController;
                if (controller == null || controller._locations == null)
                    return " (none)";
                foreach (var location in controller._locations)
                {
                    if (location == null || GunRules.ZoneOf(location.Name) != Zone.Leg)
                        continue;
                    controller.DoStagger(location.LocationAnimParam);
                    return $" \"{location.Name}\"";
                }

                return " (none)";
        }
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
            return true;
        var height = fall.Standing <= 0.1f ? 1f : HeadHeight(actor, fall.Head) / fall.Standing;
        fall.Lowest = Math.Min(fall.Lowest, height);
        var low = height < Low || actor.IsProne();
        if (fall.DownAt > 0f)
        {
            if (low && now < fall.DownAt + WatchTime)
                return false;
            Tell(fall, true, FormattableString.Invariant($"fell after {fall.DownAt - fall.Since:0.0} s, {(low ? "still down" : "up again")} after {now - fall.DownAt:0.0} s"));
            return true;
        }

        if (low)
        {
            fall.DownAt = now;
            LastFell = true;
            Last = $"{fall.Name} is on the ground";
            return false;
        }

        if (now < fall.Since + FallTime)
            return false;
        Tell(fall, false, FormattableString.Invariant($"stayed on the feet, head at {fall.Lowest * 100f:0} % of its height, state {actor.GetState()._name}, action \"{actor.GetActiveGroup()?._name}\", status {actor.HasStatusEffect(StatusEffectType.KnockDown)}, enabled {actor._knockdownEnabled}"));
        var best = BestWay.GetValueOrDefault(actor.TypeId);
        if (Ways[Math.Min(best, Ways.Length - 1)] == fall.Way)
            BestWay[actor.TypeId] = (best + 1) % Ways.Length;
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

    /// <summary>Actions of his mind that sound like falling, those of his state first.</summary>
    private static IEnumerable<(Group Group, State State)> KnockGroups(VailActor actor)
    {
        foreach (var state in new[] { actor.GetState(), State.Any, State.Hit })
        foreach (var (group, thoughts) in VirginiaFight.GroupsOf(actor, state))
        {
            if (GunRules.SoundsLikeFalling(group._name) || thoughts.Any(GunRules.SoundsLikeFalling))
                yield return (group, state);
        }
    }

    // ---- tests ----

    /// <summary>Tries every way on one enemy, one after the other.</summary>
    public static string StartTrial(VailActor actor)
    {
        var groups = KnockGroups(actor).Select(g => $"{g.State._name}: \"{g.Group._name}\"").ToList();
        var places = new List<string>();
        if (actor._staggerController != null && actor._staggerController._locations != null)
        {
            foreach (var location in actor._staggerController._locations)
                places.Add($"\"{location.Name}\" at {location._damageToStagger:0}");
        }

        CoreLog.Info($"guns: trial with {actor.TypeId} {actor.UniqueId}, actions that sound like falling: {(groups.Count == 0 ? "none" : string.Join(", ", groups))}; places to stagger: {(places.Count == 0 ? "none" : string.Join(", ", places))}");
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
