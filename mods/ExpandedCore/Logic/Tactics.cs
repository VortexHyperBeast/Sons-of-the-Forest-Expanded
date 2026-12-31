namespace ExpandedCore;

public enum Cunning
{
    Off,
    Normal,
    Smart,
    Brutal,
}

public enum Role
{
    /// <summary>As in the game.</summary>
    Free,
    Attack,
    /// <summary>Keeps the player busy from the front.</summary>
    Distract,
    /// <summary>Goes around and waits for a turn.</summary>
    Flank,
    /// <summary>Hurt, runs away.</summary>
    Retreat,
    /// <summary>Comes back after a retreat, or was called to help.</summary>
    Return,
}

/// <param name="Target">Id of the player he goes for now, 0 for nobody.</param>
/// <param name="Since">Seconds in his role.</param>
/// <param name="Afraid">Too much fear to fight: left alone.</param>
public readonly record struct Fighter(int Id, float X, float Z, int Target, Role Role, float Since, bool Afraid);

/// <param name="Known">Some cannibal of the fight sees this player.</param>
/// <param name="FaceX">Where the player looks.</param>
public readonly record struct Foe(int Id, float X, float Z, bool Down, bool Known, float FaceX, float FaceZ);

public readonly record struct Order(int Target, Role Role);

/// <summary>Who goes for whom, and who waits. One plan for everybody in a fight; nobody gets stronger by it.</summary>
public static class Tactics
{
    public const float Reach = 45f;
    private const float Joining = 27f; // From further away than this somebody called is still on his way.
    private const float LongestWay = 40f;
    public const float Aside = 20f; // Further from every friend than this = alone.
    private const float AngryEnough = 40f; // Below it the game does not let them attack.
    private const float NearDown = 10f;
    private const float Turn = 8f;
    private const float LongestTurn = 14f;

    public static Cunning Parse(string text) => Enum.TryParse<Cunning>(text, true, out var level) && Enum.IsDefined(level) ? level : Cunning.Smart;

    /// <summary>At most this many attack one player at the same time. The others go around him.</summary>
    public static int AttackersPerPlayer(Cunning level, int players) => level switch
    {
        Cunning.Off => int.MaxValue,
        Cunning.Normal or Cunning.Smart => 2, // Two with turns strike about as often as six do in the game, three were half as much again.
        _ => 4,
    };

    /// <summary>How often an attacker who would rather wait is told to attack.</summary>
    public static float Commits(Cunning level) => level switch { Cunning.Off => 0f, Cunning.Normal => 0.5f, Cunning.Smart => 0.75f, _ => 0.95f };

    public static float RetreatBelow(Cunning level) => level == Cunning.Off ? 0f : 0.35f;

    public static float RetreatChance(Cunning level) => level switch { Cunning.Off => 0f, Cunning.Normal => 0.35f, Cunning.Smart => 0.65f, _ => 0.8f };

    public static int RetreatingAtOnce(int players) => Math.Clamp(players, 1, 3);

    /// <summary>Cannibals near who have not noticed anything and come along with somebody who was hurt.</summary>
    public static int Helpers(Cunning level, int players) => level == Cunning.Off ? 0 : Math.Clamp(players + (level == Cunning.Brutal ? 1 : 0), 1, 4);

    /// <summary>A few more join the fight against several players. Nobody is made for it, they live near. Alone: none.</summary>
    public static int Reinforcements(Cunning level, int players) =>
        level == Cunning.Off ? 0 : Math.Clamp(players - 1, 0, level == Cunning.Normal ? 1 : 3);

    /// <summary>Is this the beginning of a real fight? Somebody who is only curious or shows off is left to the game.</summary>
    public static bool Begins(Move move, float anger) => move is Move.Attack or Move.Charge || (move is Move.Flank or Move.Closer or Move.Taunt && anger >= AngryEnough);

