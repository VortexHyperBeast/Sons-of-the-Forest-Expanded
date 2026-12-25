using Sons.Ai;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Weapon;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Whom she shoots at and when. Aiming and pulling the trigger is an action of the game (a "group" of her mind), started at the right moment.
/// When none of them leads to a shot, the gun is fired directly.
/// </summary>
internal sealed class VirginiaFight
{
    private const float LookEvery = 1f;
    private const float AimTime = 1.8f; // From the start of an action until its shot.
    private const float TooClose = 3.5f;
    private const float BackUp = 6f;
    private const float BackUpEvery = 6f;
    private const float BackUpTime = 1.3f;
    private const float Runs = 5f;
    private const float CalmDown = 6f;
    private const float BulletRoom = 0.7f;
    private const float WideAngle = 80f;
    private const int MostEnemies = 12;
    private const int MostTries = 3;

    /// <summary>For tests.</summary>
    internal sealed class Counts
    {
        public int Shots;
        public int Direct;
        public int Hits;
        public int Kills;
        public int Held;
        public void Reset() => Shots = Direct = Hits = Kills = Held = 0;
        public override string ToString() => $"{Shots} shots ({Direct} without an action of the game), {Hits} hits, {Kills} kills, {Held} shots held back for a friend";
    }

    private sealed class Enemy
    {
        public VailActor Actor;
        public float BlockedSince = -1f;
        public Transform Head;
        public Transform Chest;
        public bool PartsKnown;
    }

    /// <summary>An action of the game that may be a shot.</summary>
    private sealed class Action
    {
        public Group Group;
        public string Name;
        public int Tries;
        public bool Works;
    }

    private static Enemy _target;
    private static VailActor _her;
    private static float _shotAt = float.NegativeInfinity;
    private static VailActor _shotVictim;
    private static bool _firing;
    private static Action _running;

    private readonly Dictionary<int, Enemy> _enemies = new();
    private readonly List<Action> _actions = new();
    private float _nextLook;
    private float _startedAt = float.NegativeInfinity;
    private float _aimingSince = -1f;
    private float _nextBackUp;
    private float _backUntil;
    private float _lastEnemy;
    private bool _ourCombat;
    private int _next;

    public static Counts Count { get; } = new();
    public static string Seen { get; private set; } = "sees no enemy";

