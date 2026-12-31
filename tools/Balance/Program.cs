// Plays many small fights with the mod's own rules (Tactics, TribeRules, GunRules, VirginiaRules) to compare 1, 2, 3 and 4 players.
// It is a model, not the game: how well players aim and how hard blows are is guessed (the lines "guess"). Only compare rows with each other.
//   dotnet run -c Release --project tools/Balance [fights per row] [virginia]
using ExpandedCore;

var fights = args.Length > 0 ? int.Parse(args[0]) : 200;
var friends = args.Contains("virginia");
Console.WriteLine("kit      group             players come | won %  health lost each  falls each  seconds  killed %  fled %");
foreach (var (kit, armour) in new[] { (Kit.Axe, 0.1f), (Kit.Pistol, 0.4f), (Kit.Ak, 0.8f) })
foreach (var (name, size, big, mood) in new[] { ("party", 5, 0, (0f, 0f)), ("big party", 7, 3, (0f, 0f)), ("party, hated", 5, 0, (80f, 80f)) })
for (var players = 1; players <= 4; players++)
{
    var come = Rules.Raid(size, players, mood);
    var all = Enumerable.Range(0, fights).Select(i => new Fight(new Random(i * 7919 + players), players, come, big * come / size, kit, armour, friends, mood).Run()).ToList();
    Console.WriteLine(FormattableString.Invariant($"{kit,-8} {name,-18} {players,6} {come,4} | {all.Average(r => r.Won ? 100 : 0),5:0} {all.Average(r => r.Lost),17:0} {all.Average(r => r.Falls),11:0.00} {all.Average(r => r.Seconds),8:0} {all.Average(r => r.Killed) * 100 / come,9:0} {all.Average(r => r.Fled) * 100 / come,7:0}"));
}

public enum Kit { Axe, Pistol, Ak }

public static class Rules
{
    public static int Raid(int size, int players, (float Fear, float Hatred) mood) => TribeRules.RaidSize(size, players, mood.Fear, mood.Hatred);

    public static float ScaredByKill(float nerves, bool rallied, int players) => TribeRules.ScaredByKill(nerves, rallied, false, players);
}

public readonly record struct Result(bool Won, float Lost, float Falls, float Seconds, int Killed, int Fled);

public sealed class Fight
{
    private const float Step = 0.1f;
    private const float Runs = 5.5f, Circles = 7f;
    private const float Blow = 14f, BigBlow = 24f, Lands = 0.5f; // guess: health a blow costs, how many are not dodged or blocked.
    private const float BetweenBlows = 3.1f; // Measured: 58 blows a minute from three attackers at once.

    private sealed class Him
    {
        public int Id, Target; public float X, Z, Health = 1f, Fear, Nerves, Since, NextBlow; public bool Big, Dead, Gone, Rolled; public Role Role;
        public bool Up => !Dead && !Gone;
    }

    private sealed class You
    {
        public int Id, Rounds, Aim; public float X, Z, Health = 100f, Lost, DownAt = -1f, NextShot, Ready, Help; public int Falls; public bool Gone;
        public bool Up => !Gone && DownAt < 0f;
    }

    private readonly Random _random; private readonly Kit _kit; private readonly float _armour; private readonly int _count; private readonly bool _virginia;
    private readonly List<Him> _them = new(); private readonly List<You> _us = new();

    public Fight(Random random, int players, int come, int big, Kit kit, float armour, bool friends, (float Fear, float Hatred) mood)
    {
        (_random, _kit, _armour, _count, _virginia) = (random, kit, armour, players, friends);
        for (var i = 0; i < players; i++)
            _us.Add(new You { Id = i + 1, X = 5f * (i % 2), Z = 5f * (i / 2), Rounds = Magazine });
        var from = Next(0f, 6.28f);
        for (var i = 0; i < come; i++)
        {
            var him = new Him { Id = i + 1, X = 30f * MathF.Sin(from) + Next(-5, 5), Z = 30f * MathF.Cos(from) + Next(-5, 5), Big = i < big };
            him.Nerves = TribeRules.Nerves(him.Big, Next(20f, 80f));
            _them.Add(him);
        }

        foreach (var him in _them)
            him.Fear = Math.Min(100f, Next(5f, 20f) + TribeRules.ScaredByStories(mood.Fear, mood.Hatred, him.Nerves) + TribeRules.ScaredByArmour(armour, him.Nerves, Rallied(him)));
    }

