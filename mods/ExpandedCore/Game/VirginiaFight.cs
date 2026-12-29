using Sons.Ai;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Weapon;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Whom she shoots at and when. Aiming and pulling the trigger is an action of the game (a "group" of her mind), started at the right moment.
/// The action keeps her there; the shots come from the game's own firing animation, which starts again and again while a target is in front of her
/// (<see cref="Arm"/>). When nothing leads to a shot, the gun is fired directly.
/// </summary>
internal sealed class VirginiaFight
{
    private const float LookEvery = 1f;
    private const float LookInFight = 0.5f;
    private const float RaiseTime = 0.25f; // The way of the gun up, as in the animation.
    private const float LowersAfter = 1.5f; // So long the gun stays up for the next enemy.
    private const float StartsAgain = 0.5f;
    private const float AimsBefore = 0.5f; // An action of the game aims so long before it fires.
    private const float LoadsWhenCalm = 6f;
    private const float AimTime = 4f; // From the start of an action until its shot.
    private const float WholeTime = 6f;
    private const float DirectAfter = 1.8f;
    private const float PointsAt = 25f;
    private const float BarrelAt = 35f;
    private const float TurnsPerSecond = 360f;
    private const float FacesAt = 40f;
    private const float TurnTime = 1.5f;
    private const float TooClose = 3.5f;
    private const float BackUp = 6f;
    private const float BackUpEvery = 6f;
    private const float BackUpTime = 1.3f;
    private const float Runs = 5f;
    private const float CalmDown = 6f;
    private const float BulletRoom = 0.7f;
    private const float WideAngle = 80f;
    private const int MostEnemies = 12;
    private const float BlockedTooLong = 0.5f;
    private const float AsideEvery = 1.5f;
    private const float FromPlayers = 25f; // She does not leave them for a better place.
    private const float CloseTo = 5f;
    private const float ComesCloser = 7f;
    private const int MostTries = 2;

    /// <summary>For tests.</summary>
    internal sealed class Counts
    {
        public int Shots;
        public int Direct;
        public int Hits;
        public int Kills;
        public int Held;
        public int Aimed;
        public int Spared; // Seconds with an enemy while she held her fire.
        public int Refused;
        public int Pistol;
        public int Shotgun;
        public int WrongGun;
        public int Both;
        public int Reloads;
        public int Aside;
        public int WhileLoading; // Shots of her own mind, stopped.
        public float WorstBody;
        public float WorstBarrel;

        public void Reset()
        {
            Shots = Direct = Hits = Kills = Held = Aimed = Spared = Refused = Pistol = Shotgun = WrongGun = Both = Aside = Reloads = WhileLoading = 0;
            WorstBody = WorstBarrel = 0f;
        }

        public override string ToString() => FormattableString.Invariant($"{Shots} shots ({Direct} without an action of the game, gun on the target {Aimed} times, at worst body {WorstBody:0} and gun {WorstBarrel:0} degrees off), {Hits} hits, {Kills} kills, {Held} shots held back for a friend, pistol {Pistol}, shotgun {Shotgun}, reloaded {Reloads} times, stepped aside {Aside} times");
    }

    private sealed class Enemy
    {
        public VailActor Actor;
        public float Distance;
        public int Round;
        public float BlockedSince = -1f;
        public float ChosenAt;
        public float FirstChosenAt = -1f;
        public bool ShotAt;
        public bool OnlyHead; // The rest of him is behind something.
        public Transform Head;
        public Transform Chest;
        public bool PartsKnown;
    }

    /// <summary>An action of the game in which she raises a gun, aims and fires.</summary>
    private sealed class Action
    {
        public Group Group;
        public Thought Thought;
        public int Gun;
        public readonly List<Condition> Stops = new();
        public string Name;
        public int Tries;
        public bool Works;
    }

    private static Enemy _target;
    private static VailActor _her;
    private static float _shotAt = float.NegativeInfinity;
    private static float _triedAt = float.NegativeInfinity; // Also when she held the shot back.
    private static VailActor _shotVictim;
    private static string _blocker = "";
    private static bool _testBody;
    private static bool _firing;
    private static Action _running;