    public static void Warm()
    {
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null)
                continue;
            _ = IsEnemy(actor);
            _ = actor.IsInCombatAwareState();
            _ = actor._activeStimuli?.MonoStimuli;
            _ = FreeLine(actor.transform.position + Vector3.up, actor.transform.position + Vector3.up * 2f, actor, 1);
            break;
        }
    }

    public void Meet(VailActor her, float now)
    {
        _her = her;
        _lastEnemy = now;
        _nextLook = 0f;
        FindActions(her);
    }

    public void Leave()
    {
        _enemies.Clear();
        _actions.Clear();
        _target = null;
        _running = null;
        _her = null;
        _ourCombat = false;
        _aimingSince = -1f;
        Seen = "sees no enemy";
    }

    public string Describe(VailActor her) => $"pistol {her.IsEquipped(VirginiaRules.Pistol)}, shotgun {her.IsEquipped(VirginiaRules.Shotgun)}, actions to shoot: {(_actions.Count == 0 ? "none known" : string.Join(", ", _actions.Select(a => a.Name)))}";

    /// <summary>Where the enemy nearest to a place is, if one is there.</summary>
    public Vector3? Nearest(Vector3 place)
    {
        Vector3? nearest = null;
        var best = 30f;
        foreach (var enemy in _enemies.Values)
        {
            if (enemy.Actor == null || enemy.Actor.IsDead())
                continue;
            var position = enemy.Actor.transform.position;
            var distance = Vector3.Distance(position, place);
            if (distance < best)
                (best, nearest) = (distance, position);
        }

        return nearest;
    }

    public void Update(VailActor her, Vector3? downed, bool walking, float now)
    {
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Look(her);
        }

        var state = her.GetState()?._name ?? "";
        if (walking || Virginia.Falls.Weak || !her.IsArmed() || state is not ("World" or "Combat" or "LeaveCombat" or "Stalking"))
        {
            _target = null;
            _aimingSince = -1f;
            Seen = $"{_enemies.Count} enemies near, does not fight ({(walking ? "on her way" : Virginia.Falls.Weak ? "weak" : !her.IsArmed() ? "no gun" : state)})";
            return;
        }

        Choose(her, downed, now);
        if (_target == null)
        {
            Seen = $"{_enemies.Count} enemies near, none to shoot at";
            if (_ourCombat && now - _lastEnemy > CalmDown)
            {
                _ourCombat = false;
                if (state == "Combat")
                    her.SetCurrentState(State.World, false);
            }

            return;
        }

        _lastEnemy = now;
        var victim = _target.Actor;
        var distance = Vector3.Distance(victim.transform.position, her.transform.position);
        var gun = VirginiaRules.Gun(her.IsEquipped(VirginiaRules.Pistol), her.IsEquipped(VirginiaRules.Shotgun), distance);
        Seen = FormattableString.Invariant($"{_enemies.Count} enemies near, aims at {victim.TypeId} {victim.UniqueId}, {distance:0} m, gun {gun}");
        if (now < _backUntil || now - _shotAt < VirginiaRules.Rest(gun))
            return;
        if (downed == null && distance < TooClose && now >= _nextBackUp && StepBack(her, victim, now))
            return;

        FindParts(_target);
        var weapon = WeaponOf(her, gun, out var held);
        if (weapon == null || !FreeLine(her.GetEyePosition(), AimPoint(_target, false), victim, weapon.GetHitMask()))
        {
            if (_target.BlockedSince < 0f)
                _target.BlockedSince = now;
            _aimingSince = -1f;
            return;
        }

        _target.BlockedSince = -1f;
        if (_aimingSince < 0f)
            _aimingSince = now;
        if (state != "Combat" && her._controller.HasStateSet(State.Combat))
        {
            _ourCombat = true;
            her.SetCurrentState(State.Combat, false);
        }

        Shoot(her, victim, held, now);
    }

    private void Shoot(VailActor her, VailActor victim, GameObject held, float now)
    {
        // An action of the game is on its way: it only needs the right enemy.
        if (_running != null && now - _startedAt < AimTime)
        {
            if (_shotAt < _startedAt)
            {
                PointAt(her, victim);
                return;
            }

            _running = null;
        }

        if (_running != null)
        {
            _running.Tries++;
            Virginia.Note($"\"{_running.Name}\" led to no shot");
            if (_running.Tries >= MostTries && !_running.Works)
                _actions.Remove(_running);
            _running = null;
        }

        PointAt(her, victim);
        for (var i = 0; i < _actions.Count; i++)
        {
            var action = _actions[(_next + i) % _actions.Count];
            if (!her.TryRunGroup(action.Group))
                continue;
            _next = (_next + i + (action.Works ? 0 : 1)) % _actions.Count;
            _running = action;
            _startedAt = now;
            PointAt(her, victim);
            Virginia.Note($"starts \"{action.Name}\"");
            return;
        }

        if (now - _aimingSince < AimTime)
            return;
        // Nothing of the game wants to shoot now.
        var ahead = victim.transform.position - her.transform.position;
        ahead.y = 0f;
        if (Vector3.Angle(her.transform.forward, ahead) > WideAngle * 0.5f && ahead.sqrMagnitude > 0.1f)
            her.SetPositionAndRotation(her.transform.position, Quaternion.LookRotation(ahead), false);
        if (!held.activeInHierarchy)
        {
            her.SetStashAllActiveEquipped(false);
            return; // It is in her hand at the next look.
        }

        _firing = true;
        try
        {
            her.WeaponShoot(held);
        }
        finally
        {
            _firing = false;
        }
    }

    private static void PointAt(VailActor her, VailActor victim)
    {
        var stimuli = victim.ActorStimuli;
        if (stimuli == null)
            return;
        var active = her._activeStimuli?.MonoStimuli;
        if (active == null || active.Pointer != stimuli.Pointer)
            her.SetActiveStimuli(stimuli.Cast<IStimuli>());
    }

    private bool StepBack(VailActor her, VailActor victim, float now)
    {
        _nextBackUp = now + BackUpEvery;
        var away = her.transform.position - victim.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
            return false;
        var place = AiUtilities.GetClosestNavMeshPoint(her.transform.position + away.normalized * BackUp, her.GetNavGraphMask(), 2f, out var walkable, false);
        if (!walkable)
            return false;
        _backUntil = now + BackUpTime;
        _running = null;
        Virginia.Note("steps back");
        Virginia.Walk(her, place, Runs, 0.5f);
        return true;
    }

    // ---- enemies ----

    private static bool IsEnemy(VailActor actor) => actor.ClassId is VailActorClassId.Cannibal or VailActorClassId.Creepy && !actor.IsDead();

    private void Look(VailActor her)
    {
        var position = her.transform.position;
        var near = new List<(VailActor Actor, float Distance)>();
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || !IsEnemy(actor) || (int)actor.AreaMask != (int)her.AreaMask)
                continue;
            var distance = Vector3.Distance(actor.transform.position, position);
            if (distance < VirginiaRules.SeesAt)
                near.Add((actor, distance));
        }

        var ids = new HashSet<int>();
        foreach (var (actor, _) in near.OrderBy(n => n.Distance).Take(MostEnemies))
        {
            var id = actor.UniqueId;
            ids.Add(id);
            if (!_enemies.TryGetValue(id, out var enemy) || enemy.Actor == null || enemy.Actor.Pointer != actor.Pointer)
                _enemies[id] = new Enemy { Actor = actor };
        }

        foreach (var gone in _enemies.Keys.Where(k => !ids.Contains(k)).ToList())
            _enemies.Remove(gone);
    }

    private void Choose(VailActor her, Vector3? downed, float now)
    {
        var mine = her.ActorStimuli;
        var position = her.transform.position;
        Enemy best = null;
        var most = 0f;
        foreach (var enemy in _enemies.Values)
        {
            var actor = enemy.Actor;
            if (actor == null || !actor.isActiveAndEnabled || actor.IsDead())
                continue;
            var place = actor.transform.position;
            var wants = actor._activeStimuli?.MonoStimuli;
            var aware = actor.IsInCombatAwareState();
            var score = VirginiaRules.Score(new Threat(
                Vector3.Distance(place, position),
                aware,
                IsAfraid(actor),
                aware && wants != null && wants.TryCast<PlayerStimuli>() != null,
                aware && wants != null && mine != null && wants.Pointer == mine.Pointer,
                downed is { } player ? Vector3.Distance(place, player) : -1f,
                enemy.BlockedSince < 0f ? 0f : now - enemy.BlockedSince,
                enemy == _target));
            if (score > most)
                (most, best) = (score, enemy);
        }

        // A blocked one gets a new chance after a while.
        if (best is { BlockedSince: >= 0f } && now - best.BlockedSince > 4f)
            best.BlockedSince = -1f;
        if (best != _target)
            _aimingSince = -1f;
        _target = best;
    }

    private static bool IsAfraid(VailActor actor) => actor.GetState()?._name == "LeaveCombat";

    private static void FindParts(Enemy enemy)
    {
        if (enemy.PartsKnown)
            return;
        enemy.PartsKnown = true;
        foreach (var node in enemy.Actor.GetComponentsInChildren<DamageNode>())
        {
            if (node.IsArmour())
                continue;
            var name = $"{node.GetName()} {node.gameObject.name}";
            if (enemy.Head == null && GunRules.ZoneOf(node.GetName(), node.gameObject.name) == Zone.Head)
                enemy.Head = node.transform;
            else if (enemy.Chest == null && (name.Contains("spine", StringComparison.OrdinalIgnoreCase) || name.Contains("chest", StringComparison.OrdinalIgnoreCase) || name.Contains("torso", StringComparison.OrdinalIgnoreCase)))
                enemy.Chest = node.transform;
        }
    }

    private static Vector3 AimPoint(Enemy enemy, bool head)
    {
        var part = head ? enemy.Head ?? enemy.Chest : enemy.Chest ?? enemy.Head;
        if (part == null)
            return enemy.Actor.transform.position + Vector3.up;
        var collider = part.GetComponent<Collider>();
        return collider != null && collider.enabled ? collider.bounds.center : part.position;
    }

    /// <summary>Nothing solid between: the first thing a bullet meets is the enemy itself.</summary>
    private static bool FreeLine(Vector3 from, Vector3 to, VailActor victim, int mask)
    {
        var way = to - from;
        var start = from + way.normalized * 0.6f; // Out of her own body.
        if (way.magnitude < 0.8f || !Physics.Raycast(start, way, out var hit, way.magnitude - 0.6f, mask))
            return true;
        var actor = hit.collider.GetComponentInParent<VailActor>();
        return actor != null && (actor.Pointer == victim.Pointer || (_her != null && actor.Pointer == _her.Pointer) || IsEnemy(actor));
    }

    // ---- her gun ----

    private static RangedWeapon WeaponOf(VailActor her, int gun, out GameObject held)
    {
        held = gun == 0 ? null : her.GetEquippedObject(gun, false);
        return held == null ? null : held.GetComponentInChildren<RangedWeapon>(true);
    }

    /// <summary>Every shot of her gun comes by here, whoever started it.</summary>
    /// <returns>False: she holds it back.</returns>
    public static bool Aim(RangedWeapon weapon, ref Vector3 targetPos, ref Vector3 targetVel)
    {
        if (_her == null || weapon.GetComponentInParent<VailActor>() is not { } holder || holder.Pointer != _her.Pointer)
            return true;
        var from = weapon.transform.position;
        var target = _target;
        if (target?.Actor != null && !target.Actor.IsDead())
        {
            FindParts(target);
            var distance = Vector3.Distance(target.Actor.transform.position, from);
            var trust = Virginia.Trust(_her);
            targetPos = AimPoint(target, UnityEngine.Random.value < VirginiaRules.HeadChance(trust, distance)) +
                        UnityEngine.Random.insideUnitSphere * VirginiaRules.Spread(trust, distance);
            targetVel = Vector3.zero;
            // The game lets her turn the gun only a little and then adds an error of its own.
            weapon._vailMaxAngleAdjust = WideAngle;
            weapon._vailPitchAim = 0f;
            weapon._vailAngleVariation = 0f;
            weapon._vailVerticalAdjustAngle = 0f;
            weapon._vailVerticalAdjustByDist = 0f;
        }

        if (FriendInLine(from, targetPos))
        {
            Count.Held++;
            Virginia.Note("holds her fire, a friend is in the line");
            _shotAt = Time.realtimeSinceStartup;
            return false;
        }

        _shotAt = Time.realtimeSinceStartup;
        _shotVictim = target?.Actor;
        Count.Shots++;
        if (_firing)
            Count.Direct++;
        else if (_running != null && !_running.Works)
            _running.Works = true;
        Virginia.Note($"shoots at {(_shotVictim == null ? "her own choice" : $"{_shotVictim.TypeId} {_shotVictim.UniqueId}")}, {(_firing ? "directly" : $"action \"{_her.GetActiveGroup()?._name}\"")}");
        return true;
    }

    private static bool FriendInLine(Vector3 from, Vector3 to)
    {
        var way = to - from;
        var length = way.magnitude;
        if (length < 0.1f)
            return false;
        way /= length;
        bool Near(Vector3 feet) => VirginiaRules.DistanceToLine((from.x, from.y, from.z), (way.x, way.y, way.z), length, (feet.x, feet.y + 1f, feet.z)) < BulletRoom;
        foreach (var player in Endnight.Utilities.PlayerLocation._players)
        {
            if (player != null && player.IsActive && Near(player.transform.position))
                return true;
        }

        var kelvin = VailActorManager.FindActiveActor(VailActorTypeId.Robby);
        return kelvin != null && Near(kelvin.transform.position);
    }

    public static bool JustShotAt(VailActor victim) =>
        _shotVictim != null && _shotVictim.Pointer == victim.Pointer && Time.realtimeSinceStartup - _shotAt < 0.5f;

    public static void HitBy(bool killed)
    {
        Count.Hits++;
        if (killed)
            Count.Kills++;
    }

    // ---- the actions of the game ----

    private void FindActions(VailActor her)
    {
        _actions.Clear();
        _next = 0;
        foreach (var (group, thoughts) in GroupsOf(her, State.Combat))
        {
            if (VirginiaRules.SoundsLikeShooting(group._name) || thoughts.Any(VirginiaRules.SoundsLikeShooting))
                _actions.Add(new Action { Group = group, Name = group._name });
        }
    }

    internal static IEnumerable<(Group Group, List<string> Thoughts)> GroupsOf(VailActor her, State state)
    {
        var groups = her._controller?.GetStateSet(state)?._groupsList;
        if (groups == null)
            yield break;
        foreach (var item in groups)
        {
            var group = item?._group;
            if (group == null)
                continue;
            var names = new List<string>();
            if (group._thoughts != null)
            {
                foreach (var thought in group._thoughts)
                    names.Add(thought?.GetSequence()?.name ?? "");
            }

            yield return (group, names);
        }
    }

    /// <summary>What is in her mind, to know the names in the game.</summary>
    public static string Groups(VailActor her)
    {
        var shooting = 0;
        foreach (var state in new[] { State.Combat, State.World, State.Dying, State.Any })
        {
            foreach (var (group, thoughts) in GroupsOf(her, state))
            {
                var shoots = VirginiaRules.SoundsLikeShooting(group._name) || thoughts.Any(VirginiaRules.SoundsLikeShooting);
                if (shoots && state._name == "Combat")
                    shooting++;
                CoreLog.Info(FormattableString.Invariant($"virginia group: {state._name}: \"{group._name}\", rest {group._cooldownMin:0.#} to {group._cooldownMax:0.#} s{(shoots ? ", SHOOTS" : "")}: {string.Join(", ", thoughts)}"));
            }
        }

        return $"{(shooting > 0 ? "PASS" : "FAIL")} {shooting} actions of the game sound like shooting, all are in core.log as \"virginia group\"";
    }
}
