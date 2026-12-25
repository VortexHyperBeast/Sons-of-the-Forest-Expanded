using Sons.Ai;
using Sons.Ai.Vail;
using UnityEngine;

namespace ExpandedCore;

/// <summary>When a player is on the ground she runs there and stands between them and the nearest enemy, until a friend has helped them up.</summary>
internal sealed class VirginiaGuard
{
    private const float ComesFrom = 80f;
    private const float InFront = 2.5f;
    private const float CloseEnough = 3f;
    private const float Runs = 5f;
    private const float WalkAgain = 1f;
    private const float SamePlayer = 6f; // Somebody on the ground can crawl a little.
    private const float LongestGuard = 300f;

    private Vector3? _downed;
    private Vector3 _spot;
    private float _since;
    private float _nextWalk;
    private bool _wasThere;
    private float _gaveUpAt = float.NegativeInfinity;

    public static int Served { get; set; }
    public static bool InPlace { get; private set; }
    public static string Seen { get; private set; } = "guards nobody";

    public Vector3? Downed => _downed;

    /// <returns>True while she is on her way and should not stop for a shot.</returns>
    public bool Update(VailActor her, VirginiaFight fight, float now)
    {
        var position = her.transform.position;
        Vector3? found = null;
        foreach (var player in Virginia.Players)
        {
            if (!player.Dying || Vector3.Distance(player.Position, position) > ComesFrom)
                continue;
            // She stays with the first one.
            if (found == null || (_downed is { } old && Vector3.Distance(player.Position, old) < SamePlayer))
                found = player.Position;
        }

        if (found == null || Virginia.Falls.Weak || !her.IsArmed() || now - _gaveUpAt < LongestGuard)
        {
            Stop(found == null ? "nobody is on the ground" : "she cannot guard now");
            return false;
        }

        if (_downed == null)
        {
            _since = now;
            _nextWalk = 0f;
            _wasThere = false;
            Virginia.Tell("Virginia comes to guard you while a friend helps.");
        }

        _downed = found;
        if (now - _since > LongestGuard)
        {
            _gaveUpAt = now;
            Stop("it took too long");
            return false;
        }

        _spot = Spot(her, found.Value, fight.Nearest(found.Value));
        var away = Vector3.Distance(position, _spot);
        InPlace = away < CloseEnough + 1.5f && Vector3.Distance(position, found.Value) < InFront + CloseEnough + 1.5f;
        _wasThere |= InPlace;
        Seen = FormattableString.Invariant($"guards a player {Vector3.Distance(position, found.Value):0.0} m away, {away:0.0} m from her place, {now - _since:0} s");
        if (away < CloseEnough)
            return false;
        // Her own mind may choose something else at any time, so she is told again.
        var going = her._hasMoveToTarget && her._moveToTarget != null && Vector3.Distance(her._moveToTarget.position, _spot) < CloseEnough;
        if (!going && now >= _nextWalk)
        {
            _nextWalk = now + WalkAgain;
            Virginia.Note($"told to go to the player on the ground, {away:0} m");
            Virginia.Walk(her, _spot, Runs, 1f);
        }

        return away > CloseEnough * 2f;
    }

    public void Stop(string why)
    {
        if (_downed == null)
            return;
        if (_wasThere && why.StartsWith("nobody"))
            Served++;
        CoreLog.Info($"virginia: stops guarding, {why}");
        _downed = null;
        InPlace = false;
        Seen = "guards nobody";
    }

    /// <summary>Between the player and the danger, on ground where she can walk.</summary>
    private static Vector3 Spot(VailActor her, Vector3 player, Vector3? danger)
    {
        var side = (danger ?? her.transform.position) - player;
        side.y = 0f;
        var wanted = player + (side.sqrMagnitude < 0.25f ? Vector3.forward : side.normalized) * InFront;
        var ground = AiUtilities.GetClosestNavMeshPoint(wanted, her.GetNavGraphMask(), CloseEnough, out var walkable, false);
        return walkable ? ground : wanted;
    }
}