    private readonly Dictionary<int, Enemy> _enemies = new();
    private readonly List<Action> _actions = new();
    private float _nextLook;
    private float _startedAt = float.NegativeInfinity;
    private float _aimingSince = -1f;
    private float _nextBackUp;
    private float _nextAside;
    private bool _walks; // To a place chosen here.
    private float _friendSince = -1f;
    private float _nextWhy;
    private float _backUntil;
    private float _lastEnemy;
    private bool _ourCombat;
    private Priority _priority;
    private readonly List<(Group Group, Priority Priority)> _muted = new();
    private float _nextSpared;
    private int _round;
    private int _raised; // The gun she holds up.
    private float _raisedAt;
    private bool _mayFire;
    private float _liking;
    private static int _aimPistol;
    private static int _firePistol;
    private static int _aimShotgun;
    private static int _fireShotgun;

    /// <summary>For tests: the time between her shots.</summary>
    public static ShotPace Pace { get; } = new();

    /// <summary>What is in her guns.</summary>
    public static Magazines Magazines { get; } = new();
    public static Counts Count { get; } = new();
    public static string Seen { get; private set; } = "sees no enemy";

    /// <summary>Goes through a whole fight with whoever is near, without doing anything to them: the first time of each step is slow.</summary>
    public void Warm()
    {
        VailActor somebody = null;
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor != null && (somebody == null || IsEnemy(actor)))
                somebody = actor;
        }

        if (somebody == null)
            return;
        var place = somebody.transform.position;
        var enemy = new Enemy { Actor = somebody };
        _her = somebody;
        _target = enemy;
        FindActions(somebody);
        Look(somebody);
        _enemies[somebody.UniqueId] = enemy;
        Choose(somebody, place, 0f);
        FindParts(enemy);
        _ = FreeLine(somebody.GetEyePosition(), AimPoint(enemy, true) + Vector3.up * 3f, somebody, 1);
        _ = FreeLine(place + Vector3.up * 30f, place, somebody, -1);
        _ = FriendInLine(place, place + Vector3.up * 5f);
        _ = Sees(enemy, somebody.GetEyePosition(), 1) | NearPlayers(place) | CanShootAt(somebody, place);
        _ = WeaponOf(somebody, VirginiaRules.Pistol, out _);
        _ = somebody.GetComponentInChildren<RangedWeapon>(true);
        _ = somebody.IsArmed();
        _ = somebody.GetComponent<Collider>();
        _ = somebody.GetComponentInParent<VailActor>();
        _ = somebody.ActorStimuli?.Cast<IStimuli>();
        _ = somebody.ActorStimuli?.TryCast<PlayerStimuli>();
        _ = Off(somebody.transform.forward, Vector3.right) + Vector3.SignedAngle(Vector3.forward, Vector3.right, Vector3.up);
        _ = Nearest(place);
        _ = Count.ToString();
        _ = somebody._activeThought?.Pointer;
        _ = (somebody.GetActiveGroup()?._name, Priority.VeryHigh, Virginia.Trust(somebody), Virginia.LikingOf(somebody), somebody._controller?.HasStateSet(State.Combat));
        _ = UnityEngine.Random.insideUnitSphere * UnityEngine.Random.value;
        _ = AiUtilities.GetClosestNavMeshPoint(place, somebody.GetNavGraphMask(), 2f, out _, false);
        _ = Describe(somebody);
        Leave();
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
        StayHere();
        End();
        Lower();
        MayShoot();
        _enemies.Clear();
        _actions.Clear();
        _target = null;
        _her = null;
        _ourCombat = false;
        _aimingSince = -1f;
        Seen = "sees no enemy";
    }

    public static string Carries(VailActor her) => $"pistol {her.IsEquipped(VirginiaRules.Pistol)}, shotgun {her.IsEquipped(VirginiaRules.Shotgun)}";

    public string Describe(VailActor her) => $"{Carries(her)}, actions to shoot: {(_actions.Count == 0 ? "none known" : string.Join(", ", _actions.Select(a => a.Name)))}";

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
            _nextLook = now + (_target != null || _raised != 0 ? LookInFight : LookEvery);
            _liking = Virginia.Liking;
            Look(her);
        }

        Explain(her, now);
        var state = her.GetState()?._name ?? "";
        if (walking || Virginia.Falls.Weak || !her.IsArmed() || state is not ("World" or "Combat" or "LeaveCombat" or "Stalking"))
        {
            // The way to a player on the ground is not ours to end.
            if (walking)
                _walks = false;
            StayHere();
            _target = null;
            _aimingSince = -1f;
            End();
            Lower();
            Seen = $"{_enemies.Count} enemies near, does not fight ({(walking ? "on her way" : Virginia.Falls.Weak ? "weak" : !her.IsArmed() ? "no gun" : state)})";
            return;
        }

        if (VirginiaOrder.Holds)
        {
            Lower();
            StayHere();
            HoldFire(her, downed, state, now);
            return;
        }

        MayShoot();
        Choose(her, downed, now);
        if (Magazines.IsLoading(now))
        {
            // She has no movement of her own for it in the game: she lowers the gun, and keeps looking at the enemy.
            End();
            Lower();
            Hold(her, now);
            if (_target != null)
                (_lastEnemy, _aimingSince) = (now, _aimingSince < 0f ? now : _aimingSince);
            Seen = $"{_enemies.Count} enemies near, reloads";
            return;
        }

        if (_target == null)
        {
            StayHere();
            End();
            // The next one may come at once.
            if (now - _lastEnemy > LowersAfter)
                Lower();
            else
                Arm(her, _raised, false, now);
            Seen = $"{_enemies.Count} enemies near, none to shoot at";
            if (now - _lastEnemy > LoadsWhenCalm)
                Magazines.Fill();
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
        if (now < _backUntil)
        {
            Arm(her, gun, false, now);
            return;
        }

        // With the shotgun she lets them come.
        if (downed == null && distance < TooClose && gun != VirginiaRules.Shotgun && now >= _nextBackUp && StepBack(her, victim, now))
            return;

        FindParts(_target);
        var weapon = WeaponOf(her, gun, out var held);
        if (weapon == null || !Sees(_target, her.GetEyePosition(), weapon.GetHitMask()))
        {
            Seen += weapon == null ? ", without a gun in her hand" : $", behind {_blocker}";
            if (_target.BlockedSince < 0f)
                _target.BlockedSince = now;
            End();
            Arm(her, gun, false, now);
            _aimingSince = -1f;
            if (weapon != null && downed == null && now - _target.BlockedSince >= BlockedTooLong)
                StepAside(her, _target, weapon.GetHitMask(), true, now);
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

        // The gun is up while she turns, and fires once she faces the enemy. How soon depends on how much she likes the players.
        var ready = Ready(gun);
        var off = Off(her.transform.forward, victim.transform.position - her.transform.position);
        var friend = FriendInLine(weapon.transform.position, AimPoint(_target, _target.OnlyHead));
        Arm(her, gun, off < PointsAt && !friend, now);
        if (friend)
        {
            // Not even begun: the shot would be held back.
            Seen += ", a friend is in the line";
            if (_friendSince < 0f)
                _friendSince = now;
            if (downed == null && now - _friendSince >= RaiseTime)
                StepAside(her, _target, weapon.GetHitMask(), false, now);
            return;
        }

        _friendSince = -1f;
        StayHere();
        if (_running == null && now - _aimingSince < TurnTime && off > FacesAt)
            return;
        Shoot(her, victim, gun, held, ready, now);
    }

    /// <summary>When she may fire next.</summary>
    private float Ready(int gun)
    {
        var trust = _liking;
        var ready = _shotAt + VirginiaRules.ShotWait(gun == VirginiaRules.Shotgun, trust);
        return _target.ShotAt ? ready : Math.Max(ready, _target.FirstChosenAt + VirginiaRules.TargetWait(trust));
    }

    /// <summary>
    /// Holds the gun up and lets the game's own animation fire it: as long as "fire" is on, it begins again after every shot.
    /// The pistol is in her third arm, the shotgun in the other two. Again in every frame, because the action switches it off when it ends.
    /// </summary>
    private void Arm(VailActor her, int gun, bool fire, float now)
    {
        if (gun == 0)
            return;
        if (gun != _raised)
            (_raised, _raisedAt) = (gun, now);
        _mayFire = fire;
        Hold(her, now);
    }

    private void Hold(VailActor her, float now)
    {
        var loads = Magazines.IsLoading(now);
        if ((_raised == 0 && !loads) || her.GetAnimator() is not { } animator || animator == null)
            return;
        var fire = _mayFire && _target?.Actor != null && !_target.Actor.IsDead() && now - _raisedAt >= RaiseTime && now >= Ready(_raised);
        Set(animator, loads ? 0 : _raised, fire && !loads);
    }

    /// <summary>She falls: nothing in her hands is raised any more.</summary>
    public void GoDown()
    {
        StayHere();
        End();
        Lower();
        _target = null;
        _aimingSince = -1f;
    }

    private void Set(Animator animator, int gun, bool fire)
    {
        var (pistol, shotgun) = (gun == VirginiaRules.Pistol, gun == VirginiaRules.Shotgun);
        animator.SetBool(_aimPistol, pistol);
        animator.SetBool(_firePistol, pistol && fire);
        animator.SetBool(_aimShotgun, shotgun);
        animator.SetBool(_fireShotgun, shotgun && fire);
    }

    private void Lower()
    {
        if (_raised == 0)
            return;
        (_raised, _mayFire) = (0, false);
        if (_her != null && _her.GetAnimator() is { } animator && animator != null)
            Set(animator, 0, false);
    }

    /// <summary>
    /// She was told not to shoot. Her own mind would still raise the gun, so its actions to shoot are switched off as the game does it.
    /// Everything else stays: she follows, guards a player on the ground and runs from danger.
    /// </summary>
    private void HoldFire(VailActor her, Vector3? downed, string state, float now)
    {
        if (_muted.Count == 0)
        {
            var raised = IsRunning(her);
            End();
            foreach (var action in _actions)
            {
                if (_muted.Any(m => m.Group.Pointer == action.Group.Pointer))
                    continue;
                _muted.Add((action.Group, action.Group._priorityValue));
                action.Group._priorityValue = Priority.Ignored;
            }

            if (raised)
                her.InterruptCurrentAction(InterruptReason.Unknown);
            Orders.Told(her, "virginia", "hold fire");
        }

        if (_ourCombat)
        {
            _ourCombat = false;
            if (state == "Combat")
                her.SetCurrentState(State.World, false);
        }

        Choose(her, downed, now);
        if (_target != null && now >= _nextSpared)
        {
            _nextSpared = now + 1f;
            Count.Spared++;
        }

        Seen = $"{_enemies.Count} enemies near, holds her fire";
        // Without a target she does not turn to anybody.
        _target = null;
        _aimingSince = -1f;
    }

    private void MayShoot()
    {
        foreach (var (group, priority) in _muted)
            group._priorityValue = priority;
        _muted.Clear();
    }

    /// <summary>She needs every frame: she has an enemy, a raised gun or reloads.</summary>
    public bool IsBusy => _raised != 0 || _target != null || _running != null || Magazines.IsLoading(Time.realtimeSinceStartup);

    /// <summary>
    /// Every frame. The animation only bends her upper body, and the game turns the rest too slowly for an enemy at her side.
    /// </summary>
    public void Turn(float delta, float now)
    {
        if (_her == null)
            return;
        if (!VirginiaOrder.Holds)
            Hold(_her, now);
        var victim = _target?.Actor;
        if (victim == null || _aimingSince < 0f || _her._moveState == null)
            return;
        var ahead = Flat(victim.transform.position - _her.transform.position);
        if (ahead.sqrMagnitude < 0.01f)
            return;
        var off = Vector3.SignedAngle(Flat(_her.transform.forward), ahead, Vector3.up);
        if (Math.Abs(off) > 3f)
            _her._moveState.AddYaw(Math.Clamp(off, -TurnsPerSecond * delta, TurnsPerSecond * delta));
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    /// <summary>Degrees between two directions, seen from above.</summary>
    private static float Off(Vector3 direction, Vector3 wanted) => Vector3.Angle(Flat(direction), Flat(wanted));

    private void Shoot(VailActor her, VailActor victim, int gun, GameObject held, float ready, float now)
    {
        if (_running != null)
        {
            var active = IsRunning(her);
            var fired = _triedAt >= _startedAt;
            if (active && now - _startedAt < (fired ? WholeTime : AimTime))
            {
                PointAt(her, victim);
                return;
            }

            if (!fired)
            {
                _running.Tries++;
                Virginia.Note(FormattableString.Invariant($"\"{_running.Name}\" led to no shot in {now - _startedAt:0.0} s, now {(active ? "still at it" : $"\"{her.GetActiveGroup()?._name}\"")}"));
            }

            End();
        }

        if (now - _startedAt < StartsAgain || now < ready - AimsBefore)
            return;
        Action action = null;
        foreach (var next in _actions)
        {
            if (next.Gun != gun || (!next.Works && next.Tries >= MostTries))
                continue;
            if (action == null || (next.Works && !action.Works) || (next.Works == action.Works && next.Tries < action.Tries))
                action = next;
        }

        var stimuli = victim.ActorStimuli;
        if (action != null && stimuli != null)
        {
            // What her own mind does when it chooses to shoot, but at our moment and at our enemy.
            Begin(action, now);
            Orders.Told(her, "virginia", $"{action.Name} at {victim.TypeId} {victim.UniqueId}");
            her.PerformAction(action.Group, stimuli.Cast<IStimuli>(), action.Thought, false);
            Virginia.Note($"starts \"{action.Name}\" at {victim.TypeId} {victim.UniqueId}, {(IsRunning(her) ? "running" : "NOT running")}");
            return;
        }

        if (now - _aimingSince < DirectAfter || now - _shotAt < DirectAfter || now < ready)
            return;
        // Nothing of the game leads to a shot. Better a stiff one than none.
        PointAt(her, victim);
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

    private static bool IsRunning(VailActor her) => _running != null && her._activeThought != null && her._activeThought.Pointer == _running.Thought.Pointer;

    /// <summary>She would rather run away in the middle of it: neither fear nor a condition of the action may end it now.</summary>
    private void Begin(Action action, float now)
    {
        _running = action;
        _startedAt = now;
        _priority = action.Group._priorityValue;
        action.Group._priorityValue = Priority.VeryHigh;
        foreach (var condition in action.Stops)
            condition._interruptsAction = false;
    }

    /// <summary>Her mind is as in the game again.</summary>
    private void End()
    {
        if (_running == null)
            return;
        _running.Group._priorityValue = _priority;
        foreach (var condition in _running.Stops)
            condition._interruptsAction = true;
        _priority = null;
        _running = null;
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
        End();
        Virginia.Note("steps back");
        Virginia.Walk(her, place, Runs, 0.5f);
        return _walks = true;
    }

    /// <summary>To the nearest place from where nothing and nobody is in the way. She stops there as soon as she can shoot.</summary>
    private void StepAside(VailActor her, Enemy enemy, int mask, bool closer, float now)
    {
        if (now < _nextAside)
            return;
        _nextAside = now + AsideEvery;
        var here = her.transform.position;
        var eye = her.GetEyePosition() - here;
        var victim = enemy.Actor.transform.position;
        var ahead = Flat(victim - here);
        if (ahead.sqrMagnitude < 0.01f)
            return;
        foreach (var (angle, far) in VirginiaRules.Aside)
        {
            var wanted = here + Quaternion.Euler(0f, angle, 0f) * ahead.normalized * far;
            var place = AiUtilities.GetClosestNavMeshPoint(wanted, her.GetNavGraphMask(), 1.5f, out var walkable, false);
            if (!walkable || Vector3.Distance(place, victim) < CloseTo || !NearPlayers(place) || !Sees(enemy, place + eye, mask) || FriendInLine(place + eye, AimPoint(enemy, enemy.OnlyHead)))
                continue;
            Go(her, place, "steps aside");
            return;
        }

        // Behind a hill or a wood: towards him, but not into his arms.
        var goal = here + ahead.normalized * ComesCloser;
        if (!closer || ahead.magnitude < ComesCloser + CloseTo || !NearPlayers(goal))
            return;
        goal = AiUtilities.GetClosestNavMeshPoint(goal, her.GetNavGraphMask(), 3f, out var way, false);
        if (way)
            Go(her, goal, "comes closer");
    }

    private void Go(VailActor her, Vector3 place, string why)
    {
        End();
        Count.Aside++;
        Virginia.Note(FormattableString.Invariant($"{why}, {Vector3.Distance(place, her.transform.position):0} m"));
        Virginia.Walk(her, place, Runs, 0.5f);
        _walks = true;
    }

    /// <summary>She can shoot from here, or needs not any more. Otherwise she would go on to the old place after the shot.</summary>
    private void StayHere()
    {
        if (_walks && _her != null)
            Walks.End(_her.Pointer);
        _walks = false;
    }

    private static bool NearPlayers(Vector3 place) => Virginia.Players.Any(p => Vector3.Distance(p.Position, place) < FromPlayers);

    /// <summary>Some of him is in sight. Behind a log or in a hollow that may be the head alone.</summary>
    private static bool Sees(Enemy enemy, Vector3 eye, int mask)
    {
        FindParts(enemy);
        enemy.OnlyHead = false;
        if (FreeLine(eye, AimPoint(enemy, false), enemy.Actor, mask))
            return true;
        return enemy.OnlyHead = enemy.Head != null && FreeLine(eye, AimPoint(enemy, true), enemy.Actor, mask);
    }

    /// <summary>For tests: from where she stands nothing is between her and this place.</summary>
    public static bool CanShootAt(VailActor her, Vector3 place)
    {
        var weapon = WeaponOf(her, VirginiaRules.Pistol, out _) ?? WeaponOf(her, VirginiaRules.Shotgun, out _);
        var eye = her.GetEyePosition();
        var chest = place + Vector3.up * 1.2f;
        return weapon != null && !Physics.Linecast(eye + (chest - eye).normalized * 0.6f, chest, weapon.GetHitMask()) && !FriendInLine(eye, chest);
    }

    /// <summary>For tests: she does not aim at heads, so that one enemy takes several shots.</summary>
    public static bool TestBody { set => _testBody = value; }

    /// <summary>For tests: why there is no shot although somebody is there.</summary>
    private void Explain(VailActor her, float now)
    {
        if (!Virginia.Watching || now < _nextWhy || _enemies.Count == 0 || now - _shotAt < 2f)
            return;
        _nextWhy = now + 2f;
        Virginia.Note($"no shot: {Seen}, state {her.GetState()?._name}, does \"{her.GetActiveGroup()?._name}\"");
    }

    // ---- enemies ----

    private static bool IsEnemy(VailActor actor) => actor.ClassId is VailActorClassId.Cannibal or VailActorClassId.Creepy && !actor.IsDead() && !Peace.IsCalm(actor);

    private void Look(VailActor her)
    {
        var position = her.transform.position;
        _round++;
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || !IsEnemy(actor) || (int)actor.AreaMask != (int)her.AreaMask)
                continue;
            var distance = Vector3.Distance(actor.transform.position, position);
            if (distance >= VirginiaRules.SeesAt)
                continue;
            var id = actor.UniqueId;
            if (!_enemies.TryGetValue(id, out var enemy) || enemy.Actor == null || enemy.Actor.Pointer != actor.Pointer)
                _enemies[id] = enemy = new Enemy { Actor = actor };
            enemy.Distance = distance;
            enemy.Round = _round;
        }

        foreach (var (id, enemy) in _enemies)
        {
            if (enemy.Round != _round)
                _enemies.Remove(id);
            else if (enemy.BlockedSince >= 0f && enemy != _target && WeaponOf(her, VirginiaRules.Gun(her.IsEquipped(VirginiaRules.Pistol), her.IsEquipped(VirginiaRules.Shotgun), enemy.Distance), out _) is { } weapon && Sees(enemy, her.GetEyePosition(), weapon.GetHitMask()))
                enemy.BlockedSince = -1f;
        }

        while (_enemies.Count > MostEnemies)
        {
            var (farthest, most) = (0, -1f);
            foreach (var (id, enemy) in _enemies)
            {
                if (enemy.Distance > most)
                    (farthest, most) = (id, enemy.Distance);
            }

            _enemies.Remove(farthest);
        }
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
        {
            _aimingSince = -1f;
            if (best != null)
            {
                best.ChosenAt = now;
                if (best.FirstChosenAt < 0f)
                    best.FirstChosenAt = now;
            }
        }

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
        if (actor == null && Virginia.Watching)
            _blocker = hit.collider.name;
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
    public static bool Aim(RangedWeapon weapon, ref Vector3 targetPos, ref Vector3 targetVel, Vector3 forwardDir)
    {
        if (_her == null || weapon.GetComponentInParent<VailActor>() is not { } holder || holder.Pointer != _her.Pointer)
            return true;
        if (VirginiaOrder.Holds)
        {
            Count.Refused++;
            return false;
        }

        if (Magazines.IsLoading(Time.realtimeSinceStartup))
        {
            Count.WhileLoading++;
            return false;
        }

        var muzzle = weapon.GetProjectileTransform();
        var from = muzzle == null ? weapon.transform.position : muzzle.position;
        var target = _target;
        if (target?.Actor != null && !target.Actor.IsDead())
        {
            FindParts(target);
            var distance = Vector3.Distance(target.Actor.transform.position, from);
            var trust = Virginia.Trust(_her);
            targetPos = AimPoint(target, !_testBody && (target.OnlyHead || UnityEngine.Random.value < VirginiaRules.HeadChance(trust, distance))) +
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
            _triedAt = Time.realtimeSinceStartup;
            return false;
        }

        _shotAt = _triedAt = Time.realtimeSinceStartup;
        _shotVictim = target?.Actor;
        Count.Shots++;
        if (target != null)
            target.ShotAt = true;
        var shotgun = IsShotgun(weapon);
        CountGun(shotgun, target);
        if (Magazines.Shot(shotgun, _shotAt))
        {
            Count.Reloads++;
            Pace.Break();
            Virginia.Note(FormattableString.Invariant($"reloads for {Magazines.LoadTime(shotgun):0.0} s"));
        }

        if (_firing)
            Count.Direct++;
        else if (_running != null && !_running.Works)
            _running.Works = true;
        // Does it look right? The bullet flies to the target anyway. Seen from above: her body, and the line from the grip to the muzzle.
        var wanted = targetPos - _her.transform.position;
        var body = Off(_her.transform.forward, wanted);
        var barrel = muzzle == null ? 180f : Off(muzzle.position - weapon.transform.position, wanted);
        Count.WorstBody = Math.Max(Count.WorstBody, body);
        Count.WorstBarrel = Math.Max(Count.WorstBarrel, barrel);
        if (body < PointsAt && barrel < BarrelAt)
            Count.Aimed++;
        if (Virginia.Watching && muzzle != null)
        {
            var way = targetPos - from;
            Virginia.Note(FormattableString.Invariant($"off the target: body {body:0}, barrel {barrel:0} ({(muzzle.position - weapon.transform.position).magnitude:0.00} m long), the game's own direction {Vector3.Angle(forwardDir, way):0}, muzzle forward {Vector3.Angle(muzzle.forward, way):0} up {Vector3.Angle(muzzle.up, way):0} right {Vector3.Angle(muzzle.right, way):0}, gun forward {Vector3.Angle(weapon.transform.forward, way):0} up {Vector3.Angle(weapon.transform.up, way):0} right {Vector3.Angle(weapon.transform.right, way):0}, arms turned {_her._aimYaw:0} raised {_her._aimPitch:0}"));
        }

        Virginia.Note($"shoots at {(_shotVictim == null ? "her own choice" : $"{_shotVictim.TypeId} {_shotVictim.UniqueId}")}, {(_firing ? "directly" : $"action \"{_her.GetActiveGroup()?._name}\"")}");
        return true;
    }

    private static bool IsShotgun(RangedWeapon weapon) =>
        WeaponOf(_her, VirginiaRules.Shotgun, out _) is { } gun && gun != null && gun.Pointer == weapon.Pointer;

    /// <summary>For tests: which gun, and how long after the shot before.</summary>
    private static void CountGun(bool shotgun, Enemy target)
    {
        if (shotgun)
            Count.Shotgun++;
        else
            Count.Pistol++;
        if (_her.GetAnimator() is { } animator && animator != null && animator.GetBool(shotgun ? _aimPistol : _aimShotgun))
            Count.Both++;
        if (target?.Actor == null)
            return;
        var away = Vector3.Distance(target.Actor.transform.position, _her.transform.position);
        if (_her.IsEquipped(VirginiaRules.Pistol) && _her.IsEquipped(VirginiaRules.Shotgun) && VirginiaRules.IsWrongGun(shotgun, away))
            Count.WrongGun++;
        var gap = Pace.Shot(_shotAt, target.Actor.UniqueId, target.ChosenAt, shotgun);
        Virginia.Note(FormattableString.Invariant($"{(shotgun ? "shotgun" : "pistol")}, {away:0} m, {gap}"));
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
        _aimPistol = Animator.StringToHash("AimWeaponB");
        _firePistol = Animator.StringToHash("FireWeaponB");
        _aimShotgun = Animator.StringToHash("aimWeapon");
        _fireShotgun = Animator.StringToHash("fireWeapon");
        foreach (var (group, thoughts) in GroupsOf(her, State.Combat))
        {
            for (var i = 0; i < thoughts.Count; i++)
            {
                var gun = VirginiaRules.GunOf(thoughts[i]);
                if (gun == 0)
                    continue;
                var thought = group._thoughts[i];
                var action = new Action { Group = group, Thought = thought, Gun = gun, Name = $"{group._name}: {thoughts[i]}" };
                if (thought._conditions != null)
                {
                    foreach (var condition in thought._conditions)
                    {
                        if (condition != null && condition._interruptsAction)
                            action.Stops.Add(condition);
                    }
                }

                _actions.Add(action);
            }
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

        var fight = new VirginiaFight();
        fight.FindActions(her);
        foreach (var action in fight._actions)
        {
            var conditions = new List<string>();
            foreach (var list in new[] { action.Thought._conditions, action.Group._conditionSet?._conditions })
            {
                if (list == null)
                    continue;
                foreach (var condition in list)
                    conditions.Add(FormattableString.Invariant($"{condition._conditionType} of {condition._targetType} {condition._operator} {condition._value:0.##} {condition._relatedStatOrTraitId}{(condition._interruptsAction ? " (ends it)" : "")}"));
            }

            CoreLog.Info(FormattableString.Invariant($"virginia action: {action.Name}, gun {action.Gun}, priority {action.Group._priorityValue?._id}, up to {action.Thought._maxDistance:0} m, target {action.Thought._stimuliTargetId}: {string.Join("; ", conditions)}"));
        }

        return $"{(shooting > 0 ? "PASS" : "FAIL")} {shooting} actions of the game sound like shooting, all are in core.log as \"virginia group\"";
    }
}