    private int Magazine => _kit switch { Kit.Pistol => 12, Kit.Ak => AkRules.Magazine, _ => int.MaxValue };
    private float Next(float from, float to) => from + (to - from) * (float)_random.NextDouble();
    private bool Rallied(Him him) => !him.Big && _them.Any(o => o.Big && o.Up && Far(o, him.X, him.Z) < 20f);
    private static float Far(Him him, float x, float z) => Tactics.Distance(him.X, him.Z, x, z);

    public Result Run()
    {
        var time = 0f;
        for (var tick = 0; time < 240f && _us.Any(u => u.Up) && _them.Any(h => h.Up); tick++, time += Step)
        {
            if (tick % 5 == 0)
                Plan();
            foreach (var him in _them.Where(h => h.Up))
                Moves(him, time);
            foreach (var you in _us.Where(u => !u.Gone))
                Plays(you, time);
            if (_virginia)
                Shoots(time);
        }

        return new Result(_us.Any(u => u.Up), _us.Average(u => u.Lost), (float)_us.Average(u => u.Falls), time, _them.Count(h => h.Dead), _them.Count(h => h.Gone));
    }

    private void Plan()
    {
        var foes = _us.Where(u => !u.Gone).Select(u => { var at = _them.Find(h => h.Id == u.Aim && h.Up); return new Foe(u.Id, u.X, u.Z, !u.Up, true, (at?.X ?? 1f) - u.X, (at?.Z ?? 0f) - u.Z); }).ToList();
        var standing = Math.Max(1, _us.Count(u => u.Up));
        foreach (var him in _them.Where(h => h.Up && !h.Rolled && h.Health < Tactics.RetreatBelow(Cunning.Smart)))
        {
            if (_them.Count(h => h.Up && h.Role == Role.Retreat) >= Tactics.RetreatingAtOnce(standing))
                break;
            him.Rolled = true;
            if (Next(0f, 1f) < Tactics.RetreatChance(Cunning.Smart))
                (him.Role, him.Since) = (Role.Retreat, 0f);
        }

        var orders = Tactics.Plan(_them.Where(h => h.Up).Select(h => new Fighter(h.Id, h.X, h.Z, h.Target, h.Role, h.Since, h.Fear > 70f)).ToList(), foes, Cunning.Smart);
        foreach (var him in _them.Where(h => h.Up && h.Role != Role.Retreat))
        {
            var order = orders[him.Id];
            (him.Since, him.Role, him.Target) = (order.Role == him.Role ? him.Since : 0f, order.Role, order.Target);
        }
    }

    private void Moves(Him him, float time)
    {
        him.Since += Step;
        him.Fear = Math.Max(0f, him.Fear - 0.2f * Step);
        if (him.Fear >= 90f)
        {
            Walk(him, 0f, 0f, -Runs);
            him.Gone = Far(him, 0f, 0f) > 45f;
            return;
        }

        if (him.Role == Role.Retreat)
        {
            Walk(him, 0f, 0f, -Runs);
            if (Far(him, 0f, 0f) < 30f)
                return;
            if (_them.Any(h => h != him && h.Up && h.Role is Role.Attack or Role.Flank or Role.Distract))
                (him.Role, him.Since, him.Fear) = (Role.Return, 0f, Math.Min(him.Fear, 25f));
            else
                him.Gone = true;
            return;
        }

        if (_us.Find(u => u.Id == him.Target && !u.Gone) is not { } you)
            return;
        var far = Far(him, you.X, you.Z);
        var attacks = him.Role is Role.Attack or Role.Return;
        if (attacks ? far > 2f : far > Circles + 1f)
            Walk(him, you.X, you.Z, Runs);
        else if (!attacks && far < Circles - 1f)
            Walk(him, you.X, you.Z, -Runs * 0.6f);
        if (!attacks || far > 2.4f || time < him.NextBlow || !you.Up)
            return;
        him.NextBlow = time + BetweenBlows * Next(0.7f, 1.3f);
        if (Next(0f, 1f) > Lands)
            return;
        var hurt = (him.Big ? BigBlow : Blow) * (1f - 0.6f * _armour);
        you.Health -= hurt;
        you.Lost += hurt;
        you.Ready = Math.Max(you.Ready, time + 0.5f);
        if (you.Health <= 0f)
            (you.DownAt, you.Falls) = (time, you.Falls + 1);
    }