    /// <summary>Everything once, so that nothing has to be compiled in the middle of a fight.</summary>
    public static void Warm()
    {
        var foes = new[] { new Foe(1, 0f, 0f, false, true, 0f, 1f), new Foe(2, 15f, 0f, false, true, 0f, 1f), new Foe(3, 30f, 0f, true, true, 0f, 1f) };
        var fighters = Enumerable.Range(1, 12).Select(i => new Fighter(i, i, 5f, i % 4, (Role)(i % 6), i, i == 12)).ToList();
        foreach (var level in Enum.GetValues<Cunning>())
        {
            Plan(fighters, foes, level);
            _ = (AttackersPerPlayer(level, 2), Commits(level), RetreatBelow(level), RetreatChance(level), Helpers(level, 2), Reinforcements(level, 2), Parse(level.ToString()));
        }

        foreach (var role in Enum.GetValues<Role>())
            Wanted(role, Move.Wait, 10f, false, true);
    }

    /// <summary>How much a cannibal wants to go for this player.</summary>
    /// <param name="others">Cannibals who go for the same player already.</param>
    public static float Score(Fighter fighter, Foe foe, IReadOnlyList<Foe> foes, int others)
    {
        var distance = Distance(fighter.X, fighter.Z, foe.X, foe.Z);
        if (!foe.Known || distance > Reach)
            return float.NegativeInfinity;
        var score = 100f - 2f * distance - 18f * others;
        if (foe.Down)
            return score - 300f; // Bait: whoever comes to help is the better target.
        if (fighter.Target == foe.Id)
            score += 14f;
        var standing = foes.Where(f => f.Id != foe.Id && !f.Down).ToList();
        if (standing.Count > 0 && standing.All(f => Distance(f.X, f.Z, foe.X, foe.Z) > Aside))
            score += 20f;
        if (foes.Any(f => f.Down && Distance(f.X, f.Z, foe.X, foe.Z) < NearDown))
            score += 25f;
        return score;
    }

    public static Dictionary<int, Order> Plan(IReadOnlyList<Fighter> fighters, IReadOnlyList<Foe> foes, Cunning level)
    {
        var orders = new Dictionary<int, Order>();
        var load = foes.ToDictionary(f => f.Id, _ => 0);
        // The nearest choose first, so that nobody runs past his neighbour's enemy.
        foreach (var fighter in fighters.OrderBy(f => foes.Count == 0 ? 0f : foes.Min(p => Distance(f.X, f.Z, p.X, p.Z))))
        {
            if (fighter.Role == Role.Retreat || fighter.Afraid || level == Cunning.Off)
            {
                orders[fighter.Id] = new Order(fighter.Target, fighter.Role == Role.Retreat ? Role.Retreat : Role.Free);
                continue;
            }

            // He was told where the player is. Seen from there he is far too far away to be counted among the fighters.
            if (IsOnTheWay(fighter, foes))
            {
                orders[fighter.Id] = new Order(fighter.Target, Role.Return);
                continue;
            }

            var best = 0;
            var most = float.NegativeInfinity;
            foreach (var foe in foes)
            {
                var score = Score(fighter, foe, foes, load[foe.Id]);
                if (score > most)
                    (most, best) = (score, foe.Id);
            }

            if (best == 0)
            {
                orders[fighter.Id] = new Order(0, Role.Free);
                continue;
            }

            load[best]++;
            orders[fighter.Id] = new Order(best, fighter.Role);
        }

        foreach (var foe in foes)
        {
            var mine = fighters.Where(f => !f.Afraid && f.Role != Role.Retreat && level != Cunning.Off && orders[f.Id].Target == foe.Id && !IsOnTheWay(f, foes)).ToList();
            GiveTurns(mine, foe, AttackersPerPlayer(level, foes.Count(f => !f.Down)), orders);
        }

        return orders;
    }

    /// <summary>Somebody who was called to help, or comes back, and is not there yet.</summary>
    public static bool IsOnTheWay(Fighter fighter, IReadOnlyList<Foe> foes)
    {
        if (fighter.Role != Role.Return || fighter.Since > LongestWay)
            return false;
        foreach (var foe in foes)
        {
            if (foe.Id == fighter.Target)
                return !foe.Down && Distance(fighter.X, fighter.Z, foe.X, foe.Z) > Joining;
        }

        return false;
    }

    private static void GiveTurns(List<Fighter> mine, Foe foe, int most, Dictionary<int, Order> orders)
    {
        var waiting = mine.Count > most;
        // Whoever attacks keeps on for a while, then somebody else gets a turn.
        var attackers = mine.Where(f => f.Role is Role.Attack or Role.Return && f.Target == foe.Id && (!waiting || f.Since < Turn)).OrderBy(f => f.Since).Take(most).ToList();
        foreach (var fighter in mine.Except(attackers).OrderByDescending(f => Readiness(f, foe)).Take(most - attackers.Count).ToList())
            attackers.Add(fighter);
        foreach (var fighter in attackers)
            orders[fighter.Id] = new Order(foe.Id, fighter.Role == Role.Return && fighter.Since < LongestTurn ? Role.Return : Role.Attack);
        var rest = mine.Except(attackers).ToList();
        if (rest.Count == 0)
            return;
        // One in front of the player's eyes, the others go around. With only one left over he goes around: the attackers are distraction enough.
        var front = rest.Count < 2 ? default : rest.OrderByDescending(f => (f.Role == Role.Distract ? 0.3f : 0f) + Ahead(f, foe)).First();
        foreach (var fighter in rest)
            orders[fighter.Id] = new Order(foe.Id, rest.Count >= 2 && fighter.Id == front.Id ? Role.Distract : Role.Flank);
    }

    /// <summary>Who has waited long, is near and is behind the player goes first. Whoever just had a turn goes last.</summary>
    private static float Readiness(Fighter fighter, Foe foe) =>
        (fighter.Role is Role.Attack or Role.Return ? -30f : Math.Min(fighter.Since, 20f)) - Distance(fighter.X, fighter.Z, foe.X, foe.Z) - 6f * Ahead(fighter, foe);

    /// <returns>1 right before the player's eyes, -1 right behind.</returns>
    public static float Ahead(Fighter fighter, Foe foe)
    {
        var (x, z) = (fighter.X - foe.X, fighter.Z - foe.Z);
        var length = MathF.Sqrt(x * x + z * z) * MathF.Sqrt(foe.FaceX * foe.FaceX + foe.FaceZ * foe.FaceZ);
        return length < 0.001f ? 0f : (x * foe.FaceX + z * foe.FaceZ) / length;
    }

    public static float Distance(float x, float z, float toX, float toZ) => MathF.Sqrt((x - toX) * (x - toX) + (z - toZ) * (z - toZ));

    /// <summary>What an action of the game should become for somebody with this role. In this order, the first one that is possible.</summary>
    /// <param name="chosen">What he was about to do.</param>
    /// <param name="distance">Metres to the player he should go for.</param>
    /// <param name="commits">Decided by chance beforehand, see <see cref="Commits"/>.</param>
    /// <returns>Empty: let him.</returns>
    public static IReadOnlyList<Move> Wanted(Role role, Move chosen, float distance, bool rightTarget, bool commits)
    {
        switch (role)
        {
            case Role.Retreat:
                return chosen == Move.Flee ? None : Away;
            case Role.Return or Role.Attack:
                if (chosen is Move.Flee or Move.Other || chosen == Move.Notice && role != Role.Return)
                    return None;
                if (chosen is Move.Attack or Move.Charge && rightTarget)
                    return None;
                if (Moves.Hesitates(chosen) && rightTarget && !commits && role != Role.Return)
                    return None;
                return distance > 11f ? FarAttack : NearAttack;
            case Role.Flank:
                if (chosen is Move.Attack or Move.Charge && (distance > 3.5f || !rightTarget) || Moves.Hesitates(chosen) && (chosen != Move.Flank || !rightTarget))
                    return distance > 14f ? FarFlank : Around;
                return None;
            case Role.Distract:
                if (chosen is Move.Attack or Move.Charge && (distance > 3.5f || !rightTarget) || Moves.Hesitates(chosen) && !rightTarget)
                    return distance > 14f ? FarFlank : Front;
                return None;
            default:
                return None;
        }
    }

    private static readonly Move[] None = Array.Empty<Move>();
    private static readonly Move[] Away = { Move.Flee };
    private static readonly Move[] NearAttack = { Move.Attack, Move.Charge };
    private static readonly Move[] FarAttack = { Move.Attack, Move.Charge, Move.Closer };
    private static readonly Move[] Around = { Move.Flank, Move.Taunt, Move.Wait };
    private static readonly Move[] FarFlank = { Move.Charge, Move.Closer };
    private static readonly Move[] Front = { Move.Taunt, Move.Flank, Move.Closer, Move.Wait };
}