    private static void Walk(Him him, float x, float z, float speed)
    {
        var far = Math.Max(0.1f, Far(him, x, z));
        (him.X, him.Z) = (him.X + (x - him.X) / far * speed * Step, him.Z + (z - him.Z) / far * speed * Step);
    }

    private void Plays(You you, float time)
    {
        if (!you.Up)
        {
            you.Gone = time - you.DownAt > 120f; // Twice the game's time, as the mod has it.
            var helper = _us.Any(u => u.Up && !_them.Any(h => h.Up && h.Target == u.Id && h.Role == Role.Attack && Far(h, u.X, u.Z) < 6f));
            you.Help = helper ? you.Help + Step : 0f;
            if (you.Help >= 7f) // The way there and helping up.
                (you.DownAt, you.Health, you.Help) = (-1f, 40f, 0f);
            return;
        }

        if (time < you.Ready || time < you.NextShot)
            return;
        var reach = _kit == Kit.Axe ? 2.8f : _kit == Kit.Pistol ? 22f : 35f;
        var at = _them.Where(h => h.Up).OrderBy(h => Far(h, you.X, you.Z) - (h.Id == you.Aim ? 3f : 0f) - (h.Target == you.Id ? 4f : 0f)).FirstOrDefault();
        if (at == null || Far(at, you.X, you.Z) > reach)
            return;
        if (at.Id != you.Aim)
        {
            (you.Aim, you.Ready) = (at.Id, time + 0.6f); // guess
            return;
        }

        var far = Far(at, you.X, you.Z);
        var (gun, pause, hits, head) = _kit switch // guess: how fast, how often they hit, how many of the hits are heads.
        {
            Kit.Axe => (Gun.None, 1.1f, 0.75f, 0f),
            Kit.Pistol => (Gun.Bullet, 0.55f, 0.7f - 0.012f * far, 0.2f),
            _ => (Gun.Assault, 0.2f, 0.5f - 0.006f * far, 0.15f),
        };
        you.NextShot = time + pause;
        if (--you.Rounds <= 0)
            (you.Rounds, you.Ready) = (Magazine, time + 2.7f);
        if (Next(0f, 1f) > hits)
            return;
        var share = gun == Gun.None ? (at.Big ? 0.17f : 0.34f) : GunRules.Share(gun, Next(0f, 1f) < head ? Zone.Head : Zone.Body, at.Big ? Victim.BigCannibal : Victim.Cannibal, false, far);
        Hit(at, share);
    }

    private void Hit(Him at, float share)
    {
        at.Health -= share;
        if (at.Health > 0f)
            return;
        at.Dead = true;
        var players = _us.Count(u => !u.Gone);
        foreach (var him in _them.Where(h => h.Up && Far(h, at.X, at.Z) < TribeRules.Witnesses))
            him.Fear = Math.Min(100f, him.Fear + Rules.ScaredByKill(him.Nerves, Rallied(him), players));
    }

    private readonly Magazines _hers = new();
    private float _herNext;
    private int _herAim;

    /// <summary>With the pistol, knowing the players half as well as she can. 8 of 10 shots hit (measured).</summary>
    private void Shoots(float time)
    {
        const float liking = 0.5f * VirginiaRules.FullTrust;
        if (time < _herNext || _hers.IsLoading(time) || _them.Where(h => h.Up && Far(h, 2f, 2f) < VirginiaRules.SeesAt).MinBy(h => Far(h, 2f, 2f)) is not { } at)
            return;
        if (at.Id != _herAim)
        {
            (_herAim, _herNext) = (at.Id, time + VirginiaRules.TargetWait(liking));
            return;
        }

        var far = Far(at, 2f, 2f);
        _herNext = time + VirginiaRules.ShotWait(false, liking) + 0.4f;
        _hers.Shot(false, time);
        if (Next(0f, 1f) < 0.8f)
            Hit(at, GunRules.Share(Gun.Bullet, Next(0f, 1f) < VirginiaRules.HeadChance(2, far) ? Zone.Head : Zone.Body, at.Big ? Victim.BigCannibal : Victim.Cannibal, false, far));
    }
}
